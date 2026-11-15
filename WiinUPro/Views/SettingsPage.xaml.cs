using System;
using System.Windows;
using System.Windows.Controls;
using Shared;
using Shared.Windows;

namespace WiinUPro.Views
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
                    version = $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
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
            MessageBox.Show(Window.GetWindow(this),
                Globalization.Translate("Restart_Msg"),
                Globalization.Translate("Restart"),
                MessageBoxButton.OK);
        }
    }
}
