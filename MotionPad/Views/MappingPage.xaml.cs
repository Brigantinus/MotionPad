using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NintrollerLib;

namespace MotionPad.Views
{
    /// <summary>
    /// Mapping page: readable input -> output list with live indicators, profile actions,
    /// gyro tuning, and the classic picture editor under "Advanced".
    /// </summary>
    public partial class MappingPage : UserControl
    {
        public Func<IEnumerable<DeviceStatus>> Devices;

        private static string T(string key) => Shared.Globalization.Translate(key);

        /// <summary>The controller being edited, or null.</summary>
        public DeviceStatus Current { get; private set; }

        /// <summary>The control whose live picture should update (only while this page is shown).</summary>
        public UserControl CurrentControl => IsVisible && Current != null && Current.Connected ? Current.Control : null;

        private class Row
        {
            public string Key;
            public bool Analog;
            public Ellipse Dot;
            public TextBlock Output;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly DispatcherTimer _liveTimer;
        private readonly DispatcherTimer _saveTimer;
        private bool _binding;
        private Brush _onBrush, _offBrush;

        public MappingPage()
        {
            InitializeComponent();

            _liveTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
            _liveTimer.Tick += (s, e) => UpdateLive();

            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _saveTimer.Tick += (s, e) =>
            {
                _saveTimer.Stop();
                var prefs = CurrentPrefs;
                if (prefs != null) AppPrefs.Instance.SaveDevicePrefs(prefs);
            };

            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                {
                    RefreshDevices();
                    _liveTimer.Start();
                }
                else
                {
                    _liveTimer.Stop();
                }
            };
        }

        private DevicePrefs CurrentPrefs => Current == null ? null : AppPrefs.Instance.GetDevicePreferences(Current.Info.DevicePath ?? Current.Info.DeviceID);

        /// <summary>Selects a controller to edit (e.g. from a card's "Edit mapping").</summary>
        public void Show(DeviceStatus device)
        {
            Current = device;
            RefreshDevices();
        }

        /// <summary>Re-reads the list of connected controllers and re-binds the editor.</summary>
        public void RefreshDevices()
        {
            var connected = (Devices?.Invoke() ?? Enumerable.Empty<DeviceStatus>()).Where(d => d.Connected).ToList();

            if (Current == null || !connected.Contains(Current))
            {
                Current = connected.FirstOrDefault();
            }

            _binding = true;
            deviceSelector.Items.Clear();
            foreach (var device in connected)
            {
                var item = new ComboBoxItem { Content = device.DisplayName, Tag = device };
                deviceSelector.Items.Add(item);
                if (device == Current) deviceSelector.SelectedItem = item;
            }
            deviceSelector.Visibility = connected.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            _binding = false;

            Bind();
        }

        private void Bind()
        {
            _binding = true;
            try
            {
                _onBrush = (Brush)FindResource("AccentFillColorDefaultBrush");
                _offBrush = Brushes.Transparent;

                bool hasDevice = Current != null;
                emptyState.Visibility = hasDevice ? Visibility.Collapsed : Visibility.Visible;
                editor.Visibility = hasDevice ? Visibility.Visible : Visibility.Collapsed;
                if (!hasDevice)
                {
                    breadcrumb.Text = "";
                    classicHost.Content = null;
                    return;
                }

                // Move the classic editor here (a control can only have one parent).
                if (!ReferenceEquals(classicHost.Content, Current.Control))
                {
                    if (Current.Control.Parent is ContentControl oldHost) oldHost.Content = null;
                    if (Current.Control.Parent is Panel oldPanel) oldPanel.Children.Remove(Current.Control);
                    classicHost.Content = Current.Control;
                }

                foreach (var device in Devices?.Invoke() ?? Enumerable.Empty<DeviceStatus>())
                {
                    if (device.Ninty != null)
                    {
                        device.Ninty.OnMappingChanged -= Ninty_OnMappingChanged;
                    }
                }
                if (Current.Ninty != null)
                {
                    Current.Ninty.OnMappingChanged += Ninty_OnMappingChanged;
                }

                BuildRows();
                RefreshTexts();

                // Gyro panel
                var nintroller = Current.Ninty?.Device;
                bool hasGyro = nintroller != null && nintroller.HasGyro;
                gyroPanel.Visibility = hasGyro ? Visibility.Visible : Visibility.Collapsed;
                var prefs = CurrentPrefs;
                if (hasGyro && prefs != null)
                {
                    sensitivity.Value = prefs.gyroMaxDegreesPerSecond;
                    deadzone.Value = Math.Round(prefs.gyroDeadzone * 100);
                    invertYaw.IsChecked = prefs.gyroInvertYaw;
                    invertPitch.IsChecked = prefs.gyroInvertPitch;
                    homeRecenters.IsChecked = prefs.homeRecentersGyro;
                    UpdateGyroTexts();
                }
            }
            finally
            {
                _binding = false;
            }
        }

