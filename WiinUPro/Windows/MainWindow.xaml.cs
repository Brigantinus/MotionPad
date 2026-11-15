using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Shared.Windows;
using LibUsbDotNet.Main;
using Shared;

namespace WiinUPro
{
    /// <summary>
    /// Main window: a navigation rail with three pages (Controllers, Mapping, Settings).
    /// Owns device discovery and the controller cards, and keeps the virtual Xbox
    /// controllers in step with what the connected controllers' mappings use.
    /// </summary>
    public partial class MainWindow : Window
    {
        public static SharpDX.DirectInput.DirectInput DInput;

        /// <summary>
        /// The device control whose live picture should be drawn (the one shown on the Mapping
        /// page), or null. Controls skip visual updates when they aren't this.
        /// </summary>
        public static object CurrentTab
        {
            get
            {
                return _instance?.mappingPage?.CurrentControl;
            }
        }

        public static MainWindow Instance => _instance;

        private static MainWindow _instance;

        public bool WindowHidden { get; private set; } = false;

        List<DeviceStatus> _availableDevices;
        DateTime _lastRefreshTime;

        /// <summary>Virtual Xbox controllers this window plugged in automatically (and may unplug).</summary>
        private readonly HashSet<XInputDirector.XInput_Device> _autoCreated = new HashSet<XInputDirector.XInput_Device>();

        public MainWindow()
        {
            _instance = this;
            _availableDevices = new List<DeviceStatus>();
            InitializeComponent();

            WinBtStream.OverrideSharingMode = true;
            WinBtStream.OverridenFileShare = System.IO.FileShare.ReadWrite;

            controllersPage.Devices = () => _availableDevices;
            controllersPage.RefreshRequested = Refresh;
            controllersPage.PairRequested = OpenSyncWindow;
            controllersPage.VirtualControllersChanged = () =>
            {
                // A user-removed controller shouldn't be re-created behind their back.
                _autoCreated.RemoveWhere(d => !XInputDirector.Access.IsConnected(d));
            };
            mappingPage.Devices = () => _availableDevices;
        }

        #region Navigation

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (controllersPage == null || mappingPage == null || settingsPage == null) return; // during InitializeComponent

            controllersPage.Visibility = navControllers.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            mappingPage.Visibility = navMapping.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            settingsPage.Visibility = navSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ShowMapping(DeviceStatus device)
        {
            mappingPage.Show(device);
            navMapping.IsChecked = true;
        }

        #endregion

