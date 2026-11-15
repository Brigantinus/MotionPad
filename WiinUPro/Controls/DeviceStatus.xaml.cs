using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shared;
using NintrollerLib;

namespace WiinUPro
{
    /// <summary>
    /// A controller card on the Controllers page. Owns the device's control (NintyControl for
    /// Nintendo devices, JoyControl for DirectInput joysticks) and shows its connection state,
    /// the virtual Xbox controller it plays as, and Motion Plus gyro controls.
    /// </summary>
    public partial class DeviceStatus : UserControl
    {
        public UserControl Control
        {
            get
            {
                if (Ninty != null)
                {
                    return Ninty;
                }
                else
                {
                    return Joy;
                }
            }
        }

        public DeviceInfo Info;
        public NintyControl Ninty;
        public JoyControl Joy;
        public Action<DeviceStatus, bool> ConnectClick;
        public Action<DeviceStatus, ControllerType> TypeUpdated;
        public Action<DeviceStatus> CloseTab;
        public Action<DeviceStatus, DevicePrefs> OnPrefsChange;
        public Action<DeviceStatus, bool[]> OnRumbleSubscriptionChange;

        /// <summary>The user clicked "Edit mapping".</summary>
        public Action<DeviceStatus> EditMappingRequested;

        /// <summary>The device now targets a different virtual Xbox controller (or connected/disconnected).</summary>
        public Action<DeviceStatus> XboxTargetsChanged;

        /// <summary>Name shown for this device (nickname if set).</summary>
        public string DisplayName => nickname.Text;

        private int extIndex = -1;
        private bool _updatingUi;
        private readonly DispatcherTimer _saveTimer;

        public bool Connected
        {
            get
            {
                if (Ninty != null)
                {
                    return Ninty.Connected;
                }

                if (Joy != null)
                {
                    return Joy.Connected;
                }

                return false;
            }
        }

        public DeviceStatus(DeviceInfo info, CommonStream stream = null)
        {
            InitializeComponent();

            Info = info;

            moreBtn.ToolTip = Globalization.Translate("Device_More");
            for (int i = 0; i < xboxTarget.Items.Count; i++)
            {
                ((ComboBoxItem)xboxTarget.Items[i]).Content = Globalization.TranslateFormat("Virtual_Name", i + 1);
            }
            // Cards are created after the window applied its translations, so do our own.
            Loaded += (s, e) => Globalization.ApplyTranslations(this);

            // Debounce writing prefs while a slider is being dragged.
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _saveTimer.Tick += (s, e) =>
            {
                _saveTimer.Stop();
                var p = Prefs;
                if (p != null) AppPrefs.Instance.SaveDevicePrefs(p);
            };

            if (info.InstanceGUID.Equals(Guid.Empty))
            {
                if (stream == null)
                {
                    Ninty = new NintyControl(Info);
                }
                else
                {
                    Ninty = new NintyControl(Info, stream);
                }

                Ninty.OnTypeChange += Ninty_OnTypeChange;
                Ninty.OnDisconnect += Ninty_OnDisconnect;
                Ninty.OnPrefsChange += Ninty_OnPrefsChange;
                Ninty.OnRumbleSubscriptionChange += Ninty_OnRumbleSubscriptionChange;
                // The mapping (and so its Xbox targets) can change after connecting, e.g. when the
                // Motion Plus activates and its default mapping is applied.
                Ninty.OnMappingChanged += () => Dispatcher.BeginInvoke(new Action(() =>
                {
                    RefreshLive();
                    if (Connected) XboxTargetsChanged?.Invoke(this);
                }));

                var prefs = AppPrefs.Instance.GetDevicePreferences(Info.DevicePath);
                if (prefs != null && !string.IsNullOrWhiteSpace(prefs.icon))
                {
                    nickname.Text = string.IsNullOrWhiteSpace(prefs.nickname) ? FriendlyName(info.Type) : prefs.nickname;
                }
                else
                {
                    UpdateType(info.Type);
                }
            }
            else
            {
                Joy = new JoyControl(Info);
                Joy.OnDisconnect += Ninty_OnDisconnect;
                Joy.OnPrefsChange += Ninty_OnPrefsChange;
                nickname.Text = JoyControl.ToName(Joy.Type);
                nunchukShape.Visibility = Visibility.Collapsed;
                menuDebug.Visibility = Visibility.Collapsed;
            }

            RefreshLive();
        }