        private void Ninty_OnMappingChanged()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                BuildRows();
                RefreshTexts();
            }));
        }

        private void BuildRows()
        {
            rows.Children.Clear();
            _rows.Clear();

            var type = Current?.Ninty?.CurrentType ?? ControllerType.Unknown;
            bool wiiRemote = Current?.Ninty != null && type != ControllerType.ProController && type != ControllerType.Unknown;
            bool nunchuk = type == ControllerType.Nunchuk || type == ControllerType.NunchukB || type == ControllerType.MotionPlusNunchuk;
            bool gyro = type == ControllerType.MotionPlus || type == ControllerType.MotionPlusNunchuk;

            var inputs = new List<(string group, string name, string key, bool analog)>();
            if (wiiRemote)
            {
                inputs.Add(("Wiimote", "A", INPUT_NAMES.WIIMOTE.A, false));
                inputs.Add(("Wiimote", T("Mapping_In_B"), INPUT_NAMES.WIIMOTE.B, false));
                inputs.Add(("Wiimote", "1", INPUT_NAMES.WIIMOTE.ONE, false));
                inputs.Add(("Wiimote", "2", INPUT_NAMES.WIIMOTE.TWO, false));
                inputs.Add(("Wiimote", T("Mapping_In_Minus"), INPUT_NAMES.WIIMOTE.MINUS, false));
                inputs.Add(("Wiimote", T("Mapping_In_Plus"), INPUT_NAMES.WIIMOTE.PLUS, false));
                inputs.Add(("Wiimote", "Home", INPUT_NAMES.WIIMOTE.HOME, false));
                inputs.Add(("Wiimote", T("Mapping_In_DUp"), INPUT_NAMES.WIIMOTE.UP, false));
                inputs.Add(("Wiimote", T("Mapping_In_DDown"), INPUT_NAMES.WIIMOTE.DOWN, false));
                inputs.Add(("Wiimote", T("Mapping_In_DLeft"), INPUT_NAMES.WIIMOTE.LEFT, false));
                inputs.Add(("Wiimote", T("Mapping_In_DRight"), INPUT_NAMES.WIIMOTE.RIGHT, false));
            }
            if (nunchuk)
            {
                inputs.Add(("Nunchuk", "C", INPUT_NAMES.NUNCHUK.C, false));
                inputs.Add(("Nunchuk", "Z", INPUT_NAMES.NUNCHUK.Z, false));
                inputs.Add(("Nunchuk", T("Mapping_In_StickUp"), INPUT_NAMES.NUNCHUK.UP, true));
                inputs.Add(("Nunchuk", T("Mapping_In_StickDown"), INPUT_NAMES.NUNCHUK.DOWN, true));
                inputs.Add(("Nunchuk", T("Mapping_In_StickLeft"), INPUT_NAMES.NUNCHUK.LEFT, true));
                inputs.Add(("Nunchuk", T("Mapping_In_StickRight"), INPUT_NAMES.NUNCHUK.RIGHT, true));
            }
            if (gyro)
            {
                inputs.Add((T("Mapping_Group_Gyro"), T("Mapping_In_TiltUp"), INPUT_NAMES.MOTION_PLUS.GYROUP, true));
                inputs.Add((T("Mapping_Group_Gyro"), T("Mapping_In_TiltDown"), INPUT_NAMES.MOTION_PLUS.GYRODOWN, true));
                inputs.Add((T("Mapping_Group_Gyro"), T("Mapping_In_TurnLeft"), INPUT_NAMES.MOTION_PLUS.GYROLEFT, true));
                inputs.Add((T("Mapping_Group_Gyro"), T("Mapping_In_TurnRight"), INPUT_NAMES.MOTION_PLUS.GYRORIGHT, true));
            }

            noListText.Visibility = inputs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (inputs.Count == 0 && !advanced.IsExpanded)
            {
                advanced.IsExpanded = true;
            }

            var primary = (Brush)FindResource("TextFillColorPrimaryBrush");
            var divider = (Brush)FindResource("DividerStrokeColorDefaultBrush");
            var stroke = (Brush)FindResource("ControlStrongStrokeColorDefaultBrush");

            foreach (var input in inputs)
            {
                var grid = new Grid { Margin = new Thickness(16, 0, 12, 0), MinHeight = 36 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });

                var group = new TextBlock { Text = input.group, Style = (Style)FindResource("Caption"), VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBlock { Text = input.name, Foreground = primary, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(name, 1);
                var dot = new Ellipse { Width = 10, Height = 10, Stroke = stroke, StrokeThickness = 1, Fill = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left };
                Grid.SetColumn(dot, 2);

                var output = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                var buttonContent = new DockPanel();
                var chevron = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 10, Text = "", Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(chevron, Dock.Right);
                buttonContent.Children.Add(chevron);
                buttonContent.Children.Add(output);
                var button = new Button
                {
                    Content = buttonContent,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(10, 3, 10, 4),
                    Margin = new Thickness(0, 3, 0, 3),
                    ToolTip = Shared.Globalization.TranslateFormat("Mapping_Row_Tip", $"{input.group} {input.name}")
                };
                string key = input.key;
                button.Click += (s, e) => Current?.Ninty?.EditInput(key, RefreshTexts);
                System.Windows.Automation.AutomationProperties.SetName(button, $"{input.group} {input.name} output");
                Grid.SetColumn(button, 3);

                grid.Children.Add(group);
                grid.Children.Add(name);
                grid.Children.Add(dot);
                grid.Children.Add(button);

                rows.Children.Add(new Border { BorderBrush = divider, BorderThickness = new Thickness(0, 1, 0, 0), Child = grid });
                _rows.Add(new Row { Key = input.key, Analog = input.analog, Dot = dot, Output = output });
            }
        }

        private void RefreshTexts()
        {
            if (Current == null) return;
            var ninty = Current.Ninty;

            foreach (var row in _rows)
            {
                string text = ninty?.DescribeInput(row.Key) ?? "";
                if (row.Key == INPUT_NAMES.WIIMOTE.HOME && ninty != null && ninty.HomeRecentersGyro && ninty.Device != null && ninty.Device.HasGyro)
                {
                    text = Shared.Globalization.TranslateFormat("Mapping_Recenter_Suffix", text);
                }
                row.Output.Text = text;
                if (row.Output.Parent is FrameworkElement panel && panel.Parent is Button button)
                {
                    button.ToolTip = Shared.Globalization.TranslateFormat("Mapping_Output_Tip", text);
                }
                row.Output.Foreground = (Brush)FindResource(text == T("Mapping_Not_Mapped") ? "TextFillColorTertiaryBrush" : "TextFillColorPrimaryBrush");
            }

            if (ninty != null)
            {
                string path = ninty.CurrentProfilePath;
                bool hasDefault = ninty.CurrentType == ControllerType.MotionPlus || ninty.CurrentType == ControllerType.MotionPlusNunchuk;
                profileName.Text = !string.IsNullOrEmpty(path) ? System.IO.Path.GetFileNameWithoutExtension(path) : hasDefault ? T("Mapping_Profile_Default") : T("Mapping_Profile_Unsaved");
                profileName.ToolTip = path;

                var targets = ninty.XboxTargets();
                breadcrumb.Text = targets.Count > 0
                    ? Current.DisplayName + " → " + string.Join(", ", targets.OrderBy(t => t).Select(t => Shared.Globalization.TranslateFormat("Virtual_Name", (int)t)))
                    : Current.DisplayName;
            }
            else
            {
                profileName.Text = T("Mapping_Profile_Editor");
                breadcrumb.Text = Current.DisplayName;
            }
        }

        private void UpdateLive()
        {
            if (Current == null || !Current.Connected)
            {
                if (Current != null) RefreshDevices();
                return;
            }

            var state = Current.Ninty?.LastState;
            if (state == null) return;

            foreach (var row in _rows)
            {
                float value;
                try { value = state.GetValue(row.Key); } catch { value = 0; }
                bool active = row.Analog ? value > 0.15f : value > 0.5f;
                row.Dot.Fill = active ? _onBrush : _offBrush;
            }

            var nintroller = Current.Ninty.Device;
            if (gyroPanel.Visibility == Visibility.Visible && nintroller != null)
            {
                float x, y;
                try
                {
                    x = state.GetValue(INPUT_NAMES.MOTION_PLUS.GYRORIGHT) - state.GetValue(INPUT_NAMES.MOTION_PLUS.GYROLEFT);
                    y = state.GetValue(INPUT_NAMES.MOTION_PLUS.GYROUP) - state.GetValue(INPUT_NAMES.MOTION_PLUS.GYRODOWN);
                }
                catch { x = y = 0; }

                Canvas.SetLeft(stickDot, 49 + x * 49);
                Canvas.SetTop(stickDot, 49 - y * 49);
                stickXText.Text = $"X  {x * 100:+0;-0;0}%";
                stickYText.Text = $"Y  {y * 100:+0;-0;0}%";

                bool calibrated = nintroller.GyroCalibrated;
                calibrationText.Text = T(calibrated ? "Gyro_Calibrated" : nintroller.GyroWaitingForStillness ? "Gyro_Waiting_Still" : "Gyro_Calibrating");
                calibrationText.Foreground = (Brush)FindResource(calibrated ? "SystemFillColorSuccessBrush" : "SystemFillColorCautionBrush");
            }
        }

        private void UpdateGyroTexts()
        {
            sensitivityText.Text = Shared.Globalization.TranslateFormat("Gyro_Full_Stick", sensitivity.Value.ToString("0"));
            deadzoneText.Text = $"{deadzone.Value:0} %";
            double d = deadzone.Value / 100.0 * 112;
            deadzoneRing.Width = deadzoneRing.Height = d;
        }

        private void SaveGyroSettings()
        {
            UpdateGyroTexts();
            if (_binding) return;

            var prefs = CurrentPrefs;
            if (prefs == null) return;
            prefs.gyroMaxDegreesPerSecond = sensitivity.Value;
            prefs.gyroDeadzone = deadzone.Value / 100.0;
            prefs.gyroInvertYaw = invertYaw.IsChecked == true;
            prefs.gyroInvertPitch = invertPitch.IsChecked == true;
            prefs.homeRecentersGyro = homeRecenters.IsChecked == true;
            Current?.Ninty?.ApplyGyroPrefs(prefs);
            RefreshTexts();

            _saveTimer.Stop();
            _saveTimer.Start();
        }

        #region UI events

        private void gyroSetting_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (sensitivityText == null || deadzoneText == null) return; // during InitializeComponent
            SaveGyroSettings();
        }

        private void gyroSetting_Click(object sender, RoutedEventArgs e) => SaveGyroSettings();

        private void sensitivity_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            sensitivity.Value = Gyroscope.DefaultMaxDegreesPerSecond;
        }

        private void recenterBtn_Click(object sender, RoutedEventArgs e)
        {
            Current?.Ninty?.Device?.RecenterMotionPlus();
        }

        private void deviceSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_binding) return;
            if (deviceSelector.SelectedItem is ComboBoxItem item && item.Tag is DeviceStatus device)
            {
                Current = device;
                Bind();
            }
        }

        private void loadBtn_Click(object sender, RoutedEventArgs e) => Current?.Ninty?.LoadProfileDialog();

        private void saveBtn_Click(object sender, RoutedEventArgs e) => Current?.Ninty?.SaveProfileDialog();

        private void resetBtn_Click(object sender, RoutedEventArgs e)
        {
            if (Current?.Ninty == null) return;
            var ninty = Current.Ninty;
            MainWindow.Instance.Ask(T("Mapping_Reset_Msg"), T("Mapping_Reset"), T("Button_Cancel"), yes =>
            {
                if (yes)
                {
                    ninty.ResetToDefaultMapping();
                    RefreshTexts();
                }
            });
        }

        private void rumbleBtn_Click(object sender, RoutedEventArgs e) => Current?.Ninty?.OpenRumbleSettings();

        private void propertiesBtn_Click(object sender, RoutedEventArgs e) => Current?.Ninty?.OpenPreferences();

        private void advanced_Expanded(object sender, RoutedEventArgs e) { }

        #endregion
    }
}
