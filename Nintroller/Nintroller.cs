using System;
using System.Diagnostics;
using System.IO;

namespace NintrollerLib
{
    /// <summary>
    /// Used to represent a Nintendo controller
    /// </summary>
    public partial class Nintroller : IDisposable
    {
        #region Members
        // Events
        /// <summary>
        /// Called with updated controller input states.
        /// </summary>
        public event EventHandler<NintrollerStateEventArgs>     StateUpdate     = delegate { };
        /// <summary>
        /// Called when an extension change is detected in the controller.
        /// </summary>
        public event EventHandler<NintrollerExtensionEventArgs> ExtensionChange = delegate { };
        /// <summary>
        /// Called when the controller's battery get low.
        /// </summary>
        public event EventHandler<LowBatteryEventArgs>          LowBattery      = delegate { };
        /// <summary>
        /// Called when the battery percentage changes (see BatteryPercent). The argument is the new percentage.
        /// </summary>
        public event Action<int>                                BatteryChange   = delegate { };
        /// <summary>
        /// Called when the connection loss is detected.
        /// </summary>
        public event EventHandler<DisconnectedEventArgs>        Disconnected    = delegate { };

        /// <summary>
        /// Meant for Debugging. Reports the raw data before parsing.
        /// </summary>
        public event Action<byte[]> RawUpdate = null;

        // General
        private bool               _connected                   = false;
        private bool               _proControllerUSupport       = true;
        private INintrollerState   _state                       = new Wiimote();
        private CalibrationStorage _calibrations                = new CalibrationStorage();
        private ControllerType     _currentType                 = ControllerType.Unknown;
        private ControllerType     _forceType                   = ControllerType.Unknown;
        private IRCamMode          _irMode                      = IRCamMode.Off;
        private IRCamSensitivity   _irSensitivity               = IRCamSensitivity.Level3;
        private byte               _rumbleBit                   = 0x00;
        private byte               _battery                     = 0x00;
        private bool               _batteryLow                  = false;
        private bool               _led1, _led2, _led3, _led4;

        // Read/Writing Variables
        private Stream           _stream;                    // Read and Write Stream
        private int              _streamSize = Constants.REPORT_LENGTH;
        private bool             _reading    = false;        // true if actively reading
        private readonly object  _readingObj = new object(); // for locking/blocking
        #endregion

        #region Properties

        /// <summary>
        /// True if the controller is open to communication.
        /// </summary>
        public bool Connected { get { return _connected; } }
        /// <summary>
        /// The data stream to the controller.
        /// </summary>
        public Stream DataStream { get { return _stream; } }
        /// <summary>
        /// The type of controller this has been identified as
        /// </summary>
        public ControllerType Type { get { return _currentType; } }
        /// <summary>
        /// True if no connection has yet been established, and the vendor product code
        /// does not uniquely identify the type of controller (WiiPro vs. Wiimote 0x330)
        /// </summary>
        public bool IsControllerTypeAmbiguous { get; set; }
        /// <summary>
        /// The calibration settings applied to the respective controller types.
        /// </summary>
        public CalibrationStorage StoredCalibrations { get { return _calibrations; } }

        /// <summary>
        /// The IR camera's data format. The camera is always on for Wiimote setups; the setup turns
        /// it on (see Nintroller.Setup.cs). Off only means it hasn't been set up (yet).
        /// </summary>
        public IRCamMode IRMode
        {
            get { return _irMode; }
        }
        /// <summary>
        /// Gets or Sets the IR Sensitivity Mode.
        /// </summary>
        public IRCamSensitivity IRSensitivity
        {
            get { return _irSensitivity; }
            set
            {
                if (_irSensitivity != value)
                {
                    _irSensitivity = value;
                    RequestCameraRefresh();
                }
            }
        }

        /// <summary>
        /// Gets or Sets the controller's force feedback
        /// </summary>
        public bool RumbleEnabled
        {
            get
            {
                return _rumbleBit == 0x01;
            }
            set
            {
                _rumbleBit = (byte)(value ? 0x01 : 0x00);
                ApplyLEDs();
            }
        }

