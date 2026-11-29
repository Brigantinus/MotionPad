using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shared;

namespace MotionPad.Views
{
    /// <summary>
    /// Home page: one card per controller plus the list of virtual Xbox controllers games see.
    /// </summary>
    public partial class ControllersPage : UserControl
    {
        /// <summary>Supplies the current controller cards (owned by the main window).</summary>
        public Func<IEnumerable<DeviceStatus>> Devices;
        public Action RefreshRequested;
        public Action PairRequested;
        /// <summary>A virtual Xbox controller was added or removed by the user.</summary>
        public Action VirtualControllersChanged;

        private readonly DispatcherTimer _timer;
        private string _lastVirtualSignature;

        public ControllersPage()
        {
            InitializeComponent();

            refreshBtn.ToolTip = Globalization.Translate("Controllers_Refresh_Tip");
            pairBtn.ToolTip = Globalization.Translate("Controllers_Pair_Tip");

            // Battery, calibration and "visible to games" change on their own; poll gently.
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _timer.Tick += (s, e) => RefreshAll();
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible) { RefreshAll(); _timer.Start(); }
                else _timer.Stop();
            };
        }

        public void AddDevice(DeviceStatus status)
        {
            deviceStack.Children.Add(status);
            RefreshAll();
        }

        public void RefreshAll()
        {
            var devices = Devices?.Invoke()?.ToList() ?? new List<DeviceStatus>();
            emptyState.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            vigemWarning.Visibility = XInputDirector.Access.Available ? Visibility.Collapsed : Visibility.Visible;

            foreach (var device in devices)
            {
                device.RefreshLive();
            }

            RefreshVirtualList(devices);
        }

        private void RefreshVirtualList(List<DeviceStatus> devices)
        {
            var rows = new List<(int slot, string users)>();
            for (int slot = 1; slot <= 4; slot++)
            {
                var device = (XInputDirector.XInput_Device)slot;
                if (!XInputDirector.Access.IsConnected(device)) continue;

                var users = devices
                    .Where(d => d.Connected && d.Ninty != null && d.Ninty.XboxTargets().Contains(device))
                    .Select(d => d.DisplayName)
                    .ToList();
                rows.Add((slot, users.Count == 0
                    ? Globalization.Translate("Virtual_Unused")
                    : Globalization.TranslateFormat("Virtual_Driven_By", string.Join(", ", users))));
            }

            // Rebuild only when something changed, so buttons don't flicker under the mouse.
            string signature = string.Join("|", rows.Select(r => r.slot + r.users));
            if (signature == _lastVirtualSignature) return;
            _lastVirtualSignature = signature;

            virtualList.Children.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                virtualList.Children.Add(BuildVirtualRow(rows[i].slot, rows[i].users, i > 0));
            }

            bool full = rows.Count >= 4;
            addXboxBtn.IsEnabled = !full && XInputDirector.Access.Available;
            addHint.Text = Globalization.Translate(rows.Count == 0 ? "Virtual_Hint_None" : full ? "Virtual_Hint_Full" : "Virtual_Hint_More");
            addRow.BorderThickness = new Thickness(0, rows.Count > 0 ? 1 : 0, 0, 0);
        }

        private UIElement BuildVirtualRow(int slot, string users, bool divider)
        {
            var row = new Border { Style = (Style)FindResource("CardRow") };
            if (!divider) row.BorderThickness = new Thickness(0);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badge = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 14, 0),
                Background = (System.Windows.Media.Brush)FindResource("AccentFillColorDefaultBrush"),
                Child = new TextBlock
                {
                    Text = slot.ToString(), FontWeight = FontWeights.SemiBold, FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (System.Windows.Media.Brush)FindResource("TextOnAccentFillColorPrimaryBrush")
                }
            };
            grid.Children.Add(badge);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = Globalization.TranslateFormat("Virtual_Name", slot), FontWeight = FontWeights.SemiBold, Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorPrimaryBrush") });
            text.Children.Add(new TextBlock { Text = users, Style = (Style)FindResource("Secondary") });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var remove = new Button { Content = Globalization.Translate("Remove_Btn"), ToolTip = Globalization.TranslateFormat("Virtual_Remove_Tip", slot) };
            remove.Click += (s, e) =>
            {
                XInputDirector.Access.DisconnectDevice((XInputDirector.XInput_Device)slot);
                VirtualControllersChanged?.Invoke();
                _lastVirtualSignature = null;
                RefreshAll();
            };
            Grid.SetColumn(remove, 2);
            grid.Children.Add(remove);

            row.Child = grid;
            return row;
        }

        private void addXboxBtn_Click(object sender, RoutedEventArgs e)
        {
            for (int slot = 1; slot <= 4; slot++)
            {
                var device = (XInputDirector.XInput_Device)slot;
                if (!XInputDirector.Access.IsConnected(device))
                {
                    XInputDirector.Access.ConnectDevice(device);
                    break;
                }
            }

            VirtualControllersChanged?.Invoke();
            _lastVirtualSignature = null;
            RefreshAll();
        }

        private void refreshBtn_Click(object sender, RoutedEventArgs e)
        {
            RefreshRequested?.Invoke();
            RefreshAll();
        }

        private void pairBtn_Click(object sender, RoutedEventArgs e)
        {
            PairRequested?.Invoke();
        }
    }
}
