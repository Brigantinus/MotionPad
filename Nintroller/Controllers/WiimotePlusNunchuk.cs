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
    /// Nunchuk pass-through frames pack the data differently from a plain Nunchuk (wiibrew):
    /// byte0/1 stick, byte2 accelerometer X bits 9-2, byte3 Y bits 9-2, byte4 bits 7-1 Z bits
    /// 9-3 (bit0 = extension connected), byte5 bit7 Z bit 2, bits 6-4 lower bits of Z, Y and X,
    /// bit3 C and bit2 Z (both active-low). The accelerometer is read with 8 bits per axis, the
    /// same scale as a plain Nunchuk, so its calibration applies.
    /// </summary>
    public struct WiimotePlusNunchuk : INintrollerState, IWiimoteExtension, IRecenterable, IGyroSensitivity
    {
        public Wiimote wiimote { get; set; }
        public Gyroscope gyroscope;
        public Accelerometer accelerometer;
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
            accelerometer = new Accelerometer();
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
                    accelerometer.rawX = data[offset + 2];
                    accelerometer.rawY = data[offset + 3];
                    accelerometer.rawZ = (data[offset + 4] & 0xFE) | (data[offset + 5] >> 7);
                    joystick.Normalize();
                    accelerometer.Normalize();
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

                case INPUT_NAMES.NUNCHUK.ACC_X: return accelerometer.X;
                case INPUT_NAMES.NUNCHUK.ACC_Y: return accelerometer.Y;
                case INPUT_NAMES.NUNCHUK.ACC_Z: return accelerometer.Z;
                case INPUT_NAMES.NUNCHUK.TILT_LEFT: return accelerometer.X > 0 ? 0 : -accelerometer.X;
                case INPUT_NAMES.NUNCHUK.TILT_RIGHT: return accelerometer.X > 0 ? accelerometer.X : 0;
                case INPUT_NAMES.NUNCHUK.TILT_UP: return accelerometer.Y > 0 ? accelerometer.Y : 0;
                case INPUT_NAMES.NUNCHUK.TILT_DOWN: return accelerometer.Y > 0 ? 0 : -accelerometer.Y;
                case INPUT_NAMES.NUNCHUK.FACE_UP: return accelerometer.Z > 0 ? accelerometer.Z : 0;
                case INPUT_NAMES.NUNCHUK.FACE_DOWN: return accelerometer.Z > 0 ? 0 : -accelerometer.Z;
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
                accelerometer.Calibrate(((WiimotePlusNunchuk)from).accelerometer);
                joystick.Calibrate(((WiimotePlusNunchuk)from).joystick);
                wiimote.SetCalibration(((WiimotePlusNunchuk)from).wiimote);
            }
            else if (from.GetType() == typeof(Nunchuk))
            {
                accelerometer.Calibrate(((Nunchuk)from).accelerometer);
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

            foreach (var name in new[] { INPUT_NAMES.NUNCHUK.ACC_X, INPUT_NAMES.NUNCHUK.ACC_Y, INPUT_NAMES.NUNCHUK.ACC_Z,
                INPUT_NAMES.NUNCHUK.TILT_LEFT, INPUT_NAMES.NUNCHUK.TILT_RIGHT, INPUT_NAMES.NUNCHUK.TILT_UP,
                INPUT_NAMES.NUNCHUK.TILT_DOWN, INPUT_NAMES.NUNCHUK.FACE_UP, INPUT_NAMES.NUNCHUK.FACE_DOWN })
            {
                yield return new KeyValuePair<string, float>(name, GetValue(name));
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
