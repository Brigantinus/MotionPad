using System;
using System.Windows;
using System.Windows.Controls;
using Shared;
using Shared.Windows;

namespace MotionPad.Views
{
    /// <summary>App-wide settings, stored in AppPrefs.</summary>
    public partial class SettingsPage : UserControl
    {
        private bool _loading;

        public SettingsPage()
        {
            InitializeComponent();
        }

        /// <summary>Loads values from AppPrefs and applies the ones that affect connections.</summary>
        public void Load()
        {
            _loading = true;
            try
            {
                var prefs = AppPrefs.Instance;
                autoStart.IsChecked = prefs.GetAutoStartSet();
                startMinimized.IsChecked = prefs.startMinimized;
                minimizeToTray.IsChecked = prefs.minimizeToTray;
                autoCreateXbox.IsChecked = prefs.autoCreateXboxController;
                suppressLost.IsChecked = prefs.suppressConnectionLost;
                idleDisconnect.Items.Clear();
                foreach (int minutes in IdleChoices)
                {
                    idleDisconnect.Items.Add(new ComboBoxItem
                    {
                        Content = minutes == 0 ? Globalization.Translate("Settings_Idle_Off") : Globalization.TranslateFormat("Settings_Idle_Minutes", minutes),
                        Tag = minutes
                    });
                }
                int idleIndex = Array.IndexOf(IdleChoices, prefs.idleDisconnectMinutes);
                idleDisconnect.SelectedIndex = idleIndex >= 0 ? idleIndex : 0;

                exclusiveMode.IsChecked = prefs.useExclusiveMode;
                toshibaMode.IsChecked = prefs.useToshibaMode;

                ApplyExclusiveMode();
                WinBtStream.ForceToshibaMode = prefs.useToshibaMode;

                language.Items.Clear();
                foreach (string name in Globalization.GetAvailableLanguages() ?? new string[0])
                {
                    language.Items.Add(new ComboBoxItem { Content = name });
                }
                if (prefs.language >= 0 && prefs.language < language.Items.Count)
                {
                    language.SelectedIndex = prefs.language;
                }

                string version = "";
                try
                {
                    var v = System.Reflection.Assembly.GetEntryAssembly().GetName().Version;
                    version = $"{v.Major}.{v.Minor}.{v.Build}";
                }
                catch { }
                aboutText.Text = Globalization.TranslateFormat("Settings_About_Text", version,
                    Globalization.Translate(XInputDirector.Access.Available ? "Settings_Driver_Ready" : "Settings_Driver_Missing"));
            }
            finally
            {
                _loading = false;
            }
        }

        private void ApplyExclusiveMode()
        {
            WinBtStream.OverrideSharingMode = true;
            WinBtStream.OverridenFileShare = AppPrefs.Instance.useExclusiveMode ? System.IO.FileShare.None : System.IO.FileShare.ReadWrite;
        }

        private void autoStart_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Instance.SetAutoStart(autoStart.IsChecked == true);
        }

        private void startMinimized_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Instance.startMinimized = startMinimized.IsChecked == true;
        }

        private void minimizeToTray_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Instance.minimizeToTray = minimizeToTray.IsChecked == true;
        }

        private void autoCreateXbox_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Instance.autoCreateXboxController = autoCreateXbox.IsChecked == true;
            MainWindow.Instance?.SyncXboxControllers();
        }

        private static readonly int[] IdleChoices = { 0, 5, 10, 15, 30, 60 };

        private void idleDisconnect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || idleDisconnect.SelectedIndex < 0) return;
            AppPrefs.Instance.idleDisconnectMinutes = IdleChoices[idleDisconnect.SelectedIndex];
        }

        private void suppressLost_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Instance.suppressConnectionLost = suppressLost.IsChecked == true;
        }

        private void exclusiveMode_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Instance.useExclusiveMode = exclusiveMode.IsChecked == true;
            ApplyExclusiveMode();
        }

        private void toshibaMode_Click(object sender, RoutedEventArgs e)
        {
            WinBtStream.ForceToshibaMode = toshibaMode.IsChecked == true;
            AppPrefs.Instance.useToshibaMode = WinBtStream.ForceToshibaMode;
        }

        private void language_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || language.SelectedIndex < 0) return;
            if (AppPrefs.Instance.language == language.SelectedIndex) return;

            AppPrefs.Instance.language = language.SelectedIndex;
            Globalization.SetSelectedLanguage(language.SelectedIndex);
            MainWindow.Instance.ShowNotice(Globalization.Translate("Restart_Msg"));
        }
    }
}
