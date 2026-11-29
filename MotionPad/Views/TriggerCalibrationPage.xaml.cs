using System;
using Shared;
using NintrollerLib;
using System.Windows.Controls;

namespace MotionPad.Views
{
    /// <summary>
    /// Trigger calibration, shown inside the main window
    /// </summary>
    public partial class TriggerCalibrationPage : InlinePage
    {
        public bool Apply { get; protected set; }
        public Trigger Calibration { get { return _trigger; } }
        public string FileName { get; protected set; }

        private const double BarWidth = 320; // matches the bars in the XAML
        protected Trigger _trigger;
        protected Trigger _default;
        protected bool set;

        protected TriggerCalibrationPage()
        {
            InitializeComponent();
        }

        public TriggerCalibrationPage(Trigger nonCalibrated, Trigger prevCalibration, string filename = "") : this()
        {
            _default = nonCalibrated;
            FileName = filename;
            set = true;
            max.Max = nonCalibrated.max;
            max.Value = prevCalibration.max;
            min.Max = nonCalibrated.max;
            min.Value = prevCalibration.min;
            Set(prevCalibration);
        }

        private void Page_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            Globalization.ApplyTranslations(this);
        }

        public void Set(Trigger cal)
        {
            if (!set) return;

            _trigger = cal;

            double minPercent = (_default.max - _trigger.min) / (double)(_default.max - _default.min);
            Canvas.SetLeft(rawMin, Math.Max(0, Math.Min(BarWidth - 2, BarWidth * (1 - minPercent))));

            double maxPercent = (_trigger.max - _default.min) / (double)(_default.max - _default.min);
            Canvas.SetLeft(rawMax, Math.Max(0, Math.Min(BarWidth - 2, BarWidth * maxPercent)));
        }

        public void Update(Trigger value)
        {
            _default.rawValue = value.rawValue;
            _default.Normalize();
            raw.Width = Math.Max(Math.Min(BarWidth * _default.value, BarWidth), 0);

            _trigger.rawValue = value.rawValue;
            _trigger.Normalize();
            output.Width = Math.Max(Math.Min(BarWidth * _trigger.value, BarWidth), 0);
        }

        private void acceptBtn_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            Apply = true;
            Close();
        }

        private void cancelBtn_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            Close();
        }

        private void saveBtn_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog();
            dialog.FileName = string.IsNullOrEmpty(FileName) ? "trigger_Calibration" : FileName;
            dialog.DefaultExt = ".trg";
            dialog.Filter = App.TRIG_CAL_FILTER;

            bool? doSave = dialog.ShowDialog();

            if (doSave == true)
            {
                if (App.SaveToFile<Trigger>(dialog.FileName, _trigger))
                {
                    FileName = dialog.FileName;
                }
            }
        }

        private void loadBtn_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.FileName = string.IsNullOrEmpty(FileName) ? "trigger_Calibration" : FileName;
            dialog.DefaultExt = ".trg";
            dialog.Filter = App.TRIG_CAL_FILTER;

            bool? doLoad = dialog.ShowDialog();
            Trigger loadedConfig;

            if (doLoad == true && dialog.CheckFileExists)
            {
                if (App.LoadFromFile<Trigger>(dialog.FileName, out loadedConfig))
                {
                    FileName = dialog.FileName;
                    min.Value = loadedConfig.min;
                    max.Value = loadedConfig.max;
                }
                else
                {
                    MainWindow.Instance.ShowNotice(Globalization.TranslateFormat("Calibration_Load_Error_Msg", dialog.FileName), true);
                }
            }
        }

        private void MinUpdated(int value)
        {
            _trigger.min = value;
            Set(_trigger);
        }

        private void MaxUpdated(int value)
        {
            _trigger.max = value;
            Set(_trigger);
        }
    }
}
