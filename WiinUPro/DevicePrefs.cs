using System.Collections.Generic;
using Newtonsoft.Json;

namespace WiinUPro
{
    [JsonObject]
    public class DevicePrefs
    {
        public string deviceId;
        public string defaultProfile;
        public string nickname;
        public string icon;
        public bool autoConnect;
        public Dictionary<string, string> calibrationFiles = new Dictionary<string, string>();
        public string[] extensionProfiles = new string[6];
        /// <summary>Motion Plus gyro: rotation speed (deg/s) that gives full stick deflection. Lower = more sensitive.</summary>
        public double gyroMaxDegreesPerSecond = NintrollerLib.Gyroscope.DefaultMaxDegreesPerSecond;

        public void Copy(DevicePrefs other)
        {
            if (deviceId != other.deviceId) return;

            defaultProfile = other.defaultProfile;
            nickname = other.nickname;
            icon = other.icon;
            autoConnect = other.autoConnect;
            gyroMaxDegreesPerSecond = other.gyroMaxDegreesPerSecond;
            calibrationFiles.Clear();
            foreach (var calibration in other.calibrationFiles)
            {
                calibrationFiles.Add(calibration.Key, calibration.Value);
            }
            other.extensionProfiles.CopyTo(extensionProfiles, 0);
        }
    }
}
