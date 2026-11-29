using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NintrollerLib;
using Shared;
using Shared.Windows;

namespace MotionPad
{
    /// <summary>
    /// Interaction logic for NintyControl.xaml
    /// </summary>
    public partial class NintyControl : UserControl, IDeviceControl
    {
        public delegate void TypeUpdate(ControllerType type);
        public event TypeUpdate OnTypeChange;       // Called on extension changes
        public event Action OnDisconnect;           // Called when disconnected
        public event Action<DevicePrefs> OnPrefsChange;
        public event Action<bool[]> OnRumbleSubscriptionChange;

        internal CommonStream _stream;               // Controller stream to the device
        internal Nintroller _nintroller;            // Physical Controller Device
        internal INintyControl _controller;         // Visual Controller Representation
        internal AssignmentCollection _clipboard;   // Assignments to be pasted
        internal string _selectedInput;             // Controller's input to be effected by change
        internal ShiftState _currentState;          // Current shift state being applied
        internal Shared.DeviceInfo _info;           // Info on this device, HID path, Type

        internal XInputDirector _scp;                  // Quick reference to SCP Director
        internal Dictionary<string, AssignmentCollection>[] _assignments;

        private bool _lastHomeForRecenter;             // Motion Plus: Home button recenters the gyro

        private bool[] _rumbleSubscriptions = new bool[4];
        private INintrollerState _frameState;          // Input state currently being applied (see ChangeState)

        // For Testing
        internal Shared.DummyDevice _dummy;

        public int ShiftIndex
        {
            get
            {
                return (int)_currentState;
            }
        }

        public ShiftState CurrentShiftState
        {
            get
            {
                return _currentState;
            }
        }

        public bool Connected { get { return _nintroller != null && _nintroller.Connected; } }

        public NintyControl()
        {
            _currentState = ShiftState.None;
            InitializeComponent();
            Loaded += UserControl_Loaded;
            subMenu.Loaded += ContextMenu_Loaded;
        }

        public NintyControl(DeviceInfo deviceInfo) : this()
        {
            _assignments = new[] {
                new Dictionary<string, AssignmentCollection>(),
                new Dictionary<string, AssignmentCollection>(),
                new Dictionary<string, AssignmentCollection>(),
                new Dictionary<string, AssignmentCollection>()
            };

            _info = deviceInfo;
            _scp = XInputDirector.Access;
        }

        public NintyControl(DeviceInfo deviceInfo, CommonStream stream) : this(deviceInfo)
        {
            _stream = stream;
        }

        public DeviceInfo GetDeviceInfo()
        {
            return _info;
        }

        public void ChangeState(ShiftState newState)
        {
            if (_currentState != newState)
            {
                // TODO: This would unpress any keys from all controllers, make it device specific
                KeyboardDirector.Access.Release();
                MouseDirector.Access.Release();
                _currentState = newState;

                // Buttons still held across the change must not count as new presses for the shift
                // assignments of the new state (they would fire at once, e.g. jump straight back).
                if (_assignments != null && _frameState != null)
                {
                    foreach (var pair in _assignments[(int)newState])
                    {
                        if (pair.Value != null && pair.Value.ShiftAssignment)
                        {
                            ((ShiftAssignment)pair.Value.Assignments[0]).SyncInput(_frameState.GetValue(pair.Key));
                        }
                    }
                }

                _nintroller.SetPlayerLED((int)newState + 1);

                if (!MainWindow.Instance.WindowHidden)
                {
                    Dispatcher.Invoke(new Action(() =>
                     {
                         if (newState == ShiftState.None) _controller.ChangeLEDs(true, false, false, false);
                         else if (newState == ShiftState.Red) _controller.ChangeLEDs(false, true, false, false);
                         else if (newState == ShiftState.Blue) _controller.ChangeLEDs(false, false, true, false);
                         else if (newState == ShiftState.Green) _controller.ChangeLEDs(false, false, false, true);
                     }));
                }
            }
        }

        public bool Connect()
        {
            bool success = false;

            if (_info.DevicePath != null && _info.DevicePath.StartsWith("Dummy"))
            {
                if (_info.DevicePath.Contains("Wiimote"))
                {
                    _dummy = new DummyDevice(Calibrations.Defaults.WiimoteDefault);
                }
                else
                {
                    _dummy = new DummyDevice(Calibrations.Defaults.ProControllerDefault);
                }

                _nintroller = new Nintroller(_dummy, ControllerType.Unknown);

                var dumWin = new Windows.DummyWindow(_dummy);
                dumWin.Show();

                OnDisconnect += () =>
                {
                    dumWin.Close();
                };
            }
            else
            {
                if (_stream == null)
                {
                    _stream = new WinBtStream(_info.DevicePath);
                }

                _nintroller = new Nintroller(_stream, _info.PID);
            }

            _nintroller.StateUpdate += _nintroller_StateUpdate;
            _nintroller.ExtensionChange += _nintroller_ExtensionChange;
            _nintroller.LowBattery += _nintroller_LowBattery;
            _nintroller.BatteryChange += _nintroller_BatteryChange;
            StartIdleWatch();

            // TODO: Seems OpenConnection() can still succeed on toshiba w/o device connected
            if (_dummy != null || _stream.OpenConnection())
            {
                _nintroller.BeginReading();

                _nintroller.GetStatus();
                    _nintroller.SetPlayerLED(1);

                // We need a function we can await for the type to come back
                // But the hint type may be present
                CreateController(_nintroller.Type);
                
                if (_controller != null)
                {
                    UpdateAlignment();

                    success = true;
                    _nintroller.SetDefaultReportType();
                }
                else
                {
                    // Controller type not supported or unknown, teardown?
                    //success = false;
                    success = true;
                }

                _nintroller.Disconnected += _nintroller_Disconnected;
            }
#if DEBUGz
            else
            {
                _controller = new ProControl(Calibrations.Defaults.ProControllerDefault);
                SetupController();
                success = true;
            }
#else
            else
            {
                //MessageBox.Show("Could not connect to device!");
                success = false;
            }
#endif
            return success;
        }