        private DevicePrefs Prefs => AppPrefs.Instance.GetDevicePreferences(Info.DevicePath ?? Info.DeviceID);

        #region Device events

        private void Ninty_OnDisconnect()
        {
            CloseTab?.Invoke(this);
            RefreshLive();
            XboxTargetsChanged?.Invoke(this);
        }

        private void Ninty_OnTypeChange(ControllerType type)
        {
            Dispatcher.Invoke(new Action(() =>
            {
                UpdateType(type);
                TypeUpdated?.Invoke(this, type);
                RefreshLive();
            }));
        }

        private void Ninty_OnPrefsChange(DevicePrefs prefs)
        {
            if (!string.IsNullOrWhiteSpace(prefs.nickname))
            {
                nickname.Text = prefs.nickname;
            }

            Ninty?.ApplyGyroPrefs(prefs);
            OnPrefsChange?.Invoke(this, prefs);
            RefreshLive();
        }

        private void Ninty_OnRumbleSubscriptionChange(bool[] rumbleSubscriptions)
        {
            OnRumbleSubscriptionChange?.Invoke(this, rumbleSubscriptions);
        }

        #endregion

        public static string FriendlyName(ControllerType type)
        {
            switch (type)
            {
                case ControllerType.ProController: return "Pro Controller";
                case ControllerType.Other: return "GameCube Adapter";
                case ControllerType.Unknown: return "Wii Remote";
                default: return "Wiimote";
            }
        }

        public static string ExtensionText(ControllerType type)
        {
            switch (type)
            {
                case ControllerType.Wiimote: return Globalization.Translate("Ext_None");
                case ControllerType.Nunchuk:
                case ControllerType.NunchukB: return Globalization.Translate("Ext_Nunchuk");
                case ControllerType.ClassicController: return Globalization.Translate("Ext_Classic");
                case ControllerType.ClassicControllerPro: return Globalization.Translate("Ext_Classic_Pro");
                case ControllerType.Guitar: return Globalization.Translate("Ext_Guitar");
                case ControllerType.TaikoDrum: return Globalization.Translate("Ext_Taiko");
                case ControllerType.MotionPlus: return Globalization.Translate("Ext_MotionPlus");
                case ControllerType.MotionPlusNunchuk: return Globalization.Translate("Ext_MotionPlus_Nunchuk");
                case ControllerType.MotionPlusCC: return Globalization.Translate("Ext_MotionPlus_Classic");
                case ControllerType.PartiallyInserted: return Globalization.Translate("Ext_Partial");
                case ControllerType.ProController: return Globalization.Translate("Ext_Pro");
                case ControllerType.Other: return Globalization.Translate("Ext_GCN");
                default: return "";
            }
        }

        private static string BatteryText(BatteryStatus battery)
        {
            switch (battery)
            {
                case BatteryStatus.VeryLow: return Globalization.Translate("Battery_VeryLow");
                case BatteryStatus.Low: return Globalization.Translate("Battery_Low");
                case BatteryStatus.Medium: return Globalization.Translate("Battery_Medium");
                case BatteryStatus.High: return Globalization.Translate("Battery_High");
                default: return Globalization.Translate("Battery_Full");
            }
        }