        /// <summary>
        /// Gets or Sets the LED in position 1
        /// </summary>
        public bool Led1
        {
            get
            {
                return _led1;
            }
            set
            {
                if (_led1 != value)
                {
                    _led1 = value;
                    ApplyLEDs();
                }
            }
        }
        /// <summary>
        /// Gets or Sets the LED in position 2
        /// </summary>
        public bool Led2
        {
            get
            {
                return _led2;
            }
            set
            {
                if (_led2 != value)
                {
                    _led2 = value;
                    ApplyLEDs();
                }
            }
        }
        /// <summary>
        /// Gets or Sets the LED in position 3
        /// </summary>
        public bool Led3
        {
            get
            {
                return _led3;
            }
            set
            {
                if (_led3 != value)
                {
                    _led3 = value;
                    ApplyLEDs();
                }
            }
        }
        /// <summary>
        /// Gets or Sets the LED in position 4
        /// </summary>
        public bool Led4
        {
            get
            {
                return _led4;
            }
            set
            {
                if (_led4 != value)
                {
                    _led4 = value;
                    ApplyLEDs();
                }
            }
        }
        /// <summary>
        /// The controller's current approximate battery level.
        /// </summary>
        public BatteryStatus BatteryLevel
        {
            get
            {
                if (_batteryLow)
                {
                    return BatteryStatus.VeryLow;
                }
                else
                {
                    // Calculate the approximate battery level based on the controller type
                    if (_currentType == ControllerType.ProController)
                    {
                        var level = 2f * ((float)_battery - 205f);

                        if (level > 90f)
                            return BatteryStatus.VeryHigh;
                        else if (level > 80f)
                            return BatteryStatus.High;
                        else if (level > 70f)
                            return BatteryStatus.Medium;
                        else if (level > 60f)
                            return BatteryStatus.Low;
                        else
                            return BatteryStatus.VeryLow;
                    }
                    else
                    {
                        var level = 100f * (float)_battery / 192f;

                        if (level > 80f)
                            return BatteryStatus.VeryHigh;
                        else if (level > 60f)
                            return BatteryStatus.High;
                        else if (level > 40f)
                            return BatteryStatus.Medium;
                        else if (level > 20f)
                            return BatteryStatus.Low;
                        else
                            return BatteryStatus.VeryLow;
                    }
                }
            }
        }

        #endregion

        #region Necessities

        /// <summary>
        /// Creates an instance using the provided data stream.
        /// </summary>
        /// <param name="dataStream">Stream to the controller.</param>
        public Nintroller(Stream dataStream)
        {
            _state = null;
            _stream = dataStream;
        }

        /// <summary>
        /// Creates an instance using the provided data stream and expected controller type.
        /// </summary>
        /// <param name="dataStream">Stream to the controller.</param>
        /// <param name="hintType">Expected type of the controller.</param>
        public Nintroller(Stream dataStream, ControllerType hintType) : this(dataStream)
        {
            _currentType = hintType;
            if(hintType==ControllerType.ProController)
            {
                this.IsControllerTypeAmbiguous = true;
            }
        }

        /// <summary>
        /// Creates an instance using the provided data stream and uses the PID to help identify the controller.
        /// </summary>
        /// <param name="dataStream">Stream to the controller.</param>
        /// <param name="pid">The Product ID of the device.</param>
        public Nintroller(Stream dataStream, string pid) : this(dataStream)
        {
        }

        /// <summary>
        /// Creates an instance using the provided data stream and uses the PID to help identify the controller.
        /// </summary>
        /// <param name="dataStream">Stream to the controller.</param>
        /// <param name="pid">The Product ID of the device.</param>
        public Nintroller(Stream dataStream, short pid) : this(dataStream, pid.ToString("X4")) { }
        
        /// <summary>
        /// Disposes
        /// </summary>
        public void Dispose()
        {
            StopReading();
            GC.SuppressFinalize(this);

            if (_stream != null)
                _stream.Close();
        }

        internal static void Log(string message)
        {
            #if DEBUG
            Debug.WriteLine(message);
            #endif
        }

        #endregion

        #region Connectivity
        