        public void Disconnect()
        {
            StopRumblePulse();
            StopIdleWatch();
            _nintroller.StopReading();

            _nintroller.StateUpdate -= _nintroller_StateUpdate;
            _nintroller.ExtensionChange -= _nintroller_ExtensionChange;
            _nintroller.LowBattery -= _nintroller_LowBattery;
            _nintroller.BatteryChange -= _nintroller_BatteryChange;
            _nintroller.Disconnected -= _nintroller_Disconnected;

            if (_stream != null)
                _stream.Close();

            if (_dummy != null)
                _dummy.Close();

            if (_controller != null)
            {
                _controller.OnChangeLEDs -= SetLeds;
                _controller.OnInputSelected -= InputSelected;
                _controller.OnInputRightClick -= InputOpenMenu;
                _controller.OnQuickAssign -= QuickAssignment;
                _controller.OnRemoveInputs -= RemoveAssignments;
                (_controller as UserControl).Loaded -= NintyControl_Loaded;

                if (_controller is WiiControl)
                {
                    ((WiiControl)_controller).OnJoystickCalibrated -= _nintroller_JoystickCalibrated;
                    ((WiiControl)_controller).OnTriggerCalibrated -= _nintroller_TriggerCalibrated;
                }            }

            _view.Child = null;
            _controller = null;

            if (AppPrefs.Instance.autoAddXInputDevices)
            {
                DisconnectXInput();
            }

            OnDisconnect?.Invoke();
        }

        private void DisconnectXInput()
        {
            // Only disconnect if associated with exactly 1 device.
            int count = 0;
            int index = 0;
            for (int i = 0; i < _rumbleSubscriptions.Length; i++)
            {
                if (_rumbleSubscriptions[i])
                {
                    count += 1;
                    index = i;
                }
            }

            if (count == 1)
            {
                XInputDirector.Access.DisconnectDevice((XInputDirector.XInput_Device)(index + 1));
            }
        }

        public void AddRumble(bool state)
        {
            // TODO: Consider when one is turned off while another is still on
            _nintroller.RumbleEnabled = state;
        }

        private void LoadCalibrations(DevicePrefs prefs)
        {
            ProController proCalibration = Calibrations.Defaults.ProControllerDefault;
            Wiimote wmCalibration = Calibrations.Defaults.WiimoteDefault;
            Nunchuk nunCalibration = Calibrations.Defaults.NunchukDefault;
            ClassicController ccCalibration = Calibrations.Defaults.ClassicControllerDefault;
            ClassicControllerPro ccpCalibration = Calibrations.Defaults.ClassicControllerProDefault;
            Guitar gutCalibration = Calibrations.Defaults.GuitarDefault;
            
            foreach (var calibrationFile in prefs.calibrationFiles)
            {
                switch (calibrationFile.Key)
                {
                    case App.CAL_NUN_JOYSTICK:
                    case App.CAL_CC_LJOYSTICK:
                    case App.CAL_CC_RJOYSTICK:
                    case App.CAL_CCP_LJOYSTICK:
                    case App.CAL_CCP_RJOYSTICK:
                    case App.CAL_PRO_LJOYSTICK:
                    case App.CAL_PRO_RJOYSTICK:
                    case App.CAL_GUT_JOYSTICK:
                        Joystick joystick;
                        if (App.LoadFromFile<Joystick>(calibrationFile.Value, out joystick))
                        {
                            if (calibrationFile.Key == App.CAL_NUN_JOYSTICK) nunCalibration.joystick = joystick;
                            else if (calibrationFile.Key == App.CAL_CC_LJOYSTICK) ccCalibration.LJoy = joystick;
                            else if (calibrationFile.Key == App.CAL_CC_RJOYSTICK) ccCalibration.RJoy = joystick;
                            else if (calibrationFile.Key == App.CAL_CCP_LJOYSTICK) ccpCalibration.LJoy = joystick;
                            else if (calibrationFile.Key == App.CAL_CCP_RJOYSTICK) ccpCalibration.RJoy = joystick;
                            else if (calibrationFile.Key == App.CAL_PRO_LJOYSTICK) proCalibration.LJoy = joystick;
                            else if (calibrationFile.Key == App.CAL_PRO_RJOYSTICK) proCalibration.RJoy = joystick;
                            else if (calibrationFile.Key == App.CAL_GUT_JOYSTICK) gutCalibration.joystick = joystick;
                        }
                        break;

                    case App.CAL_CC_LTRIGGER:
                    case App.CAL_CC_RTRIGGER:
                    case App.CAL_GUT_WHAMMY:
                        NintrollerLib.Trigger trigger;
                        if (App.LoadFromFile<NintrollerLib.Trigger>(calibrationFile.Value, out trigger))
                        {
                            if (calibrationFile.Key == App.CAL_CC_LTRIGGER) ccCalibration.L = trigger;
                            else if (calibrationFile.Key == App.CAL_CC_RTRIGGER) ccCalibration.R = trigger;
                            else if (calibrationFile.Key == App.CAL_GUT_WHAMMY) gutCalibration.whammyBar = trigger;
                        }
                        break;

                    case App.CAL_WII_IR:
                        // IR calibration files are saved as IRCalibration (see IRCalibrationPage)
                        if (App.LoadFromFile<Views.IRCalibration>(calibrationFile.Value, out var ir))
                        {
                            wmCalibration.irSensor.deadArea = ir.deadzone;
                            wmCalibration.irSensor.leftBounds = ir.leftBounds;
                            wmCalibration.irSensor.rightBounds = ir.rightBounds;
                            wmCalibration.irSensor.topBounds = ir.topBounds;
                            wmCalibration.irSensor.bottomBounds = ir.bottomBounds;
                            wmCalibration.irSensor.offscreenBehavior = ir.offscreenBehavior;
                            wmCalibration.irSensor.minimumVisiblePoints = ir.minVisiblePoints;
                        }
                        break;
                }
            }

            _nintroller.SetCalibration(proCalibration);
            _nintroller.SetCalibration(wmCalibration);
            _nintroller.SetCalibration(nunCalibration);
            _nintroller.SetCalibration(ccCalibration);
            _nintroller.SetCalibration(ccpCalibration);
            _nintroller.SetCalibration(gutCalibration);
        }