        public void UpdateType(ControllerType type)
        {
            string img = "ProController_black_24.png";
            string deviceName = FriendlyName(type);

            switch (type)
            {
                case ControllerType.ProController:
                    img = "ProController_black_24.png";
                    break;

                case ControllerType.Wiimote:
                case ControllerType.MotionPlus:
                    img = "wiimote_black_24.png";
                    extIndex = 0;
                    break;

                case ControllerType.Nunchuk:
                case ControllerType.NunchukB:
                case ControllerType.MotionPlusNunchuk:
                    img = "Wiimote+Nunchuck_black_24.png";
                    extIndex = 1;
                    break;

                case ControllerType.ClassicController:
                    img = "Classic_black_24.png";
                    extIndex = 2;
                    break;

                case ControllerType.ClassicControllerPro:
                    img = "ClassicPro_black_24.png";
                    extIndex = 3;
                    break;

                case ControllerType.Guitar:
                    extIndex = 4;
                    break;

                case ControllerType.TaikoDrum:
                    extIndex = 5;
                    break;
            }

            nunchukShape.Visibility = (type == ControllerType.Nunchuk || type == ControllerType.NunchukB || type == ControllerType.MotionPlusNunchuk)
                ? Visibility.Visible : Visibility.Collapsed;

            var prefs = AppPrefs.Instance.GetDevicePreferences(Info.DevicePath);
            if (prefs != null)
            {
                if (!string.IsNullOrWhiteSpace(prefs.nickname))
                {
                    deviceName = prefs.nickname;
                }

                prefs.icon = img;
                AppPrefs.Instance.SaveDevicePrefs(prefs);

                string profileToLoad = string.Empty;

                if (extIndex > -1 && prefs.extensionProfiles.Length > extIndex && !string.IsNullOrEmpty(prefs.extensionProfiles[extIndex]))
                {
                    profileToLoad = prefs.extensionProfiles[extIndex] ?? string.Empty;
                }
                else if (!string.IsNullOrEmpty(prefs.defaultProfile))
                {
                    profileToLoad = prefs.defaultProfile ?? string.Empty;
                }

                if (AppPrefs.Instance.autoAddXInputDevices && AppPrefs.Instance.profileQueuing)
                {
                    profileToLoad = GetQueuedProfile(profileToLoad);
                }

                if (!string.IsNullOrWhiteSpace(profileToLoad))
                {
                    Ninty.LoadProfile(profileToLoad);
                }
            }

#if DEBUG
            if (Info.DevicePath != null && Info.DevicePath.StartsWith("Dummy"))
                nickname.Text = Info.DevicePath;
            else
#endif
                nickname.Text = deviceName;
        }

        private string GetQueuedProfile(string originalProfile)
        {
            string baseName = string.Empty;
            if (originalProfile.ToLower().EndsWith("_x1.wup"))
            {
                var i = originalProfile.ToLower().LastIndexOf("_x1.wup");
                baseName = originalProfile.Substring(0, i);
            }
            else if (originalProfile.ToLower().EndsWith(".wup"))
            {
                var i = originalProfile.ToLower().LastIndexOf(".wup");
                baseName = originalProfile.Substring(0, i);
            }

            if (string.IsNullOrEmpty(baseName))
            {
                return originalProfile;
            }

            // Figure out how many devices are already taken
            int deviceNum = (int)XInputDirector.XInput_Device.Device_A;
            for (; deviceNum <= (int)XInputDirector.XInput_Device.Device_D; deviceNum += 1)
            {
                if (XInputDirector.Access.IsConnected((XInputDirector.XInput_Device)deviceNum))
                    continue;

                var targetProfile = $"{baseName}_x{deviceNum}.wup";
                if (System.IO.File.Exists(targetProfile))
                {
                    _ = XInputDirector.Access.ConnectDevice((XInputDirector.XInput_Device)deviceNum);
                    return targetProfile;
                }
            }

            return originalProfile;
        }