        /// <summary>
        /// Opens a connection stream to the device.
        /// (Reading is not yet started)
        /// </summary>
        /// <returns>Success</returns>
        [Obsolete("Open the stream instead then use BeginReading instead.")]
        public bool Connect()
        {
            try
            {
                _connected = _stream != null && _stream.CanRead && _stream.CanWrite;
                Log("Connected to device");
            }
            catch (Exception ex)
            {
                Log("Error Connecting to device: " + ex.Message);
            }

            return _connected;
        }
        
        /// <summary>
        /// Closes the connection stream to the device.
        /// </summary>
        [Obsolete("Use StopReading instead and then close the stream.")]
        public void Disconnect()
        {
            _reading = false;

            if (_stream != null)
                _stream.Close();

            _connected = false;

            Log("Disconnected device");
        }

        #endregion

        #region Data Requesting
        /// <summary>
        /// Starts asynchronously recieving data from the device.
        /// </summary>
        public void BeginReading()
        {
            _connected = true;
            
            // kickoff the reading process if it hasn't started already
            if (!_reading && _stream != null)
            {
                _reading = true;
                ResetSetup();
                ReadAsync();
                StartBatteryPolling();
            }
        }

        /// <summary>
        /// Re-zeroes the Motion Plus gyro, if the current state supports it, so the current
        /// orientation reads as "at rest". No-op for any other controller type.
        /// </summary>
        public void RecenterMotionPlus()
        {
            (_state as IRecenterable)?.Recenter();
        }

        private double _gyroMaxDegreesPerSecond = Gyroscope.DefaultMaxDegreesPerSecond;

        /// <summary>
        /// Motion Plus gyro sensitivity: the rotation speed (degrees/sec) that maps to a full
        /// axis deflection. Lower = more sensitive. Stored here rather than only on the state
        /// so it survives the state being rebuilt whenever the extension changes.
        /// </summary>
        public double GyroMaxDegreesPerSecond
        {
            get { return _gyroMaxDegreesPerSecond; }
            set
            {
                _gyroMaxDegreesPerSecond = value > 0 ? value : Gyroscope.DefaultMaxDegreesPerSecond;
                ApplyGyroSensitivity();
            }
        }

        private double _gyroDeadzone;
        private bool _gyroInvertYaw, _gyroInvertPitch;

        /// <summary>Fraction (0..0.9) of the gyro's normalized range treated as zero.</summary>
        public double GyroDeadzone
        {
            get { return _gyroDeadzone; }
            set { _gyroDeadzone = Math.Min(Math.Max(value, 0), 0.9); ApplyGyroSensitivity(); }
        }

        /// <summary>Flip the gyro's left/right output.</summary>
        public bool GyroInvertYaw
        {
            get { return _gyroInvertYaw; }
            set { _gyroInvertYaw = value; ApplyGyroSensitivity(); }
        }

        /// <summary>Flip the gyro's up/down output.</summary>
        public bool GyroInvertPitch
        {
            get { return _gyroInvertPitch; }
            set { _gyroInvertPitch = value; ApplyGyroSensitivity(); }
        }

        /// <summary>True when a Motion Plus is active and its at-rest baseline has been measured.</summary>
        public bool GyroCalibrated
        {
            get { return (_state as IGyroSensitivity)?.IsGyroCalibrated ?? false; }
        }

        /// <summary>True while gyro calibration is held up because the controller is moving.</summary>
        public bool GyroWaitingForStillness
        {
            get { return (_state as IGyroSensitivity)?.IsGyroWaitingForStillness ?? false; }
        }

        /// <summary>True when the current state includes a Motion Plus gyro.</summary>
        public bool HasGyro
        {
            get { return _state is IGyroSensitivity; }
        }

        private void ApplyGyroSensitivity()
        {
            // _state holds a boxed struct, so setting through the interface mutates the live state.
            var gyroState = _state as IGyroSensitivity;
            if (gyroState != null)
            {
                gyroState.GyroMaxDegreesPerSecond = _gyroMaxDegreesPerSecond;
                gyroState.GyroDeadzone = _gyroDeadzone;
                gyroState.GyroInvertYaw = _gyroInvertYaw;
                gyroState.GyroInvertPitch = _gyroInvertPitch;
            }
        }

