using System;
using System.Threading;

namespace NintrollerLib
{
    /// <summary>
    /// Controller setup: finds out what is connected, turns on the IR camera and activates the
    /// Motion Plus. The steps run one after another on a worker thread, and each waits for the
    /// controller's reply before the next one is sent. It runs after connecting and again whenever
    /// an attachment is plugged in or removed. Only the final controller type is reported, so
    /// listeners don't see the in-between types (e.g. "Nunchuk" before "Motion Plus + Nunchuk").
    /// </summary>
    public partial class Nintroller
    {
        /// <summary>Diagnostics: receives one line per setup step. May be null.</summary>
        public static Action<string> SetupTrace;

        private const int ReplyTimeoutMs = 600;
        private const int CameraAttempts = 3;
        private const int SetupAttempts = 4;
        /// <summary>The camera needs a pause between its start-up commands.</summary>
        private const int StepPauseMs = 50;
        /// <summary>Reports in a row that must contradict the Motion Plus mode before setting up again.</summary>
        private const int PassthroughMismatchReports = 24;
        private const int MatchingReportsToForgive = 200;
        private const int MaxPassthroughSetups = 3;

        private readonly object _setupLock = new object();
        private readonly object _replyLock = new object();
        private readonly ManualResetEventSlim _replied = new ManualResetEventSlim(false);
        private Func<byte[], bool> _awaitedReply;
        private byte[] _reply;

        private volatile bool _setupBusy;        // a worker is talking to the controller
        private volatile bool _configuring;      // data reports are ignored while the type is open
        private volatile int _session;           // changes on connect / disconnect; ends old workers
        private bool _cameraRefreshPending;
        private bool? _configuredExtension;      // extension flag of the status report after setup
        private bool _irReady;
        private int _mismatchReports, _matchingReports, _passthroughSetups;

        /// <summary>True when the IR camera accepted all of its start-up commands.</summary>
        public bool IRCameraReady { get { return _irReady; } }

        private static void Trace(string message)
        {
            Log(message);
            SetupTrace?.Invoke(message);
        }

        private void ResetSetup()
        {
            lock (_setupLock)
            {
                _session++;
                _setupBusy = false;
                _configuring = false;
                _cameraRefreshPending = false;
                _configuredExtension = null;
                _irReady = false;
                _mismatchReports = _matchingReports = _passthroughSetups = 0;
            }

            _replied.Set(); // release a waiting worker; it sees the new session and stops
        }

        private bool Active(int session)
        {
            return session == _session && _connected;
        }

        #region Triggers

        /// <summary>Called for every status report (requested or not).</summary>
        private void OnStatusReport(byte[] report)
        {
            if (_setupBusy)
            {
                return; // the setup checks the status itself when it's done
            }

            bool extension = (report[3] & 0x02) != 0;
            bool cameraOn = (report[3] & 0x08) != 0;

            if (_currentType == ControllerType.ProController && _configuredExtension != null)
            {
                // The extension flag isn't reliable on the Wii U Pro Controller, and its type can't change.
                ApplyReportingType(ReportFor(_currentType), true);
                return;
            }

            bool forced = _forceType != ControllerType.Unknown && _forceType != ControllerType.PartiallyInserted;

            if (_state == null || _configuredExtension == null || extension != _configuredExtension.Value
                || (forced && _forceType != _currentType))
            {
                RequestSetup("status report");
            }
            else if (_irReady && !cameraOn)
            {
                _irReady = false;
                RequestSetup("IR camera is off");
            }
            else
            {
                // After a status report it didn't ask for, the controller stops sending data
                // until the reporting mode is set again.
                ApplyReportingType(ReportFor(_currentType), true);
            }
        }

