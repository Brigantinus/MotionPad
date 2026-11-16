using System;
using System.IO;
using System.Windows;
using Newtonsoft.Json;
using System.Xml.Serialization;

namespace WiinUPro
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public static bool IsDesignMode
        {
            get
            {
#if DEBUG
                return System.ComponentModel.DesignerProperties.GetIsInDesignMode(new DependencyObject());
#else
                return false;
#endif
            }
        }
        // Resolved against the exe's folder, not the working directory - shortcuts, autostart
        // and the installer's "launch" checkbox don't guarantee the working directory is {app}.
        static readonly string GLOBALIZATION_DATA_PATH = Path.Combine(AppContext.BaseDirectory, "lang.json");

        internal const string PROFILE_FILTER = "WiinUPro Profile|*.wup";
        internal const string JOY_CAL_FILTER = "Joystick Calibration|*.joy";
        internal const string TRIG_CAL_FILTER = "Trigger Calibration|*.trg";
        internal const string AXIS_CAL_FILTER = "Axis Calibration|*.axs";
        internal const string IR_CAL_FILTER = "IR Calibration|*.irc";

        internal const string CAL_NUN_JOYSTICK = "nJoy";
        internal const string CAL_CC_LJOYSTICK = "ccJoyL";
        internal const string CAL_CC_RJOYSTICK = "ccJoyR";
        internal const string CAL_CCP_LJOYSTICK = "ccpJoyL";
        internal const string CAL_CCP_RJOYSTICK = "ccpJoyR";
        internal const string CAL_PRO_LJOYSTICK = "proJoyL";
        internal const string CAL_PRO_RJOYSTICK = "proJoyR";
        internal const string CAL_SWP_LJOYSTICK = "swpJoyL";
        internal const string CAL_SWP_RJOYSTICK = "swpJoyR";
        internal const string CAL_GUT_JOYSTICK = "gutJoy";
        internal const string CAL_GUT_WHAMMY = "gutWT";
        internal const string CAL_CC_LTRIGGER = "ccLT";
        internal const string CAL_CC_RTRIGGER = "ccRT";
        internal const string CAL_WII_IR = "wIR";

        public static bool SaveToFile<T>(string file, T data)
        {
            try
            {
                File.WriteAllText(file, JsonConvert.SerializeObject(data, Formatting.Indented));
            }
            catch
            {
                return false;
            }

            return true;
        }

        public static bool LoadFromFile<T>(string file, out T output)
        {
            try
            {
                using (StreamReader stream = File.OpenText(file))
                {
                    JsonSerializer jsonSerializer = new JsonSerializer();
                    output = (T)jsonSerializer.Deserialize(stream, typeof(T));
                    stream.Close();
                }
            }
            catch (JsonReaderException)
            {
                try
                {
                    // Might be the old XML format
                    XmlSerializer serializer = new XmlSerializer(typeof(AssignmentProfile));

                    using (FileStream stream = File.OpenRead(file))
                    using (StreamReader reader = new StreamReader(stream))
                    {
                        output = (T)serializer.Deserialize(reader);
                        reader.Close();
                        stream.Close();
                    }
                }
                catch
                {
                    output = default(T);
                    return false;
                }
            }
            catch (Exception)
            {
                output = default(T);
                return false;
            }

            return true;
        }

        /// <summary>Set by "--dummy-devices": lists simulated controllers (see DummyWindow) for testing without hardware.</summary>
        public static bool UseDummyDevices { get; private set; }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            // The Fluent theme follows the Windows light/dark setting. "--theme=light|dark"
            // forces one (handy for testing); anything else keeps following Windows.
            foreach (var arg in e.Args)
            {
                if (arg.Equals("--dummy-devices", StringComparison.OrdinalIgnoreCase))
                {
                    UseDummyDevices = true;
                }

                if (arg.StartsWith("--theme=", StringComparison.OrdinalIgnoreCase))
                {
                    switch (arg.Substring("--theme=".Length).ToLowerInvariant())
                    {
                        case "dark": ThemeMode = ThemeMode.Dark; break;
                        case "light": ThemeMode = ThemeMode.Light; break;
                        default: ThemeMode = ThemeMode.System; break;
                    }
                }
            }

            if (LoadFromFile(GLOBALIZATION_DATA_PATH, out Shared.Globalization.Data data))
            {
                data.hasData = data.translations != null;
                Shared.Globalization.SetText(data);
            }

            Shared.Globalization.SetSelectedLanguage(AppPrefs.Instance.language);

            // Attempt to cleanup any lingering virtual devices if there's a crash.
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                XInputDirector.Access.DisconnectAll();
            };
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            XInputDirector.Access.DisconnectAll();
        }
    }
}