        /// <summary>
        /// Sends a status request to the device.
        /// </summary>
        public void GetStatus()
        {
            byte[] buffer = new byte[2];

            buffer[0] = (byte)OutputReport.StatusRequest;
            buffer[1] = _rumbleBit;

            SendData(buffer);
        }

        /// <summary>
        /// Changes the device's reporting type.
        /// </summary>
        /// <param name="reportType">The report type to set to.</param>
        /// <param name="continuous">If data should be sent repeatingly or only on changes.</param>
        public void SetReportType(InputReport reportType, bool continuous = false)
        {
            if (reportType == InputReport.Acknowledge ||
                reportType == InputReport.ReadMem ||
                reportType == InputReport.Status)
            {
                Log("Can't Set the report type to: " + reportType.ToString());
            }
            else
            {
                ApplyReportingType(reportType, continuous);
            }
        }

        /// <summary>
        /// Changes the device's reporting type based on the controller type.
        /// </summary>
        public void SetDefaultReportType()
        {
            var type = _forceType == ControllerType.Unknown ? _currentType : _forceType;

            // Not known yet: the setup sets the reporting mode when it's done.
            if (type == ControllerType.Unknown) return;

            SetReportType(ReportFor(type), true);
        }

        // Performs an asynchronous read
        private void ReadAsync()
        {
            if (_stream != null && _stream.CanRead)
            {
                IAsyncResult ar = null;
                System.Threading.WaitHandle wh = null;

                lock (_readingObj)
                {
                    byte[] readResult = new byte[_streamSize];
                    
                    try
                    {
                        ar = _stream.BeginRead(readResult, 0, readResult.Length, RecieveDataAsync, readResult);
                        wh = ar.AsyncWaitHandle;
                    }
                    catch (ObjectDisposedException)
                    {
                        Log("Can't read, the stream was disposed");
                    }
                    catch (IOException e)
                    {
                        Log("Error Begining Read, is it not connected?");
                        StopReading();
                        Disconnected?.Invoke(this, new DisconnectedEventArgs(e));
                    }
                }

                // Wait 3 seconds for a response in the background
                System.Threading.Tasks.Task t = new System.Threading.Tasks.Task(() =>
                {
                    try
                    {
                        // TODO: Might be a bug here. Use 'Rumble On Press' on A button then tap it repeatedly.
                        if (wh != null && !wh.SafeWaitHandle.IsClosed && !wh.WaitOne(3000))
                        {
                            // If read is not completed send a status report to check connection status
                            GetStatus();
                        }
                    }
                    catch (ObjectDisposedException)
                    {
                        Log("Disposed");
                    }
                });
                t.Start();
            }
        }

        // Recieve Data from reading the stream
        private void RecieveDataAsync (IAsyncResult data)
        {
            try
            {
                // Convert the result
                byte[] result = data.AsyncState as byte[];

                // Must be called for each BeginRead()
                _stream.EndRead(data);

                RawUpdate?.Invoke(result);

                ParseReport(result);

                // start another read if we are still to be reading
                if (_reading)
                {
                    ReadAsync();
                }
            }
            catch (OperationCanceledException)
            {
                Log("Async Read Was Cancelled");
            }
            catch (IOException e)
            {
                Log("IO Error, is the device not connected?");
                if (_reading || _connected)
                {
                    StopReading();
                    Disconnected?.Invoke(this, new DisconnectedEventArgs(e));
                }
            }
        }

        // Request data from the device's memory
        private void ReadMemory(int address, short size)
        {
            byte[] buffer = new byte[7];

            buffer[0] = (byte)OutputReport.ReadMemory;

            buffer[1] = (byte)(((address & 0xFF000000) >> 24) | _rumbleBit);
            buffer[2] = (byte) ((address & 0x00FF0000) >> 16);
            buffer[3] = (byte) ((address & 0x0000FF00) >>  8);
            buffer[4] = (byte)  (address & 0x000000FF);

            buffer[5] = (byte)((size & 0xFF00) >> 8);
            buffer[6] = (byte) (size & 0xFF);

            SendData(buffer);
        }

