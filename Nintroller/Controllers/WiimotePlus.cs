using System;
using System.Collections;
using System.Collections.Generic;

namespace NintrollerLib
{
    /// <summary>
    /// Wiimote with Motion Plus activated, nothing plugged into its pass-through port.
    /// </summary>
    public struct WiimotePlus : INintrollerState, IWiimoteExtension, IRecenterable, IGyroSensitivity
    {
        public Wiimote wiimote { get; set; }
        public Gyroscope gyroscope;

        public WiimotePlus(byte[] rawData)
        {
            wiimote = new Wiimote(rawData);
            gyroscope = new Gyroscope();
            Update(rawData);
        }

        public void Update(byte[] data)
        {
            int offset = Utils.GetExtensionOffset((InputReport)data[0]);

            if (offset > 0)
            {
                gyroscope.Parse(data, offset);
            }

            wiimote = new Wiimote(data, wiimote);
        }

        public float GetValue(string input)
        {
            switch (input)
            {
                case INPUT_NAMES.MOTION_PLUS.GYROUP: return gyroscope.NormalizedPitch > 0 ? gyroscope.NormalizedPitch : 0;
                case INPUT_NAMES.MOTION_PLUS.GYRODOWN: return gyroscope.NormalizedPitch < 0 ? -gyroscope.NormalizedPitch : 0;
                case INPUT_NAMES.MOTION_PLUS.GYROLEFT: return gyroscope.NormalizedYaw < 0 ? -gyroscope.NormalizedYaw : 0;
                case INPUT_NAMES.MOTION_PLUS.GYRORIGHT: return gyroscope.NormalizedYaw > 0 ? gyroscope.NormalizedYaw : 0;
                case INPUT_NAMES.MOTION_PLUS.GYROFORWARD: return gyroscope.NormalizedRoll > 0 ? gyroscope.NormalizedRoll : 0;
                case INPUT_NAMES.MOTION_PLUS.GYROBACKWARD: return gyroscope.NormalizedRoll < 0 ? -gyroscope.NormalizedRoll : 0;
            }

            return wiimote.GetValue(input);
        }

        public double GyroMaxDegreesPerSecond
        {
            get { return gyroscope.maxDegreesPerSecond; }
            set { gyroscope.maxDegreesPerSecond = value; }
        }

        public double GyroDeadzone { get { return gyroscope.deadzone; } set { gyroscope.deadzone = value; } }
        public bool GyroInvertYaw { get { return gyroscope.invertYaw; } set { gyroscope.invertYaw = value; } }
        public bool GyroInvertPitch { get { return gyroscope.invertPitch; } set { gyroscope.invertPitch = value; } }
        public bool IsGyroCalibrated { get { return gyroscope.IsCalibrated; } }
        public bool IsGyroWaitingForStillness { get { return gyroscope.IsWaitingForStillness; } }
        public bool? GyroPassthroughConnected { get { return gyroscope.PassthroughConnected; } }

        /// <summary>Re-zeroes the gyro so the current orientation reads as "at rest".</summary>
        public void Recenter()
        {
            gyroscope.Recenter();
        }

        // TODO: Calibration - Motion Plus sensitivity/scale calibration
        public void SetCalibration(Calibrations.CalibrationPreset preset)
        {
            wiimote.SetCalibration(preset);
        }

        public void SetCalibration(INintrollerState from)
        {
            if (from.CalibrationEmpty)
            {
                return;
            }

            if (from.GetType() == typeof(WiimotePlus))
            {
                wiimote.SetCalibration(((WiimotePlus)from).wiimote);
            }
            else if (from.GetType() == typeof(Wiimote))
            {
                wiimote.SetCalibration(from);
            }
        }

        public void SetCalibration(string calibrationString)
        {
        }

        public string GetCalibrationString()
        {
            return "";
        }

        public bool CalibrationEmpty
        {
            get { return wiimote.CalibrationEmpty; }
        }

        public IEnumerator<KeyValuePair<string, float>> GetEnumerator()
        {
            foreach (var input in wiimote)
            {
                yield return input;
            }

            yield return new KeyValuePair<string, float>(INPUT_NAMES.MOTION_PLUS.GYROUP, gyroscope.NormalizedPitch > 0 ? gyroscope.NormalizedPitch : 0);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.MOTION_PLUS.GYRODOWN, gyroscope.NormalizedPitch < 0 ? -gyroscope.NormalizedPitch : 0);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.MOTION_PLUS.GYROLEFT, gyroscope.NormalizedYaw < 0 ? -gyroscope.NormalizedYaw : 0);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.MOTION_PLUS.GYRORIGHT, gyroscope.NormalizedYaw > 0 ? gyroscope.NormalizedYaw : 0);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.MOTION_PLUS.GYROFORWARD, gyroscope.NormalizedRoll > 0 ? gyroscope.NormalizedRoll : 0);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.MOTION_PLUS.GYROBACKWARD, gyroscope.NormalizedRoll < 0 ? -gyroscope.NormalizedRoll : 0);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