        private void CreateController(ControllerType type)
        {
            var prefs = AppPrefs.Instance.GetDevicePreferences(_info.DevicePath);
            if (prefs != null)
            {
                LoadCalibrations(prefs);
                ApplyGyroPrefs(prefs);
            }

            switch (type)
            {
                case ControllerType.ProController:
                    _controller = new ProControl(_info.DeviceID);
                    ((ProControl)_controller).OnJoyCalibrated += _nintroller_JoystickCalibrated;
                    break;

                case ControllerType.Wiimote:
                case ControllerType.PartiallyInserted:
                case ControllerType.Nunchuk:
                case ControllerType.NunchukB:
                case ControllerType.ClassicController:
                case ControllerType.ClassicControllerPro:
                case ControllerType.Guitar:
                case ControllerType.TaikoDrum:
                case ControllerType.MotionPlus:
                case ControllerType.MotionPlusNunchuk:
                    ResetAssignments();
                    _controller = new WiiControl(_info.DeviceID);
                    ((WiiControl)_controller).OnChangeCameraSensitivty += (sen) =>
                    {
                        _nintroller.IRSensitivity = sen;
                    };
                    ((WiiControl)_controller).OnJoystickCalibrated += _nintroller_JoystickCalibrated;
                    ((WiiControl)_controller).OnTriggerCalibrated += _nintroller_TriggerCalibrated;
                    ((WiiControl)_controller).OnIRCalibrated += _nintroller_IRCalibrated;

                    if (type == ControllerType.MotionPlus || type == ControllerType.MotionPlusNunchuk)
                    {
                        ApplyMotionPlusDefaultAssignments(type);
                    }
                    break;
            }

            if (_controller != null)
            {
                _controller.ChangeLEDs(_nintroller.Led1, _nintroller.Led2, _nintroller.Led3, _nintroller.Led4);
                _controller.OnChangeLEDs += SetLeds;
                _controller.OnInputSelected += InputSelected;
                _controller.OnInputRightClick += InputOpenMenu;
                _controller.OnQuickAssign += QuickAssignment;
                _controller.OnRemoveInputs += RemoveAssignments;
                if (!(_controller as UserControl).IsLoaded)
                {
                    (_controller as UserControl).Loaded += NintyControl_Loaded;
                }
            }
            RefreshToolTips();
            OnMappingChanged?.Invoke();
        }