        private void ReadMemory(int address, byte[] data)
        {
            byte[] buffer = new byte[Constants.REPORT_LENGTH];

            buffer[0] = (byte)OutputReport.ReadMemory;

            buffer[1] = (byte)(((address & 0xFF000000) >> 24) | _rumbleBit);
            buffer[2] = (byte)((address & 0x00FF0000) >> 16);
            buffer[3] = (byte)((address & 0x0000FF00) >> 8);
            buffer[4] = (byte)(address & 0x000000FF);
            buffer[5] = (byte)data.Length;

            Array.Copy(data, 0, buffer, 6, Math.Min(data.Length, 16));

            SendData(buffer);
        }

        // Read calibration from the controller
        private void GetCalibration()
        {
            // TODO: Test (possibly move)
            // don't attempt on Pro Controllers
            ReadMemory(0x0016, 7);
        }

        // Sets the reporting mode type
        private void ApplyReportingType(InputReport reportType, bool continuous = false)
        {
            byte[] buffer = new byte[3];

            buffer[0] = (byte)OutputReport.DataReportMode;
            buffer[1] = (byte)((continuous ? 0x04 : 0x00) | _rumbleBit);
            buffer[2] = (byte)reportType;

            SendData(buffer);
        }
        #endregion

        #region Data Sending
        // sends bytes to the device
        private void SendData(byte[] report)
        {
            if (!_connected)
            {
                Log("Can't Send data, we are not connected!");
                return;
            }
            
            try
            {
                _stream.Write(report, 0, report.Length);
            }
            catch (Exception ex)
            {
                Log("Error while writing to the stream: " + ex.Message);
            }
        }

        // writes bytes to the device's memory
        private void WriteToMemory(int address, byte[] data)
        {
            byte[] buffer = new byte[Constants.REPORT_LENGTH];

            buffer[0] = (byte)OutputReport.WriteMemory;
            buffer[1] = (byte)(((address & 0xFF000000) >> 24) | _rumbleBit);
            buffer[2] = (byte) ((address & 0x00FF0000) >> 16);
            buffer[3] = (byte) ((address & 0x0000FF00) >>  8);
            buffer[4] = (byte)  (address & 0x000000FF);
            buffer[5] = (byte)data.Length;

            Array.Copy(data, 0, buffer, 6, Math.Min(data.Length, 16));

            SendData(buffer);
        }

        // set's the device's LEDs and Rumble states
        private void ApplyLEDs()
        {
            byte[] buffer = new byte[2];

            buffer[0] = (byte)OutputReport.LEDs;
            buffer[1] = (byte)
            (
                (_led1 ? 0x10 : 0x00) |
                (_led2 ? 0x20 : 0x00) |
                (_led3 ? 0x40 : 0x00) |
                (_led4 ? 0x80 : 0x00) |
                (_rumbleBit)
            );

            SendData(buffer);
        }
        /// <summary>
        /// The controller's approximate battery charge in percent (0-100), as of the last status report.
        /// </summary>
        public int BatteryPercent
        {
            get
            {
                float level = _currentType == ControllerType.ProController
                    ? 2f * ((float)_battery - 205f)
                    : 100f * (float)_battery / 192f;

                return (int)Math.Max(0f, Math.Min(100f, level));
            }
        }

        private int _lastBatteryPercent = -1;
        private System.Threading.Timer _batteryTimer;
        private const int BATTERY_POLL_MS = 30000;

        private void StartBatteryPolling()
        {
            StopBatteryPolling();
            _batteryTimer = new System.Threading.Timer(_ =>
            {
                try
                {
                    if (_reading && _connected) GetStatus();
                }
                catch (Exception ex)
                {
                    Log("Battery poll failed: " + ex.Message);
                }
            }, null, BATTERY_POLL_MS, BATTERY_POLL_MS);
        }

        private void StopBatteryPolling()
        {
            var timer = _batteryTimer;
            _batteryTimer = null;
            timer?.Dispose();
        }

        private void UpdateBatteryPercent()
        {
            int percent = BatteryPercent;
            if (percent != _lastBatteryPercent)
            {
                _lastBatteryPercent = percent;
                BatteryChange(percent);
            }
        }

