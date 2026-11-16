using NintrollerLib;
using Shared;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WiinUPro.Windows
{
    /// <summary>
    /// Interaction logic for DevicePrefsWindow.xaml
    /// </summary>
    public partial class DevicePrefsWindow : Window
    {
        public bool DoSave { get; protected set; }
        public DevicePrefs Preferences { get; protected set; }
        
        private DevicePrefs _modifiedPrefs;

        private int lastIndex;
        private bool extFunc = false;

        protected DevicePrefsWindow()
        {
            InitializeComponent();
        }

        public DevicePrefsWindow(DevicePrefs devicePrefs, ControllerType type = ControllerType.Unknown) : this()
        {
            Preferences = devicePrefs;
            deviceID.Content = devicePrefs.deviceId;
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

                StackPanel stack = new StackPanel()
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Top,
                };

                Button removeBtn = new Button
                {
                    Content = " X ",
                    Height = 14,
                    Width = 14,
                    FontSize = 8,
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Style = (Style)Application.Current.Resources["WarningButton"],
                    Tag = calibrationPath.Key
                };

                removeBtn.Click += RemoveBtn_Click;

                stack.Children.Add(removeBtn);
                stack.Children.Add(new Rectangle()
                {
                    Width = 4
                });
                stack.Children.Add(new Label()
                {
                    Content = calibrationPath.Value,
                    FontSize = 10,
                    Height = 15,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Padding = new Thickness(0),
                    Foreground = (Brush)Application.Current.FindResource("TextFillColorPrimaryBrush")
                });

                calibrationWrap.Children.Add(stack);
            }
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
            gyroSensitivityValue.Content = string.Format("{0:0}°/s = full stick", gyroSensitivity.Value);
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

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(this);
        }
    }
}