        public void Refresh()
        {
            // Prevent this method from being spammed
            if (DateTime.Now.Subtract(_lastRefreshTime).TotalSeconds < 1) return;
            _lastRefreshTime = DateTime.Now;

            // Bluetooth Devices
            var devices = WinBtStream.GetPaths();

            // Direct input Devices
            DInput = new SharpDX.DirectInput.DirectInput();
            var joys = DInput.GetDevices(SharpDX.DirectInput.DeviceClass.GameControl, SharpDX.DirectInput.DeviceEnumerationFlags.AllDevices);

            foreach (var j in joys)
            {
                string pid = j.ProductGuid.ToString().Substring(0, 4);
                string vid = j.ProductGuid.ToString().Substring(4, 4);

                // devices to ignore
                if (vid == "057e" && (pid == "0330" || pid == "0306" || pid == "0337"))
                {
                    continue;
                }
                else if (vid == "1234" && pid == "bead")
                {
                    continue;
                }
                // Our own virtual Xbox controllers (ViGEm) show up as Xbox 360 pads (045e:028e).
                else if (vid == "045e" && pid == "028e")
                {
                    continue;
                }

                devices.Add(new Shared.DeviceInfo()
                {
                    InstanceGUID = j.InstanceGuid,
                    PID = pid,
                    VID = vid
                });
            }

            // GCN Adapter
            WinUsbStream gcnStream = new WinUsbStream(new UsbDeviceFinder(0x057E, 0x0337));
            Shared.DeviceInfo gcnDevice = null;
            if (gcnStream.DeviceFound())
            {
                gcnDevice = new Shared.DeviceInfo()
                {
                    VID = "057E",
                    PID = "0337",
                    Type = NintrollerLib.ControllerType.Other
                };

                devices.Add(gcnDevice);
            }
#if DEBUG
            // Test GCN Device
            else
            {
                devices.Add(new Shared.DeviceInfo() { DevicePath = "Dummy GCN", VID = "057E", PID = "0337", Type = NintrollerLib.ControllerType.Other });
            }

            // Test Device
            devices.Add(new Shared.DeviceInfo() { DevicePath = "Dummy", Type = NintrollerLib.ControllerType.ProController });
            devices.Add(new Shared.DeviceInfo() { DevicePath = "Dummy Wiimote", Type = NintrollerLib.ControllerType.Wiimote });
#endif

            foreach (var info in devices)
            {
                // Check if we are already showing this one
                DeviceStatus existing = _availableDevices.Find((d) => d.Info.SameDevice(info.DeviceID));

                // If not add it
                if (existing == null)
                {
                    var status = new DeviceStatus(info, info == gcnDevice ? gcnStream : null);
                    status.ConnectClick = DoConnect;
                    status.TypeUpdated = (s, t) => mappingPage.RefreshDevices();
                    status.CloseTab = (s) => mappingPage.RefreshDevices();
                    status.OnPrefsChange = (s, p) => mappingPage.RefreshDevices();
                    status.OnRumbleSubscriptionChange = RumbleSettingsChanged;
                    status.EditMappingRequested = ShowMapping;
                    status.XboxTargetsChanged = (s) => SyncXboxControllers();
                    _availableDevices.Add(status);
                    controllersPage.AddDevice(status);

                    DevicePrefs devicePrefs = AppPrefs.Instance.GetDevicePreferences(info.DeviceID);
                    if (devicePrefs.autoConnect)
                    {
                        status.AutoConnect();
                    }
                }
                else if (!existing.Connected)
                {
                    DevicePrefs existingPrefs = AppPrefs.Instance.GetDevicePreferences(info.DeviceID);
                    if (existingPrefs.autoConnect)
                    {
                        existing.AutoConnect();
                    }
                }
            }

            controllersPage.RefreshAll();
        }

        private void Device_RawInput(object sender, SharpDX.RawInput.RawInputEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine(e is SharpDX.RawInput.HidInputEventArgs);
        }

        private void DoConnect(DeviceStatus status, bool result)
        {
            if (result && status.Control != null)
            {
                // Associate L & R Joy-Cons
                if (status.Joy != null)
                {
                    if (status.Joy.Type == JoyControl.JoystickType.LeftJoyCon || status.Joy.Type == JoyControl.JoystickType.RightJoyCon)
                    {
                        foreach (var other in _availableDevices)
                        {
                            var jc = other.Joy;
                            if (jc == null || jc == status.Joy || !jc.Connected || jc.associatedJoyCon != null) continue;

                            if ((jc.Type == JoyControl.JoystickType.LeftJoyCon || jc.Type == JoyControl.JoystickType.RightJoyCon)
                                && jc.Type != status.Joy.Type)
                            {
                                jc.AssociateJoyCon(status.Joy);
                                return;
                            }
                        }
                    }
                }

                mappingPage.RefreshDevices();
                SyncXboxControllers();
            }
            else if (!result && !AppPrefs.Instance.suppressConnectionLost)
            {
                MessageBox.Show(this,
                    Globalization.Translate("Error_Connection"),
                    Globalization.Translate("Error_Failed"),
                    MessageBoxButton.OK, MessageBoxImage.Exclamation);
            }
        }

