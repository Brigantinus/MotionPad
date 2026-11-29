using Shared;
using System.Windows;

namespace MotionPad.Views
{
    /// <summary>Choose which virtual Xbox controllers' rumble a controller follows.</summary>
    public partial class RumblePage : InlinePage
    {
        public bool[] Result { get; protected set; }

        public RumblePage()
        {
            InitializeComponent();
            Result = new bool[4];
        }

        public RumblePage(bool[] subscriptions) : this()
        {
            if (subscriptions.Length >= 4)
            {
                xDeviceA.IsChecked = subscriptions[0];
                xDeviceB.IsChecked = subscriptions[1];
                xDeviceC.IsChecked = subscriptions[2];
                xDeviceD.IsChecked = subscriptions[3];
                Result = (bool[])subscriptions.Clone();
            }
        }

        private void acceptBtn_Click(object sender, RoutedEventArgs e)
        {
            Result[0] = xDeviceA.IsChecked ?? false;
            Result[1] = xDeviceB.IsChecked ?? false;
            Result[2] = xDeviceC.IsChecked ?? false;
            Result[3] = xDeviceD.IsChecked ?? false;
            Close();
        }

        private void cancelBtn_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(this);
        }
    }
}
