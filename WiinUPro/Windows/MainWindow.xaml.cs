using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Shared.Windows;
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

            CancelSubPages();
            UpdatePageVisibility();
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

            // Wii Remotes and Wii U Pro Controllers paired over Bluetooth
            var devices = WinBtStream.GetPaths();

            // Test devices (simulated input, see DummyWindow); Debug builds or "--dummy-devices"
#if !DEBUG
            if (App.UseDummyDevices)
#endif
            {
            devices.Add(new Shared.DeviceInfo() { DevicePath = "Dummy", Type = NintrollerLib.ControllerType.ProController });
            devices.Add(new Shared.DeviceInfo() { DevicePath = "Dummy Wiimote", Type = NintrollerLib.ControllerType.Wiimote });
            }

            foreach (var info in devices)
            {
                // Check if we are already showing this one
                DeviceStatus existing = _availableDevices.Find((d) => d.Info.SameDevice(info.DeviceID));

                // If not add it
                if (existing == null)
                {
                    var status = new DeviceStatus(info);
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

        private void DoConnect(DeviceStatus status, bool result)
        {
            if (result && status.Control != null)
            {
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
            new Views.SyncPage().Open(() =>
            {
                _lastRefreshTime = DateTime.MinValue;
                Refresh();
            });
        }

        #region Sub pages (in-window replacement for pop-up dialogs)

        /// <summary>Shows the page selected in the navigation rail, unless a sub page is open on top of it.</summary>
        private void UpdatePageVisibility()
        {
            bool none = _subPages.Count == 0;
            controllersPage.Visibility = none && navControllers.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            mappingPage.Visibility = none && navMapping.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            settingsPage.Visibility = none && navSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            subPageHost.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        }

        private readonly Stack<InlinePage> _subPages = new Stack<InlinePage>();

        public void ShowSubPage(InlinePage page)
        {
            _subPages.Push(page);
            ShowTopSubPage();
        }

        public void CloseSubPage(InlinePage page)
        {
            if (_subPages.Count > 0 && _subPages.Peek() == page) _subPages.Pop();
            ShowTopSubPage();
        }

        private void ShowTopSubPage()
        {
            if (_subPages.Count == 0)
            {
                subPageContent.Content = null;
                UpdatePageVisibility();
                return;
            }

            var top = _subPages.Peek();
            subPageTitle.Text = Globalization.Translate(top.TitleKey);
            subPageContent.Content = top;
            UpdatePageVisibility();
        }

        /// <summary>Cancels every open sub page (used when the user navigates elsewhere).</summary>
        private void CancelSubPages()
        {
            while (_subPages.Count > 0)
            {
                int before = _subPages.Count;
                _subPages.Peek().OnCancelRequested();
                if (_subPages.Count >= before) _subPages.Pop(); // page did not close itself
            }
            ShowTopSubPage();
        }

        private void SubPageBack_Click(object sender, RoutedEventArgs e)
        {
            if (_subPages.Count > 0) _subPages.Peek().OnCancelRequested();
        }

        protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape && _subPages.Count > 0 && !_subPages.Peek().CapturesEscape)
            {
                _subPages.Peek().OnCancelRequested();
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        #endregion

        #region Notices (in-window replacement for message boxes)

        private Action<bool> _noticeAnswer;
        private System.Windows.Threading.DispatcherTimer _noticeTimer;

        /// <summary>Shows a message at the bottom of the window that goes away by itself.</summary>
        public void ShowNotice(string text, bool isError = false)
        {
            ShowNoticeBar(text, isError, null, null, null);
            _noticeTimer?.Stop();
            _noticeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(isError ? 12 : 6) };
            _noticeTimer.Tick += (s, e) => HideNotice();
            _noticeTimer.Start();
        }

        /// <summary>Asks a yes/no question inline; <paramref name="answer"/> gets true for yes (false for no or dismissed).</summary>
        public void Ask(string text, string yesText, string noText, Action<bool> answer)
        {
            _noticeTimer?.Stop();
            ShowNoticeBar(text, false, yesText, noText, answer);
        }

        private void ShowNoticeBar(string text, bool isError, string yes, string no, Action<bool> answer)
        {
            // A question that was never answered counts as "no".
            var pending = _noticeAnswer;
            _noticeAnswer = null;
            pending?.Invoke(false);

            noticeText.Text = text;
            noticeIcon.Text = isError ? "\uE783" : (answer != null ? "\uE897" : "\uE946");
            noticeIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, isError ? "SystemFillColorCriticalBrush" : "AccentTextFillColorPrimaryBrush");
            noticeActions.Visibility = answer != null ? Visibility.Visible : Visibility.Collapsed;
            noticeYes.Content = yes;
            noticeNo.Content = no;
            _noticeAnswer = answer;
            noticeBar.Visibility = Visibility.Visible;
        }

        private void HideNotice()
        {
            _noticeTimer?.Stop();
            noticeBar.Visibility = Visibility.Collapsed;
            var pending = _noticeAnswer;
            _noticeAnswer = null;
            pending?.Invoke(false);
        }

        private void AnswerNotice(bool result)
        {
            var answer = _noticeAnswer;
            _noticeAnswer = null;
            noticeBar.Visibility = Visibility.Collapsed;
            answer?.Invoke(result);
        }

        private void NoticeClose_Click(object sender, RoutedEventArgs e) => HideNotice();
        private void NoticeYes_Click(object sender, RoutedEventArgs e) => AnswerNotice(true);
        private void NoticeNo_Click(object sender, RoutedEventArgs e) => AnswerNotice(false);

        #endregion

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

        /// <summary>Shows a Windows notification (balloon) from the tray icon. Only while the window is hidden to the tray;
        /// otherwise the controller cards already show the state.</summary>
        public void ShowTrayNotification(string title, string text)
        {
            if (trayIcon.Visibility == Visibility.Visible)
            {
                trayIcon.ShowBalloonTip(title, text, Hardcodet.Wpf.TaskbarNotification.BalloonIcon.Warning);
            }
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