        #endregion

        #region Data Parsing

        private void ParseReport(byte[] report)
        {
            InputReport input = (InputReport)report[0];

            DeliverReply(report); // a setup step may be waiting for this report

            switch(input)
            {
                #region Status Reports
                case InputReport.Status:
                    #region Parse Status
                    Log("Status Report");
                    Log(BitConverter.ToString(report));
                    // core buttons can be parsed if desired

                    // Battery Level
                    _battery = report[6];
                    UpdateBatteryPercent();
                    bool lowBattery = (report[3] & 0x01) != 0;

                    if (lowBattery && !_batteryLow)
                    {
                        //LowBattery(this, BatteryStatus.VeryLow);
                        LowBattery(this, new LowBatteryEventArgs(BatteryStatus.VeryLow));
                    }
                    _batteryLow = lowBattery;

                    // Attachments and camera (see Nintroller.Setup.cs)
                    OnStatusReport(report);
                    #endregion
                    break;

                case InputReport.ReadMem:
                case InputReport.Acknowledge:
                    // Replies to setup commands; DeliverReply has already passed them on.
                    break;
                #endregion

                #region Data Reports
                case InputReport.BtnsOnly:
                case InputReport.BtnsAcc:
                case InputReport.BtnsExt:
                case InputReport.BtnsAccIR:
                case InputReport.BtnsExtB:
                case InputReport.BtnsAccExt:
                case InputReport.BtnsIRExt:
                case InputReport.BtnsAccIRExt:
                case InputReport.ExtOnly:
                    // While the setup runs, the data may not match the current type yet.
                    if (_state != null && !_configuring)
                    {
                        _state.Update(report);
                        var arg = new NintrollerStateEventArgs(_currentType, _state, BatteryLevel);

                        try
                        {
                            // got an access violation here once
                            //StateUpdate(this, arg);

                            // let's try not including the sender
                            StateUpdate(null, arg);
                        }
                        #if DEBUG
                        catch (Exception ex)
                        {
                            Debug.WriteLine("State Update Exception: " + ex.Message);
                        }
#else
                        catch (Exception)
                        {
                        }
#endif
                        CheckPassthrough();
                    }
                    break;
                #endregion

                default:
                    Log("Unexpected Report type: " + input.ToString("x"));
                    break;
            }
        }

        #endregion

        #region General

        internal static float Normalize(int raw, int min, int center, int max)
        {
            if (raw == center) return 0;

            float actual = raw - center;
            float range = 0;

            if (raw > center)
            {
                range = max - center;
            }
            else
            {
                range = center - min;
            }

            if (range == 0) return 0;

            return actual / range;
        }
        
        internal static float Normalize(int raw, int min, int center, int max, int dead)
        {
            float actual = 0;
            float range = 0;

            if (Math.Abs(center - raw) <= dead)
            {
                return 0f;
            }
            else
            {
                if (raw > center)
                {
                    actual = raw - (center + dead);
                    range = max - (center + dead);
                }
                else if (raw < center)
                {
                    actual = raw - (center - dead);
                    range = (center - dead) - min;
                }
            }

            if (range == 0)
                return 0f;

            return actual / range;
        }

        internal static float Normalize(int raw, int min, int center, int max, int deadP, int deadN)
        {
            float actual = 0;
            float range = 0;
            
            if (raw - center <= deadP && raw - center >= deadN)
            {
                return 0f;
            }
            else
            {
                if (raw > center)
                {
                    actual = raw - (center + deadP);
                    range = max - (center + deadP);
                }
                else if (raw < center)
                {
                    actual = raw - deadN - center;
                    range = (center + deadN) - min;
                }
            }

            if (range == 0)
                return 0f;

            return actual / range;
        }

        internal static float Normalize(float raw, float min, float center, float max, float dead)
        {
            float availableRange = 0f;
            float actualValue = 0f;

            if (Math.Abs(center - raw) < dead)
            {
                return 0f;
            }
            else if (raw - center > 0)
            {
                availableRange = max - (center + dead);
                actualValue = raw - (center + dead);

                return (actualValue / availableRange);
            }
            else
            {
                availableRange = center - dead - min;
                actualValue = raw - center;

                return (actualValue / availableRange) - 1f;
            }
        }