        /// <summary>Updates every live part of the card (status, battery, Xbox target, gyro).</summary>
        public void RefreshLive()
        {
            _updatingUi = true;
            try
            {
                bool connected = Connected;
                var prefs = Prefs;

                connectBtn.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
                disconnectBtn.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
                menuAutoConnect.IsChecked = prefs?.autoConnect ?? false;
                menuDebug.IsEnabled = Ninty != null;

                statusText.Text = Globalization.Translate(connected ? "Status_Connected" : "Status_Not_Connected");
                statusPill.Background = (System.Windows.Media.Brush)FindResource(connected ? "SystemFillColorSuccessBackgroundBrush" : "SubtleFillColorSecondaryBrush");
                statusText.Foreground = (System.Windows.Media.Brush)FindResource(connected ? "SystemFillColorSuccessBrush" : "TextFillColorSecondaryBrush");
                statusDot.Fill = statusText.Foreground;

                if (!connected)
                {
                    details.Text = Globalization.Translate(Joy != null ? "Status_Not_Connected" : "Device_Hint_Connect");
                    playsAsRow.Visibility = Visibility.Collapsed;
                    gyroRow.Visibility = Visibility.Collapsed;
                    return;
                }

                if (Ninty?.Device != null)
                {
                    var device = Ninty.Device;
                    var parts = new[] { ExtensionText(device.Type), device.Type == ControllerType.Other ? "" : BatteryText(device.BatteryLevel) };
                    details.Text = string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

                    // Plays as
                    playsAsRow.Visibility = Visibility.Visible;
                    var targets = Ninty.XboxTargets();
                    bool hasXbox = targets.Count > 0;
                    xboxTarget.Visibility = hasXbox ? Visibility.Visible : Visibility.Collapsed;
                    noXboxText.Visibility = hasXbox ? Visibility.Collapsed : Visibility.Visible;
                    if (hasXbox)
                    {
                        var target = targets.Min();
                        xboxTarget.SelectedIndex = (int)target - 1;
                        bool plugged = targets.All(t => XInputDirector.Access.IsConnected(t));
                        xboxVisible.Visibility = plugged ? Visibility.Visible : Visibility.Collapsed;
                        plugInBtn.Visibility = plugged ? Visibility.Collapsed : Visibility.Visible;
                    }
                    else
                    {
                        xboxVisible.Visibility = Visibility.Collapsed;
                        plugInBtn.Visibility = Visibility.Collapsed;
                    }

                    // Gyro
                    if (device.HasGyro)
                    {
                        gyroRow.Visibility = Visibility.Visible;
                        bool calibrated = device.GyroCalibrated;
                        gyroPillText.Text = Globalization.Translate(calibrated ? "Gyro_Calibrated" : "Gyro_Calibrating");
                        gyroPill.Background = (System.Windows.Media.Brush)FindResource(calibrated ? "SystemFillColorAttentionBackgroundBrush" : "SystemFillColorCautionBackgroundBrush");
                        gyroPillText.Foreground = (System.Windows.Media.Brush)FindResource(calibrated ? "AccentTextFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");

                        if (prefs != null && !gyroSensitivity.IsMouseCaptureWithin && Math.Abs(gyroSensitivity.Value - prefs.gyroMaxDegreesPerSecond) > 0.5)
                        {
                            gyroSensitivity.Value = prefs.gyroMaxDegreesPerSecond;
                        }
                        gyroSensitivityText.Text = $"{gyroSensitivity.Value:0} °/s"; gyroSensitivityText.ToolTip = Globalization.TranslateFormat("Gyro_Full_Stick", gyroSensitivity.Value.ToString("0"));
                    }
                    else
                    {
                        gyroRow.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    details.Text = Globalization.Translate("Status_Connected");
                    playsAsRow.Visibility = Visibility.Collapsed;
                    gyroRow.Visibility = Visibility.Collapsed;
                }
            }
            finally
            {
                _updatingUi = false;
            }
        }

        public void AutoConnect()
        {
            if (!Connected)
            {
                connectBtn_Click(this, new RoutedEventArgs());
            }
        }

        #region UI events

        private void connectBtn_Click(object sender, RoutedEventArgs e)
        {
            bool result = false;
            if (Ninty != null)
            {
                result = Ninty.Connect();
            }
            else if (Joy != null)
            {
                result = Joy.Connect();

                var prefs = AppPrefs.Instance.GetDevicePreferences(Info.DeviceID);
                if (prefs != null && !string.IsNullOrEmpty(prefs.defaultProfile))
                {
                    Joy.LoadProfile(prefs.defaultProfile);
                }
            }

            ConnectClick?.Invoke(this, result);
            RefreshLive();
            XboxTargetsChanged?.Invoke(this);
        }

        private void disconnectBtn_Click(object sender, RoutedEventArgs e)
        {
            (Control as IDeviceControl)?.Disconnect();
        }

        private void moreBtn_Click(object sender, RoutedEventArgs e)
        {
            moreBtn.ContextMenu.PlacementTarget = moreBtn;
            moreBtn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            moreBtn.ContextMenu.IsOpen = true;
        }

        private void menuAutoConnect_Click(object sender, RoutedEventArgs e)
        {
            var prefs = Prefs;
            if (prefs == null) return;
            prefs.autoConnect = menuAutoConnect.IsChecked;
            AppPrefs.Instance.SaveDevicePrefs(prefs);
        }

        private void menuProperties_Click(object sender, RoutedEventArgs e)
        {
            if (Ninty != null)
            {
                Ninty.OpenPreferences();
                return;
            }

            var prefs = Prefs;
            if (prefs == null) return;
            var win = new Windows.DevicePrefsWindow(prefs) { Owner = Window.GetWindow(this) };
            win.ShowDialog();
            if (win.DoSave)
            {
                AppPrefs.Instance.SaveDevicePrefs(win.Preferences);
                Ninty_OnPrefsChange(win.Preferences);
            }
        }

        private void debug_Click(object sender, RoutedEventArgs e)
        {
            if (Ninty == null) return;
            if (!Ninty.Connected)
            {
                connectBtn_Click(sender, e);
            }

            if (Ninty.Connected)
            {
                var debugger = new Windows.DebugDeviceWindow(Ninty._nintroller);
                debugger.Show();
            }
        }

        private void xboxTarget_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingUi || Ninty == null || xboxTarget.SelectedIndex < 0) return;
            Ninty.SetXboxTarget((XInputDirector.XInput_Device)(xboxTarget.SelectedIndex + 1));
            XboxTargetsChanged?.Invoke(this);
            RefreshLive();
        }

