using NintrollerLib;
using Shared;
using System;
using System.Linq;
using System.Windows;

namespace MotionPad.Views
{
    /// <summary>Raw report viewer for a connected controller, shown inside the main window.</summary>
    public partial class DebugDevicePage : InlinePage
    {
        private const int SIZE = 10;
        private readonly byte[][] _buffer = new byte[SIZE][];
        private readonly Nintroller _nintroller;
        private int _latest;
        private int _current;

        public DebugDevicePage(Nintroller nintroller)
        {
            InitializeComponent();
            _nintroller = nintroller;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(this);

            _nintroller.RawUpdate -= Nintroller_RawUpdate;
            _nintroller.RawUpdate += Nintroller_RawUpdate;
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            _nintroller.RawUpdate -= Nintroller_RawUpdate;
        }

        public void Capture()
        {
            var latest = _buffer[_latest];
            if (latest == null) return;

            display.Text += BitConverter.ToString(latest.ToArray()) + "\n";
            display.ScrollToEnd();
        }

        private void Nintroller_RawUpdate(byte[] obj)
        {
            _current += 1;

            if (_current >= SIZE)
                _current = 0;

            _buffer[_current] = obj;
            _latest = _current;
            _current += 1;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                live.Text = BitConverter.ToString(obj);
            }));
        }

        private void captureBtn_Click(object sender, RoutedEventArgs e)
        {
            Capture();
        }

        private void copyBtn_Click(object sender, RoutedEventArgs e)
        {
            if (display.Text.Length > 0)
                Clipboard.SetText(display.Text);
        }
    }
}
