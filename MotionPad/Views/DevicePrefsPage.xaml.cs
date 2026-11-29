using NintrollerLib;
using Shared;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MotionPad.Views
{
    /// <summary>
    /// Per-device settings, shown inside the main window
    /// </summary>
    public partial class DevicePrefsPage : InlinePage
    {
        public bool DoSave { get; protected set; }
        public DevicePrefs Preferences { get; protected set; }
        
        private DevicePrefs _modifiedPrefs;

        private int lastIndex;
        private bool extFunc = false;

        protected DevicePrefsPage()
        {
            InitializeComponent();
        }

        public DevicePrefsPage(DevicePrefs devicePrefs, ControllerType type = ControllerType.Unknown) : this()
        {
            Preferences = devicePrefs;
            deviceID.Text = devicePrefs.deviceId;
            nickname.Text = devicePrefs.nickname;
            defaultProfile.Text = devicePrefs.defaultProfile;
            autoConnect.IsChecked = devicePrefs.autoConnect;
            
            _modifiedPrefs = new DevicePrefs()
            {
                deviceId = devicePrefs.deviceId
            };
            devicePrefs.extensionProfiles.CopyTo(_modifiedPrefs.extensionProfiles, 0);

            foreach (var calibrationPath in devicePrefs.calibrationFiles)
            {
                _modifiedPrefs.calibrationFiles.Add(calibrationPath.Key, calibrationPath.Value);

                var row = new DockPanel() { Margin = new Thickness(0, 4, 0, 4) };
                var removeBtn = new Button
                {
                    Content = "",
                    FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
                    FontSize = 12,
                    Style = (Style)Application.Current.Resources["SubtleButton"],
                    Tag = calibrationPath.Key,
                    ToolTip = Globalization.Translate("Button_Remove")
                };
                removeBtn.Click += RemoveBtn_Click;
                DockPanel.SetDock(removeBtn, Dock.Right);
                row.Children.Add(removeBtn);
                row.Children.Add(new TextBlock()
                {
                    Text = calibrationPath.Value,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = (Brush)Application.Current.FindResource("TextFillColorPrimaryBrush")
                });
                row.Tag = calibrationPath.Key;
                calibrationWrap.Children.Add(row);
            }
            calibrationCard.Visibility = labelDefaultCalibrations.Visibility = calibrationWrap.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (type == ControllerType.NunchukB) type = ControllerType.Nunchuk;
            ControllerType[] extTypes = new ControllerType[] { ControllerType.Wiimote, ControllerType.Nunchuk, ControllerType.ClassicController, ControllerType.ClassicControllerPro, ControllerType.Guitar, ControllerType.TaikoDrum };
            for(int i = 0; i < comboExtProfile.Items.Count; i++)
            {
                if (extTypes[i] == type)
                {
                    comboExtProfile.SelectedIndex = i;
                    lastIndex = i;
                    extProfile.Text = _modifiedPrefs.extensionProfiles[lastIndex];
                    extFunc = true;
                    break;
                }
            }
            if (!extFunc)
            {
                extensionSection.Visibility = Visibility.Collapsed;
            }

            // Gyro settings are edited on the controller card / Mapping page, not here, but
            // Accept copies _modifiedPrefs over the real prefs - so carry them through unchanged.
            _modifiedPrefs.gyroMaxDegreesPerSecond = devicePrefs.gyroMaxDegreesPerSecond;
            _modifiedPrefs.gyroDeadzone = devicePrefs.gyroDeadzone;
            _modifiedPrefs.gyroInvertYaw = devicePrefs.gyroInvertYaw;
            _modifiedPrefs.gyroInvertPitch = devicePrefs.gyroInvertPitch;
            _modifiedPrefs.homeRecentersGyro = devicePrefs.homeRecentersGyro;
            _modifiedPrefs.icon = devicePrefs.icon;
        }

        /// <summary>Kept for the (now hidden) gyro slider; gyro settings live on the Mapping page.</summary>
        private void ShowGyroSensitivity(double maxDegreesPerSecond)
        {
            gyroSensitivity.Value = maxDegreesPerSecond > 0 ? maxDegreesPerSecond : Gyroscope.DefaultMaxDegreesPerSecond;
            UpdateGyroSensitivityLabel();
        }

        private void UpdateGyroSensitivityLabel()
        {
            gyroSensitivityValue.Text = string.Format("{0:0}°/s = full stick", gyroSensitivity.Value);
        }

        private void gyroSensitivity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (gyroSensitivityValue == null) return; // fires during InitializeComponent
            UpdateGyroSensitivityLabel();
        }

        private void gyroSensitivity_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            gyroSensitivity.Value = Gyroscope.DefaultMaxDegreesPerSecond;
        }

        private void FindProfile(TextBox textBox)
        {
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.DefaultExt = ".wup";
            dialog.Filter = App.PROFILE_FILTER;

            bool? didFind = dialog.ShowDialog();

            if (didFind == true && dialog.CheckFileExists)
            {
                textBox.Text = dialog.FileName;
            }
        }

        private void RemoveBtn_Click(object sender, RoutedEventArgs e)
        {
            FrameworkElement elm = sender as FrameworkElement;
            if (_modifiedPrefs.calibrationFiles.ContainsKey(elm.Tag.ToString()))
            {
                _modifiedPrefs.calibrationFiles.Remove(elm.Tag.ToString());
            }

            calibrationWrap.Children.Remove(elm.Parent as UIElement);
            calibrationCard.Visibility = labelDefaultCalibrations.Visibility = calibrationWrap.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void acceptBtn_Click(object sender, RoutedEventArgs e)
        {
            _modifiedPrefs.autoConnect = autoConnect.IsChecked ?? false;
            _modifiedPrefs.nickname = nickname.Text;
            _modifiedPrefs.defaultProfile = defaultProfile.Text;
            _modifiedPrefs.extensionProfiles[comboExtProfile.SelectedIndex] = extProfile.Text;
            if (gyroSensitivity.Visibility == Visibility.Visible)
            {
                _modifiedPrefs.gyroMaxDegreesPerSecond = gyroSensitivity.Value;
            }

            Preferences.Copy(_modifiedPrefs);

            DoSave = true;
            Close();
        }

        private void cancelBtn_Click(object sender, RoutedEventArgs e)
        {
            DoSave = false;
            Close();
        }

        private void btnDefaultProfile_Click(object sender, RoutedEventArgs e)
        {
            FindProfile(defaultProfile);
        }

        private void btnExtProfile_Click(object sender, RoutedEventArgs e)
        {
            FindProfile(extProfile);
            _modifiedPrefs.extensionProfiles[comboExtProfile.SelectedIndex] = extProfile.Text;
        }

        private void comboExtProfSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (extFunc)
            {
                _modifiedPrefs.extensionProfiles[lastIndex] = extProfile.Text;
                lastIndex = comboExtProfile.SelectedIndex;
                extProfile.Text = _modifiedPrefs.extensionProfiles[lastIndex];
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(this);
        }
    }
}