        private void plugInBtn_Click(object sender, RoutedEventArgs e)
        {
            if (Ninty == null) return;
            foreach (var target in Ninty.XboxTargets())
            {
                if (!XInputDirector.Access.IsConnected(target))
                {
                    XInputDirector.Access.ConnectDevice(target);
                }
            }
            XboxTargetsChanged?.Invoke(this);
            RefreshLive();
        }

        private void editMappingBtn_Click(object sender, RoutedEventArgs e)
        {
            EditMappingRequested?.Invoke(this);
        }

        private void gyroSensitivity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (gyroSensitivityText == null) return; // during InitializeComponent
            gyroSensitivityText.Text = $"{gyroSensitivity.Value:0} °/s"; gyroSensitivityText.ToolTip = Globalization.TranslateFormat("Gyro_Full_Stick", gyroSensitivity.Value.ToString("0"));
            if (_updatingUi) return;

            var prefs = Prefs;
            if (prefs == null) return;
            prefs.gyroMaxDegreesPerSecond = gyroSensitivity.Value;
            Ninty?.ApplyGyroPrefs(prefs);
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void gyroSensitivity_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            gyroSensitivity.Value = Gyroscope.DefaultMaxDegreesPerSecond;
        }

        private void recenterBtn_Click(object sender, RoutedEventArgs e)
        {
            Ninty?.Device?.RecenterMotionPlus();
            RefreshLive();
        }

        #endregion
    }

    public interface IDeviceControl
    {
        event Action OnDisconnect;
        event Action<DevicePrefs> OnPrefsChange;
        int ShiftIndex { get; }
        ShiftState CurrentShiftState { get; }
        bool Connected { get; }
        void ChangeState(ShiftState newState);
        bool Connect();
        void Disconnect();
        void AddRumble(bool state);
    }
}