        /// <summary>
        /// While the Motion Plus is active, plugging or unplugging its pass-through port only shows
        /// in the Motion Plus data. A different mode is then needed.
        /// </summary>
        private void CheckPassthrough()
        {
            bool? connected = (_state as IGyroSensitivity)?.GyroPassthroughConnected;
            if (connected == null)
            {
                return;
            }

            if (connected.Value == (_currentType == ControllerType.MotionPlusNunchuk))
            {
                _mismatchReports = 0;
                if (_matchingReports < MatchingReportsToForgive && ++_matchingReports == MatchingReportsToForgive)
                {
                    _passthroughSetups = 0;
                }
                return;
            }

            _matchingReports = 0;
            if (++_mismatchReports >= PassthroughMismatchReports && _passthroughSetups < MaxPassthroughSetups)
            {
                // Limited, so that an unexpected report can't cause endless restarts.
                _passthroughSetups++;
                RequestSetup("Motion Plus pass-through port changed");
            }
        }

        private void RequestSetup(string reason)
        {
            int session;
            lock (_setupLock)
            {
                if (_setupBusy || !_connected) return;
                _setupBusy = true;
                _configuring = true;
                _mismatchReports = _matchingReports = 0;
                session = _session;
            }

            Trace("Setup started: " + reason);
            ReleaseInputs();
            StartWorker(() => Configure(session), session);
        }

        /// <summary>Sends the camera start-up again, e.g. after the sensitivity was changed.</summary>
        private void RequestCameraRefresh()
        {
            int session;
            lock (_setupLock)
            {
                if (!_connected || !HasCamera(_currentType)) return;
                if (_setupBusy)
                {
                    _cameraRefreshPending = true;
                    return;
                }
                _setupBusy = true;
                session = _session;
            }

            StartWorker(() =>
            {
                _irReady = EnableCamera(session);
                if (Active(session)) ApplyReportingType(ReportFor(_currentType), true);
            }, session);
        }

