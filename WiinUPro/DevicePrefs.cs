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
        /// <summary>Motion Plus gyro: fraction (0..0.4) of the stick range ignored around center.</summary>
        public double gyroDeadzone = 0;
        public bool gyroInvertYaw = false;
        public bool gyroInvertPitch = false;
        /// <summary>Pressing Home re-measures the gyro's at-rest baseline (in addition to its mapping).</summary>
        public bool homeRecentersGyro = true;

        public void Copy(DevicePrefs other)
        {
            if (deviceId != other.deviceId) return;

            defaultProfile = other.defaultProfile;
            nickname = other.nickname;
            icon = other.icon;
            autoConnect = other.autoConnect;
            gyroMaxDegreesPerSecond = other.gyroMaxDegreesPerSecond;
            gyroDeadzone = other.gyroDeadzone;
            gyroInvertYaw = other.gyroInvertYaw;
            gyroInvertPitch = other.gyroInvertPitch;
            homeRecentersGyro = other.homeRecentersGyro;
            calibrationFiles.Clear();
            foreach (var calibration in other.calibrationFiles)
            {
                calibrationFiles.Add(calibration.Key, calibration.Value);
            }
            other.extensionProfiles.CopyTo(extensionProfiles, 0);
        }
    }
}