        /// <summary>
        /// Plugs in every virtual Xbox controller a connected controller's mapping uses, and
        /// unplugs the ones this window plugged in that nothing uses any more.
        /// </summary>
        public void SyncXboxControllers()
        {
            if (AppPrefs.Instance.autoCreateXboxController && XInputDirector.Access.Available)
            {
                var wanted = new HashSet<XInputDirector.XInput_Device>();
                foreach (var device in _availableDevices)
                {
                    if (device.Connected && device.Ninty != null)
                    {
                        wanted.UnionWith(device.Ninty.XboxTargets());
                    }
                }

                foreach (var target in wanted)
                {
                    if (!XInputDirector.Access.IsConnected(target) && XInputDirector.Access.ConnectDevice(target))
                    {
                        _autoCreated.Add(target);
                    }
                }

                foreach (var target in _autoCreated.ToList())
                {
                    if (!wanted.Contains(target))
                    {
                        XInputDirector.Access.DisconnectDevice(target);
                        _autoCreated.Remove(target);
                    }
                }
            }

            controllersPage.RefreshAll();
        }

        /// <summary>Legacy "auto add XInput devices": follow the rumble subscriptions of a profile.</summary>
        public void RumbleSettingsChanged(DeviceStatus s, bool[] rumbleSubscriptions)
        {
            if (AppPrefs.Instance.autoAddXInputDevices)
            {
                int highest = -1;
                for (int n = 3; n > -1; n--)
                {
                    if (rumbleSubscriptions[n])
                    {
                        highest = n;
                        break;
                    }
                }

                for (int n = 0; n <= highest; n++)
                {
                    var device = (XInputDirector.XInput_Device)(n + 1);
                    if (!XInputDirector.Access.IsConnected(device))
                    {
                        XInputDirector.Access.ConnectDevice(device);
                    }
                }
            }

            controllersPage.RefreshAll();
        }

        private void OpenSyncWindow()
        {
            var sync = new Windows.SyncWindow { Owner = this };
            sync.ShowDialog();
            _lastRefreshTime = DateTime.MinValue;
            Refresh();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(this);

            try
            {
                Version version = System.Reflection.Assembly.GetEntryAssembly().GetName().Version;
                versionLabel.Text = Globalization.TranslateFormat("Main_Version", $"{version.Major}.{version.Minor}.{version.Build}");
            }
            catch { }

            settingsPage.Load();

            if (AppPrefs.Instance.startMinimized)
            {
                WindowState = WindowState.Minimized;
                HideWindow();
            }

            Refresh();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Stop listening for devices
            DeviceListener.Instance.UnregisterDeviceNotification();
            DeviceListener.Instance.OnDevicesUpdated -= WindowsDevicesChanged;

            // Disconnect all XInput devices
            XInputDirector.Access.DisconnectAll();

            // Save preferences
            AppPrefs.Save();
        }

        private void TrayExit_Clicked(object sender, EventArgs e)
        {
            trayIcon.Visibility = Visibility.Hidden;
            this.Close();
        }

        private void TrayShow_Clicked(object sender, EventArgs e)
        {
            ShowWindow();
        }

        public void HideWindow()
        {
            // Only hide to the tray if that option is on; otherwise a normal minimize.
            if (AppPrefs.Instance.minimizeToTray)
            {
                trayIcon.Visibility = Visibility.Visible;
                Hide();
            }
        }

        public void ShowWindow()
        {
            trayIcon.Visibility = Visibility.Hidden;
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            // Listen for devices coming and going
            DeviceListener.Instance.OnDevicesUpdated += WindowsDevicesChanged;
            DeviceListener.Instance.RegisterDeviceNotification(this, DeviceListener.GuidInterfaceHID, true);
        }

        private void WindowsDevicesChanged()
        {
            Refresh();
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            WindowHidden = WindowState == WindowState.Minimized;

            if (WindowHidden)
            {
                HideWindow();
            }
        }
    }

    /// Used to invoke the double click action fo the tray icon
    class ShowWindowCommand : ICommand
    {
        public void Execute(object parameter)
        {
            MainWindow.Instance?.ShowWindow();
        }

        public bool CanExecute(object parameter)
        {
            return true;
        }

        public event EventHandler CanExecuteChanged { add { } remove { } }
    }
}