        private void StartWorker(Action work, int session)
        {
            new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    Trace("Setup failed: " + ex.Message);
                }
                finally
                {
                    bool refresh = false;
                    lock (_setupLock)
                    {
                        if (session == _session)
                        {
                            _setupBusy = false;
                            _configuring = false;
                            refresh = _cameraRefreshPending;
                            _cameraRefreshPending = false;
                        }
                    }
                    if (refresh) RequestCameraRefresh();
                }
            })
            { IsBackground = true, Name = "Nintroller setup" }.Start();
        }

        /// <summary>Publishes an idle state, so that nothing stays pressed while no data is processed.</summary>
        private void ReleaseInputs()
        {
            var state = _state;
            if (state == null || _currentType == ControllerType.Unknown) return;

            try
            {
                var idle = (INintrollerState)Activator.CreateInstance(state.GetType());
                StateUpdate?.Invoke(null, new NintrollerStateEventArgs(_currentType, idle, BatteryLevel));
            }
            catch (Exception ex)
            {
                Trace("Could not release inputs: " + ex.Message);
            }
        }

        #endregion

        #region Setup sequence

        private void Configure(int session)
        {
            for (int attempt = 1; attempt <= SetupAttempts && Active(session); attempt++)
            {
                byte[] status = RequestStatus();
                if (status == null)
                {
                    Trace("No status reply");
                    continue;
                }

                ControllerType type = ControllerType.Wiimote;
                if ((status[3] & 0x02) != 0 || _proControllerUSupport)
                {
                    // Starts the attachment without encryption. This also leaves an active Motion Plus,
                    // which gives a known starting point.
                    WriteAndConfirm(Constants.REGISTER_EXTENSION_INIT_1, 0x55);
                    WriteAndConfirm(Constants.REGISTER_EXTENSION_INIT_2, 0x00);
                    Thread.Sleep(150);

                    ControllerType? read = ReadExtensionType();
                    if (read == null || read.Value == ControllerType.PartiallyInserted)
                    {
                        Trace("Attachment not readable yet");
                        Thread.Sleep(200);
                        continue;
                    }
                    type = read.Value;
                }

                if (_forceType != ControllerType.Unknown && _forceType != ControllerType.PartiallyInserted)
                {
                    type = _forceType;
                }
                Trace("Attachment: " + type);

                // The camera comes first, so that its commands can't mix with the Motion Plus ones.
                if (type != ControllerType.ProController && type != ControllerType.FalseState)
                {
                    _irReady = EnableCamera(session);
                }

                bool plain = type == ControllerType.Wiimote || type == ControllerType.Nunchuk || type == ControllerType.NunchukB;
                if (plain && _forceType == ControllerType.Unknown)
                {
                    type = TryActivateMotionPlus(type);
                }

                if (!Active(session)) return;
                ApplyType(type);

                byte[] after = RequestStatus();
                if (after == null) break;

                bool extension = (after[3] & 0x02) != 0;
                _configuredExtension = extension;

                // Something was plugged in or removed while setting up?
                if (type == ControllerType.ProController || extension == (type != ControllerType.Wiimote)) break;
                Trace("Attachment changed during setup");
            }

            if (Active(session) && _state != null)
            {
                ApplyReportingType(ReportFor(_currentType), true);
                Trace("Setup finished: " + _currentType + (HasCamera(_currentType) ? (_irReady ? ", IR on" : ", IR FAILED") : ""));
            }
        }

        private bool EnableCamera(int session)
        {
            for (int attempt = 1; attempt <= CameraAttempts && Active(session); attempt++)
            {
                _irMode = IRCamMode.Basic; // the only format that fits next to attachment data
                GetSensitivityBlocks(out byte[] block1, out byte[] block2);

                // Bit 2 enables, bit 1 asks for an acknowledgement.
                bool ok = SendAndConfirm(OutputReport.IREnable, () => SendData(new byte[] { (byte)OutputReport.IREnable, (byte)(0x06 | _rumbleBit) }))
                    && SendAndConfirm(OutputReport.IREnable2, () => SendData(new byte[] { (byte)OutputReport.IREnable2, (byte)(0x06 | _rumbleBit) }))
                    && WriteAndConfirm(Constants.REGISTER_IR, 0x08)
                    && WriteAndConfirm(Constants.REGISTER_IR_SENSITIVITY_1, block1)
                    && WriteAndConfirm(Constants.REGISTER_IR_SENSITIVITY_2, block2)
                    && WriteAndConfirm(Constants.REGISTER_IR_MODE, (byte)_irMode)
                    && WriteAndConfirm(Constants.REGISTER_IR, 0x08);

                if (ok)
                {
                    Trace("IR camera on" + (attempt > 1 ? " (attempt " + attempt + ")" : ""));
                    return true;
                }

                Trace("IR camera start failed, attempt " + attempt);
                Thread.Sleep(100);
            }

            return false;
        }

        /// <summary>
        /// Activates the Motion Plus (built in or add-on). Returns the resulting type, or
        /// <paramref name="withoutMotionPlus"/> if there's none or it doesn't respond.
        /// </summary>
        private ControllerType TryActivateMotionPlus(ControllerType withoutMotionPlus)
        {
            bool nunchuk = withoutMotionPlus != ControllerType.Wiimote;

            if (!WriteAndConfirm(Constants.REGISTER_MOTIONPLUS_INIT, (byte)(nunchuk ? 0x05 : 0x04)))
            {
                Trace("No Motion Plus (activation not accepted)");
                return withoutMotionPlus;
            }

            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(i == 0 ? 300 : 200);

                ControllerType? type = ReadExtensionType();
                if (type == ControllerType.MotionPlus || type == ControllerType.MotionPlusNunchuk)
                {
                    return type.Value;
                }
            }

            Trace("Motion Plus did not appear; continuing without it");
            WriteAndConfirm(Constants.REGISTER_EXTENSION_INIT_1, 0x55);
            WriteAndConfirm(Constants.REGISTER_EXTENSION_INIT_2, 0x00);
            Thread.Sleep(150);
            return withoutMotionPlus;
        }

        private void GetSensitivityBlocks(out byte[] block1, out byte[] block2)
        {
            switch (_irSensitivity)
            {
                case IRCamSensitivity.Custom:
                    block1 = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x90, 0x00, 0xC0 };
                    block2 = new byte[] { 0x40, 0x00 };
                    break;
                case IRCamSensitivity.CustomHigh:
                    block1 = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x90, 0x00, 0x41 };
                    block2 = new byte[] { 0x40, 0x00 };
                    break;
                case IRCamSensitivity.CustomMax:
                    block1 = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x0C };
                    block2 = new byte[] { 0x00, 0x00 };
                    break;
                case IRCamSensitivity.Level1:
                    block1 = new byte[] { 0x02, 0x00, 0x00, 0x71, 0x01, 0x00, 0x64, 0x00, 0xFE };
                    block2 = new byte[] { 0xFD, 0x05 };
                    break;
                case IRCamSensitivity.Level2:
                    block1 = new byte[] { 0x02, 0x00, 0x00, 0x71, 0x01, 0x00, 0x96, 0x00, 0xB4 };
                    block2 = new byte[] { 0xB3, 0x04 };
                    break;
                case IRCamSensitivity.Level4:
                    block1 = new byte[] { 0x02, 0x00, 0x00, 0x71, 0x01, 0x00, 0xc8, 0x00, 0x36 };
                    block2 = new byte[] { 0x35, 0x03 };
                    break;
                case IRCamSensitivity.Level5:
                    block1 = new byte[] { 0x07, 0x00, 0x00, 0x71, 0x01, 0x00, 0x72, 0x00, 0x20 };
                    block2 = new byte[] { 0x1F, 0x03 };
                    break;
                default: // Level3
                    block1 = new byte[] { 0x02, 0x00, 0x00, 0x71, 0x01, 0x00, 0xaa, 0x00, 0x64 };
                    block2 = new byte[] { 0x63, 0x03 };
                    break;
            }
        }

        /// <summary>Creates the state for the controller type and reports the change.</summary>
        private void ApplyType(ControllerType type)
        {
            if (type == _currentType && _state != null)
            {
                // Same setup as before, but the Motion Plus was restarted: measure its zero again.
                (_state as IRecenterable)?.Recenter();
                return;
            }

            INintrollerState state = CreateState(type);
            if (state == null)
            {
                state = new Wiimote();
                ApplyCalibration(state, _calibrations.WiimoteCalibration);
            }

            if (state is IWiimoteExtension attached)
            {
                // (Wiimote is a struct held by value; CreateState passes the calibration on.)
                var wiimote = attached.wiimote;
                if (_calibrations.WiimoteCalibration.CalibrationEmpty)
                    wiimote.SetCalibration(Calibrations.CalibrationPreset.Default);
                else
                    wiimote.SetCalibration(_calibrations.WiimoteCalibration);
                attached.wiimote = wiimote;
            }

            _state = state;
            ApplyGyroSensitivity();
            _currentType = type;
            ExtensionChange?.Invoke(this, new NintrollerExtensionEventArgs(type));
        }

        private static void ApplyCalibration(INintrollerState state, INintrollerState stored)
        {
            if (stored.CalibrationEmpty)
                state.SetCalibration(Calibrations.CalibrationPreset.Default);
            else
                state.SetCalibration(stored);
        }

        private INintrollerState CreateState(ControllerType type)
        {
            INintrollerState state;
            switch (type)
            {
                case ControllerType.Wiimote:
                    state = new Wiimote();
                    ApplyCalibration(state, _calibrations.WiimoteCalibration);
                    return state;
                case ControllerType.ProController:
                    state = new ProController();
                    ApplyCalibration(state, _calibrations.ProCalibration);
                    return state;
                case ControllerType.Nunchuk:
                case ControllerType.NunchukB:
                    state = new Nunchuk(_calibrations.WiimoteCalibration);
                    ApplyCalibration(state, _calibrations.NunchukCalibration);
                    return state;
                case ControllerType.ClassicController:
                    state = new ClassicController(_calibrations.WiimoteCalibration);
                    ApplyCalibration(state, _calibrations.ClassicCalibration);
                    return state;
                case ControllerType.ClassicControllerPro:
                    state = new ClassicControllerPro(_calibrations.WiimoteCalibration);
                    ApplyCalibration(state, _calibrations.ClassicProCalibration);
                    return state;
                case ControllerType.MotionPlus:
                    return new WiimotePlus();
                case ControllerType.MotionPlusNunchuk:
                    state = new WiimotePlusNunchuk(_calibrations.WiimoteCalibration);
                    ApplyCalibration(state, _calibrations.NunchukCalibration);
                    return state;
                case ControllerType.Guitar:
                    state = new Guitar();
                    ApplyCalibration(state, _calibrations.GuitarCalibration);
                    return state;
                case ControllerType.TaikoDrum:
                    return new TaikoDrum();
                default:
                    Trace("Unsupported controller type: " + type);
                    return null;
            }
        }

        private static bool HasCamera(ControllerType type)
        {
            return type != ControllerType.ProController && type != ControllerType.FalseState
                && type != ControllerType.Unknown;
        }

        private static InputReport ReportFor(ControllerType type)
        {
            if (type == ControllerType.ProController) return InputReport.ExtOnly;
            // One format for every Wiimote setup: buttons, accelerometer, IR and attachment data.
            return HasCamera(type) ? InputReport.BtnsAccIRExt : InputReport.BtnsOnly;
        }

        #endregion

        #region Requests and replies

        /// <summary>Called by the reader for every incoming report.</summary>
        private void DeliverReply(byte[] report)
        {
            lock (_replyLock)
            {
                if (_awaitedReply == null || !_awaitedReply(report)) return;

                _reply = (byte[])report.Clone();
                _awaitedReply = null;
                _replied.Set();
            }
        }

        private byte[] Request(Action send, Func<byte[], bool> isReply)
        {
            lock (_replyLock)
            {
                _reply = null;
                _awaitedReply = isReply;
                _replied.Reset();
            }

            send();
            _replied.Wait(ReplyTimeoutMs);

            lock (_replyLock)
            {
                _awaitedReply = null;
                return _reply;
            }
        }

        private byte[] RequestStatus()
        {
            return Request(GetStatus, r => r[0] == (byte)InputReport.Status);
        }

        private bool SendAndConfirm(OutputReport sent, Action send)
        {
            Thread.Sleep(StepPauseMs);
            byte[] reply = Request(send, r => r[0] == (byte)InputReport.Acknowledge && r[3] == (byte)sent);

            if (reply == null) Trace("No acknowledgement for " + sent);
            else if (reply[4] != 0) Trace(sent + " rejected with error " + reply[4]);

            return reply != null && reply[4] == 0;
        }

        private bool WriteAndConfirm(int register, params byte[] data)
        {
            return SendAndConfirm(OutputReport.WriteMemory, () => WriteToMemory(register, data));
        }

        /// <summary>The ID of the attachment, Wiimote if there is none, or null without a reply.</summary>
        private ControllerType? ReadExtensionType()
        {
            int address = Constants.REGISTER_EXTENSION_TYPE;
            byte[] reply = Request(
                () => ReadMemory(address, (short)6),
                r => r[0] == (byte)InputReport.ReadMem && r[4] == (byte)(address >> 8) && r[5] == (byte)address);

            if (reply == null) return null;
            if ((reply[3] & 0x0F) != 0) return ControllerType.Wiimote; // nothing to read there

            long id = 0;
            for (int i = 0; i < 6; i++)
            {
                id = (id << 8) | reply[6 + i];
            }
            return (ControllerType)id;
        }

        #endregion
    }
}
