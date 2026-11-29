using System;
using System.Collections;
using System.Collections.Generic;

namespace NintrollerLib
{
    /// <summary>
    /// Wiimote with Motion Plus activated and a Nunchuk plugged into its pass-through port.
    /// Motion Plus and Nunchuk data alternate in the same 6-byte extension block roughly
    /// every 3ms; byte5 bit1 says which kind the current report is (1 = Motion Plus,
    /// 0 = Nunchuk), per community Wiimote protocol notes (wiibrew.org). Each Update() call
    /// only refreshes whichever half changed and holds the other at its last known value.
    ///
    /// Only the Nunchuk joystick and C/Z buttons are decoded from the pass-through frames -
    /// this fork's target use case (Nunchuk stick as the left stick, gyro as the right stick)
    /// doesn't need Nunchuk accelerometer/tilt data, and that data's bit-packing in
    /// pass-through mode (9-bit values spread across two bytes) is the least-confidently
    /// sourced part of the spec, so it's left unparsed rather than shipped silently wrong.
    /// </summary>
    public struct WiimotePlusNunchuk : INintrollerState, IWiimoteExtension, IRecenterable, IGyroSensitivity
    {
        public Wiimote wiimote { get; set; }
        public Gyroscope gyroscope;
        public Joystick joystick;
        public bool C, Z;

        public WiimotePlusNunchuk(Wiimote wm)
        {
            this = new WiimotePlusNunchuk();
            wiimote = wm;
        }

        public WiimotePlusNunchuk(byte[] rawData)
        {
            wiimote = new Wiimote(rawData);
            gyroscope = new Gyroscope();
            joystick = new Joystick();
            C = Z = false;
            Update(rawData);
        }

        public void Update(byte[] data)
        {
            int offset = Utils.GetExtensionOffset((InputReport)data[0]);

            if (offset > 0)
            {
                bool isMotionPlusFrame = (data[offset + 5] & 0x02) != 0;

                if (isMotionPlusFrame)
                {
                    gyroscope.Parse(data, offset);
                }
                else
                {
                    // Nunchuk pass-through frame: stick is full-resolution, buttons are
                    // relocated into the low bits of byte5 (active-low, like a normal Nunchuk).
                    joystick.rawX = data[offset];
                    joystick.rawY = data[offset + 1];
                    C = (data[offset + 5] & 0x08) == 0;
                    Z = (data[offset + 5] & 0x04) == 0;
                    joystick.Normalize();
                }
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

                case INPUT_NAMES.NUNCHUK.C: return C ? 1 : 0;
                case INPUT_NAMES.NUNCHUK.Z: return Z ? 1 : 0;
                case INPUT_NAMES.NUNCHUK.JOY_X: return joystick.X;
                case INPUT_NAMES.NUNCHUK.JOY_Y: return joystick.Y;
                case INPUT_NAMES.NUNCHUK.UP: return joystick.Y > 0 ? joystick.Y : 0;
                case INPUT_NAMES.NUNCHUK.DOWN: return joystick.Y > 0 ? 0 : -joystick.Y;
                case INPUT_NAMES.NUNCHUK.LEFT: return joystick.X > 0 ? 0 : -joystick.X;
                case INPUT_NAMES.NUNCHUK.RIGHT: return joystick.X > 0 ? joystick.X : 0;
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

        /// <summary>Re-zeroes the gyro so the current orientation reads as "at rest".</summary>
        public void Recenter()
        {
            gyroscope.Recenter();
        }

        public void SetCalibration(Calibrations.CalibrationPreset preset)
        {
            wiimote.SetCalibration(preset);

            switch (preset)
            {
                case Calibrations.CalibrationPreset.Default:
                    SetCalibration(Calibrations.Defaults.NunchukDefault);
                    break;

                case Calibrations.CalibrationPreset.Modest:
                    SetCalibration(Calibrations.Moderate.NunchukModest);
                    break;

                case Calibrations.CalibrationPreset.Extra:
                    SetCalibration(Calibrations.Extras.NunchukExtra);
                    break;

                case Calibrations.CalibrationPreset.Minimum:
                    SetCalibration(Calibrations.Minimum.NunchukMinimal);
                    break;

                case Calibrations.CalibrationPreset.None:
                    SetCalibration(Calibrations.None.NunchukRaw);
                    break;
            }
        }

        public void SetCalibration(INintrollerState from)
        {
            if (from.CalibrationEmpty)
            {
                return;
            }

            if (from.GetType() == typeof(WiimotePlusNunchuk))
            {
                joystick.Calibrate(((WiimotePlusNunchuk)from).joystick);
                wiimote.SetCalibration(((WiimotePlusNunchuk)from).wiimote);
            }
            else if (from.GetType() == typeof(Nunchuk))
            {
                joystick.Calibrate(((Nunchuk)from).joystick);
                wiimote.SetCalibration(((Nunchuk)from).wiimote);
            }
            else if (from.GetType() == typeof(Wiimote))
            {
                wiimote.SetCalibration(from);
            }
        }

        public void SetCalibration(string calibrationString)
        {
            string[] components = calibrationString.Split(new char[] { ':' });

            foreach (string component in components)
            {
                if (component.StartsWith("joy"))
                {
                    string[] joyConfig = component.Split(new char[] { '|' });

                    for (int j = 1; j < joyConfig.Length; j++)
                    {
                        int value;
                        if (int.TryParse(joyConfig[j], out value))
                        {
                            switch (j)
                            {
                                case 1: joystick.centerX = value; break;
                                case 2: joystick.minX = value; break;
                                case 3: joystick.maxX = value; break;
                                case 4: joystick.deadX = value; break;
                                case 5: joystick.centerY = value; break;
                                case 6: joystick.minY = value; break;
                                case 7: joystick.maxY = value; break;
                                case 8: joystick.deadY = value; break;
                                default: break;
                            }
                        }
                    }
                }
            }
        }

        public string GetCalibrationString()
        {
            return string.Format("-mpn:joy|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}",
                joystick.centerX, joystick.minX, joystick.maxX, joystick.deadX,
                joystick.centerY, joystick.minY, joystick.maxY, joystick.deadY);
        }

        public bool CalibrationEmpty
        {
            get { return joystick.maxX == 0 && joystick.maxY == 0; }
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

            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.C, C ? 1.0f : 0.0f);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.Z, Z ? 1.0f : 0.0f);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.JOY_X, joystick.X);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.JOY_Y, joystick.Y);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.UP, joystick.Y > 0 ? joystick.Y : 0);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.DOWN, joystick.Y > 0 ? 0 : -joystick.Y);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.LEFT, joystick.X > 0 ? 0 : -joystick.X);
            yield return new KeyValuePair<string, float>(INPUT_NAMES.NUNCHUK.RIGHT, joystick.X > 0 ? joystick.X : 0);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