        /// <summary>
        /// Sets the LEDs to a reversed binary display.
        /// </summary>
        /// <param name="bin">Decimal binary value to use (0 - 15).</param>
        public void SetBinaryLEDs(int bin)
        {
            _led1 = (bin & 0x01) > 0;
            _led2 = (bin & 0x02) > 0;
            _led3 = (bin & 0x04) > 0;
            _led4 = (bin & 0x08) > 0;

            ApplyLEDs();
        }

        /// <summary>
        /// Sets the LEDs to correspond with the player number.
        /// (e.g. 1 = 1st LED &amp; 4 = 4th LED)
        /// </summary>
        /// <param name="num">Player LED to set (0 - 15)</param>
        public void SetPlayerLED(int num)
        {
            // 1st LED
            if (num == 1 || num == 5 || num == 8 || num == 10 || num == 11 || num > 12)
                _led1 = true;
            else
                _led1 = false;

            // 2nd LED
            if (num == 2 || num == 5 || num == 6 || num == 9 || num == 11 || num == 12 || num > 13)
                _led2 = true;
            else
                _led2 = false;

            // 3rd LED
            if (num == 3 || num == 6 || num == 7 || num == 8 || num == 11 || num == 12 || num == 13 || num == 15)
                _led3 = true;
            else
                _led3 = false;

            // 4th LED
            if (num == 4 || num == 7 || num == 9 || num == 10 || num > 11)
                _led4 = true;
            else
                _led4 = false;

            ApplyLEDs();
        }

        /// <summary>
        /// Forces the controller to be read as the provided type.
        /// </summary>
        /// <param name="type">Type to be parsed as. Setting it to Unknown or Partially Inserted clears it.</param>
        public void ForceControllerType(ControllerType type)
        {
            _forceType = type;

            if (_connected)
            {
                GetStatus();
            }
        }

        /// <summary>
        /// Stop reading from the device
        /// </summary>
        public void StopReading()
        {
            _reading = false;
            _connected = false;
            ResetSetup();
            StopBatteryPolling();
            _lastBatteryPercent = -1;
        }

        #endregion

        #region Calibration

        /// <summary>
        /// Sets the device's calibrations based on a preset.
        /// </summary>
        /// <param name="preset">Preset to be used.</param>
        public void SetCalibration(Calibrations.CalibrationPreset preset)
        {
            if (_state != null)
                _state.SetCalibration(preset);

            if (_calibrations != null)
                _calibrations.SetCalibrations(preset);
        }
        /// <summary>
        /// Sets the device's calibrations based on a string.
        /// </summary>
        /// <param name="calibrationStorageString">Calibration storage string to use.</param>
        public void SetCalibration(string calibrationStorageString)
        {
            _calibrations.SetCalibrations(calibrationStorageString);
            
            // TODO: apply 
        }
        /// <summary>
        /// Sets the controller calibration for the Wiimote
        /// </summary>
        /// <param name="wiimoteCalibration">The Wiimote Struct with the calibration values to use</param>
        public void SetCalibration(Wiimote wiimoteCalibration)
        {
            _calibrations.WiimoteCalibration = wiimoteCalibration;

            if (_state != null &&(
                _currentType == ControllerType.Wiimote || 
                _currentType == ControllerType.Nunchuk || 
                _currentType == ControllerType.NunchukB ||
                _currentType == ControllerType.ClassicController || 
                _currentType == ControllerType.ClassicControllerPro) ||
                _currentType == ControllerType.Guitar)
            {
                _state.SetCalibration(wiimoteCalibration);
            }
        }
        /// <summary>
        /// Sets the controller calibration for the Nunchuk
        /// </summary>
        /// <param name="nunchukCalibration">The Nunchuk Struct with the calibration values to use</param>
        public void SetCalibration(Nunchuk nunchukCalibration)
        {
            _calibrations.NunchukCalibration = nunchukCalibration;

            if (_currentType == ControllerType.Nunchuk || _currentType == ControllerType.NunchukB)
            {
                _state.SetCalibration(nunchukCalibration);
            }
        }
        /// <summary>
        /// Sets the controller calibration for the Classic Controller
        /// </summary>
        /// <param name="classicCalibration">The ClassicController Struct with the calibration values to use</param>
        public void SetCalibration(ClassicController classicCalibration)
        {
            _calibrations.ClassicCalibration = classicCalibration;

            if (_currentType == ControllerType.ClassicController)
            {
                _state.SetCalibration(classicCalibration);
            }
        }
        /// <summary>
        /// Sets the controller calibration for the Classic Controller Pro
        /// </summary>
        /// <param name="classicProCalibration">The ClassicControllerPro Struct with the calibration values to use</param>
        public void SetCalibration(ClassicControllerPro classicProCalibration)
        {
            _calibrations.ClassicProCalibration = classicProCalibration;

            if (_currentType == ControllerType.ClassicControllerPro)
            {
                _state.SetCalibration(classicProCalibration);
            }
        }
        /// <summary>
        /// Sets the controller calibration for the Pro Controller
        /// </summary>
        /// <param name="proCalibration">The ProController Struct with the calibration values to use</param>
        public void SetCalibration(ProController proCalibration)
        {
            _calibrations.ProCalibration = proCalibration;

            if (_state != null && _currentType == ControllerType.ProController)
            {
                _state.SetCalibration(proCalibration);
            }
        }
        public void SetCalibration(Guitar gutCalibration)
        {
            _calibrations.GuitarCalibration = gutCalibration;

            if (_state != null && _currentType == ControllerType.Guitar)
            {
                _state.SetCalibration(gutCalibration);
            }
        }