        /// <summary>
        /// Populates ShiftState.None with a default Xbox 360 mapping for the Wiimote+Motion
        /// Plus(+Nunchuk) combo: Nunchuk stick -> left stick, gyro -> right stick, Wiimote
        /// buttons -> face/shoulder buttons. Only runs once (skipped if a profile was already
        /// loaded or a default already applied), and only for the two Motion Plus controller
        /// types - every other type in this app has no automatic default, so this doesn't
        /// change behavior for anything that worked before.
        /// </summary>
        private void ApplyMotionPlusDefaultAssignments(ControllerType type)
        {
            var defaults = _assignments[(int)ShiftState.None];

            if (defaults.Count > 0)
            {
                // A saved profile was already loaded, or this has already run - don't clobber it.
                // Only complete our own defaults when a Nunchuk is plugged in later.
                if (_usingAutoDefaults && type == ControllerType.MotionPlusNunchuk)
                {
                    AddNunchukDefaultAssignments(defaults);
                }
                return;
            }

            _usingAutoDefaults = true;
            _nunchukDefaultsAdded = false;

            defaults.Add(INPUT_NAMES.WIIMOTE.UP, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Up) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.DOWN, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Down) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.LEFT, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Left) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.RIGHT, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Right) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.A, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.A) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.B, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.B) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.ONE, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.X) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.TWO, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Y) }));
            // Same physical side as on an Xbox pad: Back on the left, Start (game menu) on the right.
            defaults.Add(INPUT_NAMES.WIIMOTE.MINUS, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Back) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.PLUS, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Start) }));
            defaults.Add(INPUT_NAMES.WIIMOTE.HOME, new AssignmentCollection(new List<IAssignment> { new XInputButtonAssignment(X360Button.Guide) }));

            // Right stick: gyro. Pitch (tilting the tip up/down) looks up/down, yaw (turning
            // left/right) turns the camera left/right. Roll isn't mapped to anything by default.
            defaults.Add(INPUT_NAMES.MOTION_PLUS.GYROUP, new AssignmentCollection(new List<IAssignment> { new XInputAxisAssignment(X360Axis.RY_Hi) }));
            defaults.Add(INPUT_NAMES.MOTION_PLUS.GYRODOWN, new AssignmentCollection(new List<IAssignment> { new XInputAxisAssignment(X360Axis.RY_Lo) }));
            defaults.Add(INPUT_NAMES.MOTION_PLUS.GYROLEFT, new AssignmentCollection(new List<IAssignment> { new XInputAxisAssignment(X360Axis.RX_Lo) }));
            defaults.Add(INPUT_NAMES.MOTION_PLUS.GYRORIGHT, new AssignmentCollection(new List<IAssignment> { new XInputAxisAssignment(X360Axis.RX_Hi) }));

            if (type == ControllerType.MotionPlusNunchuk)
            {
                AddNunchukDefaultAssignments(defaults);
            }
        }

        // True while the mapping is the automatic default (no profile loaded).
        private bool _usingAutoDefaults;
        private bool _nunchukDefaultsAdded;

        private void AddNunchukDefaultAssignments(Dictionary<string, AssignmentCollection> defaults)
        {
            // Once only, so that assignments the user removes afterwards stay removed.
            if (_nunchukDefaultsAdded) return;
            _nunchukDefaultsAdded = true;

            void Add(string input, IAssignment assignment)
            {
                if (!defaults.ContainsKey(input))
                {
                    defaults.Add(input, new AssignmentCollection(new List<IAssignment> { assignment }));
                }
            }

            Add(INPUT_NAMES.NUNCHUK.UP, new XInputAxisAssignment(X360Axis.LY_Hi));
            Add(INPUT_NAMES.NUNCHUK.DOWN, new XInputAxisAssignment(X360Axis.LY_Lo));
            Add(INPUT_NAMES.NUNCHUK.RIGHT, new XInputAxisAssignment(X360Axis.LX_Hi));
            Add(INPUT_NAMES.NUNCHUK.LEFT, new XInputAxisAssignment(X360Axis.LX_Lo));
            Add(INPUT_NAMES.NUNCHUK.C, new XInputButtonAssignment(X360Button.LB));
            Add(INPUT_NAMES.NUNCHUK.Z, new XInputButtonAssignment(X360Button.RB));
        }

        private void NintyControl_Loaded(object sender, RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(_controller as UserControl);
        }

        private void UpdateAlignment()
        {
            if (_controller != null)
            {
                _view.Child = _controller as UserControl;
                ((UserControl)_view.Child).HorizontalAlignment = HorizontalAlignment.Left;
                ((UserControl)_view.Child).VerticalAlignment = VerticalAlignment.Top;
                Globalization.ApplyTranslations(_view);
            }
        }

        public void LoadProfile(string fileName)
        {
            AssignmentProfile loadedProfile = null;

            if (!App.LoadFromFile<AssignmentProfile>(fileName, out loadedProfile))
            {
                MainWindow.Instance?.ShowNotice(Globalization.TranslateFormat("Calibration_Load_Error_Msg", fileName), true);
            }
            
            if (loadedProfile != null)
            {
                _assignments = loadedProfile.ToAssignmentArray(this);
                _usingAutoDefaults = false;

                // Reads rumble device settings
                for (byte i = 0; i < 4; i++)
                {
                    if (loadedProfile.RumbleDevices[i])
                    {
                        XInputDirector.Access.SubscribeToRumble((XInputDirector.XInput_Device)(i + 1), ApplyRumble);
                    }
                    else if (_rumbleSubscriptions[i])
                    {
                        XInputDirector.Access.UnSubscribeToRumble((XInputDirector.XInput_Device)(i + 1), ApplyRumble);
                    }
                }

                _rumbleSubscriptions = loadedProfile.RumbleDevices;
                OnRumbleSubscriptionChange?.Invoke(_rumbleSubscriptions);
                RefreshToolTips();
                CurrentProfilePath = fileName;
                OnMappingChanged?.Invoke();
            }
        }

        public void ResetAssignments()
        {
            // Reset any currently triggered assignments
            _nintroller_StateUpdate(_nintroller, new NintrollerStateEventArgs(_nintroller.Type, Calibrations.Defaults.NunchukDefault, BatteryStatus.High));
            _nintroller_StateUpdate(_nintroller, new NintrollerStateEventArgs(_nintroller.Type, Calibrations.Defaults.ClassicControllerDefault, BatteryStatus.High));
            _nintroller_StateUpdate(_nintroller, new NintrollerStateEventArgs(_nintroller.Type, Calibrations.Defaults.ClassicControllerProDefault, BatteryStatus.High));
            _nintroller_StateUpdate(_nintroller, new NintrollerStateEventArgs(_nintroller.Type, Calibrations.Defaults.GuitarDefault, BatteryStatus.High));
        }

        #region Nintroller Events
        #region Idle disconnect
        private DateTime _lastActivity = DateTime.UtcNow;
        private readonly Dictionary<string, float> _activityBaseline = new Dictionary<string, float>();
        private System.Windows.Threading.DispatcherTimer _idleTimer;

        /// <summary>
        /// Buttons and sticks count as activity; motion and pointer inputs (accelerometer, tilt, IR, gyro)
        /// are ignored because they move all the time while the controller is just lying around.
        /// </summary>
        private void TrackActivity(string key, float value)
        {
            if (key.Contains("Acc") || key.Contains("TILT") || key.Contains("IR") || key.Contains("GYRO"))
            {
                return;
            }

            if (!_activityBaseline.TryGetValue(key, out float baseline) || Math.Abs(value - baseline) > 0.2f)
            {
                _activityBaseline[key] = value;
                _lastActivity = DateTime.UtcNow;
            }
        }

        private void StartIdleWatch()
        {
            _lastActivity = DateTime.UtcNow;
            _activityBaseline.Clear();

            if (_idleTimer == null)
            {
                _idleTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                _idleTimer.Tick += IdleTimer_Tick;
            }

            _idleTimer.Start();
        }

        private void StopIdleWatch()
        {
            _idleTimer?.Stop();
        }

        private void IdleTimer_Tick(object sender, EventArgs e)
        {
            int minutes = AppPrefs.Instance.idleDisconnectMinutes;
            if (minutes <= 0 || !Connected) return;

            if ((DateTime.UtcNow - _lastActivity).TotalMinutes >= minutes)
            {
                string name = _info?.DevicePath ?? "";
                var prefs = AppPrefs.Instance.GetDevicePreferences(_info?.DevicePath);
                if (!string.IsNullOrWhiteSpace(prefs?.nickname)) name = prefs.nickname;
                else name = DeviceStatus.FriendlyName(_nintroller.Type);

                Disconnect();
                MainWindow.Instance?.ShowNotice(Globalization.TranslateFormat("Notice_Idle_Disconnected", name, minutes), false);
            }
        }
        #endregion

        private const int LOW_BATTERY_PERCENT = 20;
        private bool _lowBatteryNotified;

        private void _nintroller_BatteryChange(int percent)
        {
            // Warn once when the charge drops to 20 % or less; re-arm when it has recovered (new batteries).
            if (percent > LOW_BATTERY_PERCENT + 5)
            {
                _lowBatteryNotified = false;
            }
            else if (percent <= LOW_BATTERY_PERCENT)
            {
                NotifyLowBattery();
            }
        }

        private void _nintroller_LowBattery(object sender, LowBatteryEventArgs e)
        {
            NotifyLowBattery();
        }

        private void NotifyLowBattery()
        {
            if (_lowBatteryNotified) return;
            _lowBatteryNotified = true;

            // Warn the user; the controller card also shows the low battery state.
            var name = DeviceStatus.FriendlyName(_nintroller.Type);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                MainWindow.Instance?.ShowTrayNotification(Globalization.Translate("Warning_Battery_Low"), name);
            }));
        }

        private void _nintroller_Disconnected(object sender, DisconnectedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Disconnect();

                if (!AppPrefs.Instance.suppressConnectionLost)
                    MainWindow.Instance?.ShowNotice(Globalization.Translate("Notice_Connection_Lost"), true);
            }));
        }

        private void _nintroller_ExtensionChange(object sender, NintrollerExtensionEventArgs e)
        {
            OnTypeChange?.Invoke(e.controllerType);

            // Handle the extension change
            Dispatcher.Invoke(new Action(() =>
            {
                CreateController(e.controllerType);

                if (_controller != null)
                {
                    UpdateAlignment();
                }
                else if (e.controllerType != ControllerType.FalseState)
                {
                    MainWindow.Instance?.ShowNotice(Globalization.Translate("Notice_Not_Supported"), true);
                }
            }));
        }

        private void _nintroller_StateUpdate(object sender, NintrollerStateEventArgs e)
        {
            // Use the input to apply assignments.
            // This should only be done if not modifying the assignments
            //_controller.ApplyInput(e.state);
            _frameState = e.state;

            if (_assignments != null)
            {
                foreach (var input in e.state.ToArray())
                {
                    TrackActivity(input.Key, input.Value);
                    //System.Diagnostics.Debug.WriteLine(string.Format("{0} :\t\t{1}", input.Key, input.Value));
                    if (_assignments[ShiftIndex].ContainsKey(input.Key))
                    {
                        _assignments[ShiftIndex][input.Key].ApplyAll(input.Value);
                    }
                }
            }

            LastState = e.state;

            // Home button recenters the Motion Plus gyro (on press, not held) - this runs
            // alongside, not instead of, Home's normal Xbox Guide button assignment above.
            if (HomeRecentersGyro && (e.controllerType == ControllerType.MotionPlus || e.controllerType == ControllerType.MotionPlusNunchuk))
            {
                bool homePressed = e.state.GetValue(INPUT_NAMES.WIIMOTE.HOME) > 0.5f;

                if (homePressed && !_lastHomeForRecenter)
                {
                    _nintroller.RecenterMotionPlus();
                }

                _lastHomeForRecenter = homePressed;
            }

            // Send any XInput changes
            //XInputDirector.Access.ApplyAll();
            // TODO: only update devices this controller is emulating
            _scp.ApplyAll();

            // Visaul should only be updated if tab is in view
            if (!MainWindow.Instance.WindowHidden)
            {
                Dispatcher.Invoke(new Action(() =>
                {
                    if (_controller != null && MainWindow.CurrentTab == this)
                    {
                        _controller.UpdateVisual(e.state);
                    }
                }));
            }
        }

        private void _nintroller_JoystickCalibrated(Joystick calibration, string target, string file = "")
        {
            switch (target)
            {
                case App.CAL_NUN_JOYSTICK:
                    var nCal = _nintroller.StoredCalibrations.NunchukCalibration;
                    nCal.joystick = calibration;
                    _nintroller.SetCalibration(nCal);
                    break;

                case App.CAL_CC_LJOYSTICK:
                case App.CAL_CC_RJOYSTICK:
                    var ccCal = _nintroller.StoredCalibrations.ClassicCalibration;
                    if (target.EndsWith("L")) ccCal.LJoy = calibration;
                    else ccCal.RJoy = calibration;
                    _nintroller.SetCalibration(ccCal);
                    break;

                case App.CAL_CCP_LJOYSTICK:
                case App.CAL_CCP_RJOYSTICK:
                    var ccpCal = _nintroller.StoredCalibrations.ClassicProCalibration;
                    if (target.EndsWith("L")) ccpCal.LJoy = calibration;
                    else ccpCal.RJoy = calibration;
                    _nintroller.SetCalibration(ccpCal);
                    break;

                case App.CAL_PRO_LJOYSTICK:
                case App.CAL_PRO_RJOYSTICK:
                    var proCal = _nintroller.StoredCalibrations.ProCalibration;
                    if (target.EndsWith("L")) proCal.LJoy = calibration;
                    else proCal.RJoy = calibration;
                    _nintroller.SetCalibration(proCal);
                    break;
            }

            AppPrefs.Instance.PromptToSaveCalibration(_info.DevicePath, target, file);
        }

        private void _nintroller_TriggerCalibrated(NintrollerLib.Trigger calibration, string target, string file = "")
        {
            switch (target)
            {
                case "ccLT":
                    var lCal = _nintroller.StoredCalibrations.ClassicCalibration;
                    lCal.L = calibration;
                    _nintroller.SetCalibration(lCal);
                    break;

                case "ccRT":
                    var rCal = _nintroller.StoredCalibrations.ClassicCalibration;
                    rCal.R = calibration;
                    _nintroller.SetCalibration(rCal);
                    break;
            }

            AppPrefs.Instance.PromptToSaveCalibration(_info.DevicePath, target, file);
        }

        private void _nintroller_IRCalibrated(Views.IRCalibration calibration, string file = "")
        {
            var wmCal = _nintroller.StoredCalibrations.WiimoteCalibration;
            wmCal.irSensor.deadArea = calibration.deadzone;
            wmCal.irSensor.leftBounds = calibration.leftBounds;
            wmCal.irSensor.rightBounds = calibration.rightBounds;
            wmCal.irSensor.topBounds = calibration.topBounds;
            wmCal.irSensor.bottomBounds = calibration.bottomBounds;
            wmCal.irSensor.offscreenBehavior = calibration.offscreenBehavior;
            wmCal.irSensor.minimumVisiblePoints = calibration.minVisiblePoints;
            _nintroller.SetCalibration(wmCal);

            AppPrefs.Instance.PromptToSaveCalibration(_info.DevicePath, App.CAL_WII_IR, file);
        }
        #endregion

        #region GUI Events
        private void btnConnect_Click(object sender, RoutedEventArgs e)
        {
            // Note: Code below was commented out because it was moved to Extension Change event
            // The idea here is that we change controls when the device type is discovered or changed
            // For Wiimote extensions, the type should be passed to the WiimoteControl.
            // If connection fails we inform the user and re-enable the Connect button.
            // If the controller type is unknown or not supported, the user has the option to
            // disconnect from the controller and the control element should look disabled

            //bool success = false;

            // We can set the sharing mode type, None fixes Dark Souls and may work on Windows 10 now.
            //if (_dummy == null)
            //    _stream.SharingMode = System.IO.FileShare.None;

            var didConnect = Connect();

            //btnDisconnect.IsEnabled = didConnect;
            //btnConnect.IsEnabled = !didConnect;

            //if (success)
            //{
            //    btnDisconnect.IsEnabled = true;
            //}
            //else
            //{
            //    MessageBox.Show("Could not connect to device!");
            //    btnConnect.IsEnabled = true;
            //}
        }

        private void btnDisconnect_Click(object sender, RoutedEventArgs e)
        {
            //btnDisconnect.IsEnabled = false;
            Disconnect();
            //btnConnect.IsEnabled = true;
        }

        private void btnSave_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog();
            dialog.FileName = _nintroller.Type.ToString() + "_profile";
            dialog.DefaultExt = ".wup";
            dialog.Filter = App.PROFILE_FILTER;

            bool? doSave = dialog.ShowDialog();

            if (doSave == true)
            {
                AssignmentProfile profile = new AssignmentProfile(_assignments);
                profile.RumbleDevices = _rumbleSubscriptions;
                if (App.SaveToFile<AssignmentProfile>(dialog.FileName, profile))
                {
                    CurrentProfilePath = dialog.FileName;
                    OnMappingChanged?.Invoke();
                }
            }
        }

        private void btnLoad_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.FileName = _nintroller.Type.ToString() + "_profile";
            dialog.DefaultExt = ".wup";
            dialog.Filter = App.PROFILE_FILTER;

            bool? doLoad = dialog.ShowDialog();

            if (doLoad == true && dialog.CheckFileExists)
            {
                LoadProfile(dialog.FileName);
            }
        }

        private void btnAddRumble_Click(object sender, RoutedEventArgs e)
        {
            var page = new Views.RumblePage(_rumbleSubscriptions);
            page.Open(() =>
            {
                for (byte i = 0; i < 4; i++)
                {
                    if (page.Result[i])
                    {
                        XInputDirector.Access.SubscribeToRumble((XInputDirector.XInput_Device)(i + 1), ApplyRumble);
                    }
                    else if (_rumbleSubscriptions[i])
                    {
                        XInputDirector.Access.UnSubscribeToRumble((XInputDirector.XInput_Device)(i + 1), ApplyRumble);
                    }
                }

                _rumbleSubscriptions = page.Result;
                OnRumbleSubscriptionChange?.Invoke(_rumbleSubscriptions);
            });
        }

        private void btnPrefs_Click(object sender, RoutedEventArgs e)
        {
            var prefs = AppPrefs.Instance.GetDevicePreferences(_info.DevicePath);
            if (prefs == null)
            {
                prefs = new DevicePrefs()
                {
                    deviceId = _info.DeviceID,
                    nickname = _nintroller.Type.ToString()
                };
            }

            var page = new Views.DevicePrefsPage(prefs, _nintroller.Type);
            page.Open(() =>
            {
                if (!page.DoSave) return;
                AppPrefs.Instance.SaveDevicePrefs(page.Preferences);
                _nintroller.GyroMaxDegreesPerSecond = page.Preferences.gyroMaxDegreesPerSecond;
                OnPrefsChange?.Invoke(page.Preferences);
            });
        }

        private void AssignMenu_Click(object sender, RoutedEventArgs e)
        {
            InputSelected(_selectedInput);
        }

        private void CopyMenu_Click(object sender, RoutedEventArgs e)
        {
            if (_assignments[dropShift.SelectedIndex].ContainsKey(_selectedInput))
            {
                _clipboard = _assignments[dropShift.SelectedIndex][_selectedInput];
            }
        }

        private void PasteMenu_Click(object sender, RoutedEventArgs e)
        {
            if (_assignments[dropShift.SelectedIndex].ContainsKey(_selectedInput))
            {
                _assignments[dropShift.SelectedIndex][_selectedInput] = _clipboard;
            }
            else
            {
                _assignments[dropShift.SelectedIndex].Add(_selectedInput, _clipboard);
            }
        }

        private void ClearMenu_Click(object sender, RoutedEventArgs e)
        {
            if (_assignments[dropShift.SelectedIndex].ContainsKey(_selectedInput))
            {
                _assignments[dropShift.SelectedIndex].Remove(_selectedInput);
            }
        }
        #endregion

        #region Control Events
        private void SetLeds(bool[] values)
        {
            if (_nintroller != null && (values ?? new bool[0]).Length == 4)
            {
                _nintroller.Led1 = values[0];
                _nintroller.Led2 = values[1];
                _nintroller.Led3 = values[2];
                _nintroller.Led4 = values[3];
            }
        }

        private void InputSelected(string key) => EditInput(key, null);

        /// <summary>Opens the assignment editor for one input in the current shift state; <paramref name="onClosed"/> runs once the page is closed.</summary>
        public void EditInput(string key, Action onClosed)
        {
            Views.InputsPage win;
            int targetShiftIndex = dropShift.SelectedIndex;

            if (_assignments[targetShiftIndex].ContainsKey(key))
            {
                win = new Views.InputsPage(this, _assignments[targetShiftIndex][key]);
            }
            else
            {
                win = new Views.InputsPage(this);
            }

            win.Open(() =>
            {
                if (win.Apply) ApplyInputs(key, targetShiftIndex, win.Result);
                onClosed?.Invoke();
            });
        }

        private void ApplyInputs(string key, int targetShiftIndex, AssignmentCollection result)
        {
            if (_assignments[targetShiftIndex].ContainsKey(key))
            {
                // If replacing a Shift Assignment, clear others that were set from the code below
                if (_assignments[targetShiftIndex][key].Assignments.Count == 1 && _assignments[targetShiftIndex][key].Assignments[0] is ShiftAssignment)
                {
                    var shift = _assignments[targetShiftIndex][key].Assignments[0] as ShiftAssignment;
                    if (shift.Toggles)
                    {
                        foreach (var state in shift.ToggleStates)
                        {
                            if ((int)state != targetShiftIndex)
                            {
                                _assignments[(int)state].Remove(key);
                            }
                        }
                    }
                    else if ((int)shift.TargetState != targetShiftIndex)
                    {
                        _assignments[(int)shift.TargetState].Remove(key);
                    }
                }

                _assignments[targetShiftIndex][key] = result;
            }
            else
            {
                _assignments[targetShiftIndex].Add(key, result);
            }

            // Shift assignments need to be the same on each ShiftIndex
            if (result.ShiftAssignment)
            {
                var shift = result.Assignments[0] as ShiftAssignment;

                if (shift.Toggles)
                {
                    foreach (var state in shift.ToggleStates)
                    {
                        InputSet(state, key, result);
                    }
                }
                else
                {
                    InputSet(shift.TargetState, key, result);
                }
            }

            _controller?.SetInputTooltip(key, result.ToString());
        }

        private void InputSet(ShiftState shift, string key, AssignmentCollection assignments)
        {
            if (_assignments[(int)shift].ContainsKey(key))
            {
                _assignments[(int)shift][key] = assignments;
            }
            else
            {
                _assignments[(int)shift].Add(key, assignments);
            }

            if (dropShift.SelectedIndex == (int)shift)
            {
                _controller?.SetInputTooltip(key, assignments.ToString());
            }
        }

        private void InputOpenMenu(string e)
        {
            _selectedInput = e;
            subMenu.IsOpen = true;
        }

        private void QuickAssignment(Dictionary<string, AssignmentCollection> assignments)
        {
            foreach (var item in assignments)
            {
                if (_assignments[dropShift.SelectedIndex].ContainsKey(item.Key))
                {
                    _assignments[dropShift.SelectedIndex][item.Key] = item.Value;
                }
                else
                {
                    _assignments[dropShift.SelectedIndex].Add(item.Key, item.Value);
                }

                _controller?.SetInputTooltip(item.Key, item.Value.ToString());
            }
        }

        private void RemoveAssignments(string[] list)
        {
            foreach (var item in list)
            {
                if (_assignments[dropShift.SelectedIndex].ContainsKey(item))
                    _assignments[dropShift.SelectedIndex].Remove(item);

                _controller?.SetInputTooltip(item, Globalization.Translate("Input_Unset"));
            }
        }
        
        private void ApplyRumble(byte leftMotor, byte rightMotor)
        {
            // The Wii Remote and Wii U Pro rumble motor only has on/off. Games ask for an intensity
            // (0-255), so approximate it by pulsing the motor: duty cycle = intensity.
            _rumbleLevel = Math.Max(leftMotor, rightMotor);

            if (_rumbleLevel == 0)
            {
                StopRumblePulse();
            }
            else if (_rumbleLevel == 255)
            {
                StopRumblePulse(false);
                _nintroller.RumbleEnabled = true;
            }
            else if (_rumbleTimer == null)
            {
                _rumbleTimer = new System.Threading.Timer(RumbleTick, null, 0, RUMBLE_PULSE_MS);
            }
        }

        private const int RUMBLE_PULSE_MS = 40;
        private int _rumbleLevel;
        private int _rumbleAccumulator;
        private System.Threading.Timer _rumbleTimer;

        private void RumbleTick(object state)
        {
            // Error-diffusion: on for a share of ticks equal to level/255
            _rumbleAccumulator += _rumbleLevel;
            bool on = _rumbleAccumulator >= 255;
            if (on) _rumbleAccumulator -= 255;

            try { _nintroller.RumbleEnabled = on; }
            catch { StopRumblePulse(false); }
        }

        private void StopRumblePulse(bool switchOff = true)
        {
            var timer = _rumbleTimer;
            _rumbleTimer = null;
            timer?.Dispose();
            _rumbleAccumulator = 0;
            if (switchOff)
            {
                _rumbleLevel = 0;
                _nintroller.RumbleEnabled = false;
            }
        }
        #endregion

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            // Wait to translate this when the children are availble.
            // (Loaded gets called when the control is created and again when the tab is clicked)
            if (VisualTreeHelper.GetChildrenCount(this) > 0)
            {
                Loaded -= UserControl_Loaded;
                Globalization.ApplyTranslations(this);
            }
        }

        private void ContextMenu_Loaded(object sender, RoutedEventArgs e)
        {
            subMenu.Loaded -= ContextMenu_Loaded;
            Globalization.ApplyTranslations(sender as ContextMenu);
        }

        private void dropShift_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_assignments != null)
            {
                RefreshToolTips();
            }
        }

        private void RefreshToolTips()
        {
            if(_controller != null)
            {
                _controller.ClearTooltips();

                foreach (var assignment in _assignments[dropShift.SelectedIndex])
                {
                    _controller.SetInputTooltip(assignment.Key, assignment.Value?.ToString() ?? "");
                }
            }

            OnMappingChanged?.Invoke();
        }

        #region API for the Controllers / Mapping pages

        /// <summary>Raised (on the UI thread) whenever assignments, the profile or the controller type change.</summary>
        public event Action OnMappingChanged;

        /// <summary>The underlying device, or null before the first connect.</summary>
        public Nintroller Device => _nintroller;

        public ControllerType CurrentType => _nintroller?.Type ?? _info?.Type ?? ControllerType.Unknown;

        /// <summary>Most recent input state (written from the reading thread; read-only snapshot use).</summary>
        public INintrollerState LastState { get; private set; }

        /// <summary>File the current mapping was loaded from or saved to; null for the built-in default.</summary>
        public string CurrentProfilePath { get; private set; }

        /// <summary>Whether a Home press also re-measures the gyro baseline.</summary>
        public bool HomeRecentersGyro { get; set; } = true;

        public void SaveProfileDialog() => btnSave_Click(this, new RoutedEventArgs());

        public void LoadProfileDialog() => btnLoad_Click(this, new RoutedEventArgs());

        public void OpenPreferences() => btnPrefs_Click(this, new RoutedEventArgs());

        public void OpenRumbleSettings() => btnAddRumble_Click(this, new RoutedEventArgs());

        /// <summary>Clears every shift state and re-applies the built-in default mapping (if this type has one).</summary>
        public void ResetToDefaultMapping()
        {
            foreach (var shiftState in _assignments)
            {
                shiftState.Clear();
            }

            var type = CurrentType;
            if (type == ControllerType.MotionPlus || type == ControllerType.MotionPlusNunchuk)
            {
                ApplyMotionPlusDefaultAssignments(type);
            }

            CurrentProfilePath = null;
            RefreshToolTips();
        }

        /// <summary>Human-readable output(s) for an input in the current shift state, or "Not mapped".</summary>
        public string DescribeInput(string key)
        {
            if (_assignments[ShiftIndex].TryGetValue(key, out var collection) && collection != null && collection.Assignments.Count > 0)
            {
                return MappingText.Describe(collection);
            }

            return Globalization.Translate("Mapping_Not_Mapped");
        }

        /// <summary>All virtual Xbox controllers this device's mapping sends to (any shift state).</summary>
        public HashSet<XInputDirector.XInput_Device> XboxTargets()
        {
            var targets = new HashSet<XInputDirector.XInput_Device>();
            foreach (var shiftState in _assignments)
            {
                foreach (var collection in shiftState.Values)
                {
                    if (collection == null) continue;
                    foreach (var assignment in collection.Assignments)
                    {
                        if (assignment is XInputButtonAssignment b) targets.Add(b.Device);
                        else if (assignment is XInputAxisAssignment a) targets.Add(a.Device);
                    }
                }
            }
            return targets;
        }

        /// <summary>Points every Xbox output of this mapping (and its rumble) at one virtual controller.</summary>
        public void SetXboxTarget(XInputDirector.XInput_Device device)
        {
            foreach (var shiftState in _assignments)
            {
                foreach (var collection in shiftState.Values)
                {
                    if (collection == null) continue;
                    foreach (var assignment in collection.Assignments)
                    {
                        if (assignment is XInputButtonAssignment b) b.Device = device;
                        else if (assignment is XInputAxisAssignment a) a.Device = device;
                    }
                }
            }

            // Follow with rumble: if this device took rumble from some Xbox controller, take it from the new one.
            bool hadRumble = false;
            for (byte i = 0; i < 4; i++)
            {
                if (_rumbleSubscriptions[i])
                {
                    hadRumble = true;
                    XInputDirector.Access.UnSubscribeToRumble((XInputDirector.XInput_Device)(i + 1), ApplyRumble);
                    _rumbleSubscriptions[i] = false;
                }
            }
            if (hadRumble)
            {
                int index = (int)device - 1;
                _rumbleSubscriptions[index] = true;
                XInputDirector.Access.SubscribeToRumble(device, ApplyRumble);
                OnRumbleSubscriptionChange?.Invoke(_rumbleSubscriptions);
            }

            RefreshToolTips();
        }

        public void ApplyGyroPrefs(DevicePrefs prefs)
        {
            if (prefs == null || _nintroller == null) return;
            _nintroller.GyroMaxDegreesPerSecond = prefs.gyroMaxDegreesPerSecond;
            _nintroller.GyroDeadzone = prefs.gyroDeadzone;
            _nintroller.GyroInvertYaw = prefs.gyroInvertYaw;
            _nintroller.GyroInvertPitch = prefs.gyroInvertPitch;
            HomeRecentersGyro = prefs.homeRecentersGyro;
        }

        #endregion
    }

    public interface INintyControl : IBaseControl
    {
        event Delegates.BoolArrDel OnChangeLEDs;
        void ApplyInput(INintrollerState state); // TODO: I have forgotten what I want to use this for
        void UpdateVisual(INintrollerState state);
        void ChangeLEDs(bool one, bool two, bool three, bool four);
        void SetInputTooltip(string inputName, string tooltip);
        void ClearTooltips();
    }
}