        #endregion
    }

    #region New Event Args

    /// <summary>
    /// Class for controller state update.
    /// </summary>
    public class NintrollerStateEventArgs : EventArgs
    {
        /// <summary>
        /// The controller type being updated.
        /// </summary>
        public ControllerType controllerType;
        /// <summary>
        /// The controller's updated state.
        /// </summary>
        public INintrollerState state;
        /// <summary>
        /// The controller's last known battery level.
        /// </summary>
        public BatteryStatus batteryLevel;
        
        /// <summary>
        /// Create the event argument with provided parameters.
        /// </summary>
        /// <param name="type">The controller type.</param>
        /// <param name="newState">The updated controller state.</param>
        /// <param name="battery">The controller's last known battery level.</param>
        public NintrollerStateEventArgs(ControllerType type, INintrollerState newState, BatteryStatus battery)
        {
            controllerType = type;
            state          = newState;
            batteryLevel   = battery;
        }
    }

    /// <summary>
    /// Class for extension change event.
    /// </summary>
    public class NintrollerExtensionEventArgs : EventArgs
    {
        /// <summary>
        /// The updated controller type.
        /// </summary>
        public ControllerType controllerType;

        /// <summary>
        /// Create an instance with the provided new type.
        /// </summary>
        /// <param name="type">The new type of the controller</param>
        public NintrollerExtensionEventArgs(ControllerType type)
        {
            controllerType = type;
        }
    }

    /// <summary>
    /// Class for low battery event.
    /// </summary>
    public class LowBatteryEventArgs : EventArgs
    {
        /// <summary>
        /// The current battery level of the controller.
        /// </summary>
        public BatteryStatus batteryLevel;

        /// <summary>
        /// Create an instance with the changed battery level.
        /// </summary>
        /// <param name="level">Current battery level of the controller.</param>
        public LowBatteryEventArgs(BatteryStatus level)
        {
            batteryLevel = level;
        }
    }

    /// <summary>
    /// Class for disconnected event.
    /// </summary>
    public class DisconnectedEventArgs : EventArgs
    {
        /// <summary>
        /// Exception thrown if applicable.
        /// </summary>
        public Exception error;

        /// <summary>
        /// Creates instance using provided exception.
        /// </summary>
        /// <param name="err">Exception thrown when disconnect detected.</param>
        public DisconnectedEventArgs(Exception err)
        {
            error = err;
        }
    }

    #endregion

}