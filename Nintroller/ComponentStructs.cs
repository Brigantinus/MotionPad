using System;

namespace NintrollerLib
{
    /// <summary>
    /// Standard buttons included on a Wii Remote
    /// </summary>
    public struct CoreButtons : INintrollerParsable
    {
        /// <summary></summary>
        public bool A, B;
        /// <summary></summary>
        public bool One, Two;
        /// <summary></summary>
        public bool Up, Down, Left, Right;
        /// <summary></summary>
        public bool Plus, Minus, Home;

        /// <summary>
        /// Start is the same as Plus
        /// </summary>
        public bool Start
        {
            get { return Plus; }
            set { Plus = value; }
        }

        /// <summary>
        /// Select is the same as Minus
        /// </summary>
        public bool Select
        {
            get { return Minus; }
            set { Minus = value; }
        }

        /// <summary>
        /// Parses core buttons based on 2 bytes from the input data.
        /// </summary>
        /// <param name="input">Byte array of controller data.</param>
        /// <param name="offset">Starting index of Core Button bytes.</param>
        public void Parse(byte[] input, int offset = 0)
        {
            InputReport type = (InputReport)input[0];

            if (type != InputReport.ExtOnly)
            {
                A = (input[offset + 1] & 0x08) != 0;
                B = (input[offset + 1] & 0x04) != 0;
                One = (input[offset + 1] & 0x02) != 0;
                Two = (input[offset + 1] & 0x01) != 0;
                Home = (input[offset + 1] & 0x80) != 0;
                Minus = (input[offset + 1] & 0x10) != 0;
                Plus = (input[offset + 0] & 0x10) != 0;
                Up = (input[offset + 0] & 0x08) != 0;
                Down = (input[offset + 0] & 0x04) != 0;
                Right = (input[offset + 0] & 0x02) != 0;
                Left = (input[offset + 0] & 0x01) != 0;
            }
        }
    }

    /// <summary>
    /// Class to hold Accerlerometer data.
    /// </summary>
    public struct Accelerometer : INintrollerParsable, INintrollerNormalizable
    {
        /// <summary>
        /// Raw Value
        /// </summary>
        public int rawX, rawY, rawZ;
        /// <summary>
        /// Normalized Value
        /// </summary>
        public float X, Y, Z;

        // calibration values
        /// <summary>Middle / Neutral position.</summary>
        public int centerX, centerY, centerZ;
        /// <summary>Minimum position (registers as -1 when normalized)</summary>
        public int minX, minY, minZ;
        /// <summary>Maximum position (registers as +1 when normalized)</summary>
        public int maxX, maxY, maxZ;
        /// <summary>Magnitude where positions should be ignored when within.</summary>
        public int deadX, deadY, deadZ;

        /// <summary>
        /// Parses 3 byte accelerometer raw data.
        /// </summary>
        /// <param name="input"></param>
        /// <param name="offset"></param>
        public void Parse(byte[] input, int offset = 0)
        {
            rawX = input[offset + 0];
            rawY = input[offset + 1];
            rawZ = input[offset + 2];
        }

        /// <summary>
        /// Copy calibration members from provided Accelerometer structure.
        /// </summary>
        /// <param name="calibration"></param>
        public void Calibrate(Accelerometer calibration)
        {
            centerX = calibration.centerX;
            centerY = calibration.centerY;
            centerZ = calibration.centerZ;

            minX = calibration.minX;
            minY = calibration.minY;
            minZ = calibration.minZ;

            maxX = calibration.maxX;
            maxY = calibration.maxY;
            maxZ = calibration.maxZ;

            deadX = calibration.deadX;
            deadY = calibration.deadY;
            deadZ = calibration.deadZ;
        }

        /// <summary>
        /// Calculates the normalized values.
        /// </summary>
        public void Normalize()
        {
            // Cubic deadzone
            if (Math.Abs(rawX) < deadX && Math.Abs(rawY) < deadY && Math.Abs(rawZ) < deadZ)
            {
                X = 0;
                Y = 0;
                Z = 0;
                return;
            }

            X = Nintroller.Normalize(rawX, minX, centerX, maxX, deadX);
            Y = Nintroller.Normalize(rawY, minY, centerY, maxY, deadY);
            Z = Nintroller.Normalize(rawZ, minZ, centerZ, maxZ, deadZ);
        }

        /// <summary>
        /// Converts normalized values to displayable string.
        /// </summary>
        /// <returns>String values of X, Y, Z</returns>
        public override string ToString()
        {
            return string.Format("X:{0} Y:{1} Z{2}", X, Y, Z);
        }
    }

    /// <summary>
    /// Measures the gyro's zero-rate baseline, accepting it only while the Wiimote is still:
    /// the baseline is the average of the first run of <see cref="WindowFrames"/> consecutive
    /// frames in which no axis varies by more than <see cref="MaxSpread"/> raw units. Without
    /// this check, movement during calibration ends up in the zero point and makes the camera
    /// drift until the next recenter.
    /// </summary>
    /// <remarks>
    /// The limits come from one Wiimote with Motion Plus and Nunchuk (pass-through, ~48 frames/s).
    /// Largest per-axis spread over 32 frames: 18-32 on a table, 68-141 held as still as
    /// possible, median 104 held relaxed, median 308 when moved slowly. With 48 frames and a
    /// limit of 150, every window on the table or held still passed, 68% of the relaxed ones,
    /// and none while moving. A rotation at a perfectly constant speed has no spread and cannot
    /// be told apart from rest this way.
    /// </remarks>
    public class GyroBaseline
    {
        /// <summary>
        /// The first frames after activation or a recenter are unreliable: on real hardware the
        /// very first one read ~1200 raw units off on yaw and ~3500 on pitch.
        /// </summary>
        public const int SkipFrames = 6;
        /// <summary>Number of consecutive still frames that are averaged.</summary>
        public const int WindowFrames = 48;
        /// <summary>Largest allowed max-min difference per axis within the window, in raw units.</summary>
        public const int MaxSpread = 150;

        private readonly int[][] _window = { new int[WindowFrames], new int[WindowFrames], new int[WindowFrames] };
        private int _skipped;
        private int _count;
        private int _next;

        /// <summary>True once a frame or a full window has been rejected because of movement.</summary>
        public bool MovementSeen { get; private set; }

        /// <summary>The measured baseline; valid after <see cref="Add"/> has returned true.</summary>
        public int ZeroYaw { get; private set; }
        /// <summary></summary>
        public int ZeroRoll { get; private set; }
        /// <summary></summary>
        public int ZeroPitch { get; private set; }

        /// <summary>
        /// Adds one gyro frame. Returns true when the last <see cref="WindowFrames"/> frames were
        /// still, which sets the baseline.
        /// </summary>
        /// <param name="allAxesSlow">False if any axis reported its fast-rotation range.</param>
        public bool Add(int yaw, int roll, int pitch, bool allAxesSlow)
        {
            if (_skipped < SkipFrames)
            {
                _skipped++;
                return false;
            }

            if (!allAxesSlow)
            {
                // Clearly moving, and the raw value is on a different scale: start over.
                _count = _next = 0;
                MovementSeen = true;
                return false;
            }

            _window[0][_next] = yaw;
            _window[1][_next] = roll;
            _window[2][_next] = pitch;
            _next = (_next + 1) % WindowFrames;
            if (_count < WindowFrames) _count++;
            if (_count < WindowFrames) return false;

            var average = new int[3];
            for (int axis = 0; axis < 3; axis++)
            {
                int min = int.MaxValue, max = int.MinValue;
                long sum = 0;
                foreach (int value in _window[axis])
                {
                    min = Math.Min(min, value);
                    max = Math.Max(max, value);
                    sum += value;
                }

                if (max - min > MaxSpread)
                {
                    MovementSeen = true;
                    return false;
                }

                average[axis] = (int)Math.Round((double)sum / WindowFrames);
            }

            ZeroYaw = average[0];
            ZeroRoll = average[1];
            ZeroPitch = average[2];
            return true;
        }
    }

    /// <summary>
    /// Wii Motion Plus gyroscope data (6-byte extension report, standalone/non-pass-through
    /// layout). Byte layout per community Wiimote protocol notes (wiibrew.org):
    ///   byte0 = Yaw  Speed bits 7-0,  byte3 bits 7-2 = Yaw  Speed bits 13-8, byte3 bit1 = Yaw  slow flag
    ///   byte1 = Roll Speed bits 7-0,  byte4 bits 7-2 = Roll Speed bits 13-8, byte4 bit1 = Roll slow flag
    ///   byte2 = Pitch Speed bits 7-0, byte5 bits 7-2 = Pitch Speed bits 13-8
    ///   byte3 bit0 = Pitch slow flag, byte4 bit0 = extension-connected flag
    /// "Slow" (high precision) mode is roughly 595 deg/s full scale; "fast" mode is roughly
    /// 2727 deg/s full scale. These scale constants are sourced from community documentation,
    /// not verified against real hardware - if the gyro feels too fast/slow in practice, this
    /// is the first thing to recalibrate.
    /// </summary>
    public struct Gyroscope : INintrollerParsable
    {
        /// <summary>Raw 14-bit speed readings (0-16383, centered near but not exactly 8192).</summary>
        public int rawYaw, rawRoll, rawPitch;

        /// <summary>True while rotating slowly enough for the higher-precision scale.</summary>
        public bool yawSlow, rollSlow;

        /// <summary>True when something is plugged into the Motion Plus's pass-through port.</summary>
        public bool extensionConnected;

        private bool _hasFrame;

        /// <summary><see cref="extensionConnected"/>, or null before the first Motion Plus frame.</summary>
        public bool? PassthroughConnected { get { return _hasFrame ? extensionConnected : (bool?)null; } }

        /// <summary>Degrees per second on each axis, zero-rate corrected.</summary>
        public double YawSpeed, RollSpeed, PitchSpeed;

        /// <summary>Raw zero-rate baseline, averaged automatically after activation or via Recenter().</summary>
        public int zeroYaw, zeroRoll, zeroPitch;
        private bool _zeroed;

        // Measures the zero-rate baseline; only exists while a measurement is running.
        private GyroBaseline _baseline;

        /// <summary>False while the zero-rate baseline is still being measured.</summary>
        public bool IsCalibrated { get { return _zeroed; } }

        /// <summary>True while calibration is held up because the Wiimote is moving.</summary>
        public bool IsWaitingForStillness { get { return !_zeroed && _baseline != null && _baseline.MovementSeen; } }

        /// <summary>Degrees/sec that should normalize to a full-scale (+-1) stick value.</summary>
        public double maxDegreesPerSecond;

        /// <summary>Full-deflection rate used when <see cref="maxDegreesPerSecond"/> is unset (&lt;= 0).</summary>
        public const double DefaultMaxDegreesPerSecond = 250.0;

        private const double SlowScale = 595.0 / 8192.0;
        private const double FastScale = 2727.0 / 8192.0;

        public void Parse(byte[] input, int offset = 0)
        {
            int b0 = input[offset + 0];
            int b1 = input[offset + 1];
            int b2 = input[offset + 2];
            int b3 = input[offset + 3];
            int b4 = input[offset + 4];
            int b5 = input[offset + 5];

            rawYaw = ((b3 >> 2) << 8) | b0;
            rawRoll = ((b4 >> 2) << 8) | b1;
            rawPitch = ((b5 >> 2) << 8) | b2;

            yawSlow = (b3 & 0x02) != 0;
            bool pitchSlow = (b3 & 0x01) != 0;
            rollSlow = (b4 & 0x02) != 0;
            extensionConnected = (b4 & 0x01) != 0;
            _hasFrame = true;

            if (!_zeroed)
            {
                AccumulateBaseline(yawSlow && rollSlow && pitchSlow);
                YawSpeed = RollSpeed = PitchSpeed = 0;
                return;
            }

            // Raw yaw increases when turning LEFT (verified on hardware, Wiimote pointed at the
            // screen), so negate it: positive YawSpeed = turning right, matching GYRORIGHT.
            YawSpeed = -(rawYaw - zeroYaw) * (yawSlow ? SlowScale : FastScale);
            RollSpeed = (rawRoll - zeroRoll) * (rollSlow ? SlowScale : FastScale);
            // Raw pitch increases when tilting the tip DOWN (verified on hardware), so negate it
            // too: positive PitchSpeed = tilting up, matching GYROUP.
            PitchSpeed = -(rawPitch - zeroPitch) * (pitchSlow ? SlowScale : FastScale);
        }

        private void AccumulateBaseline(bool allAxesSlow)
        {
            if (_baseline == null)
            {
                _baseline = new GyroBaseline();
            }

            if (_baseline.Add(rawYaw, rawRoll, rawPitch, allAxesSlow))
            {
                zeroYaw = _baseline.ZeroYaw;
                zeroRoll = _baseline.ZeroRoll;
                zeroPitch = _baseline.ZeroPitch;
                _zeroed = true;
                _baseline = null;
            }
        }

        /// <summary>
        /// Re-measures the "at rest" baseline. Gyro output reads zero until the Wiimote has been
        /// still for long enough (about 1s in pass-through mode).
        /// </summary>
        public void Recenter()
        {
            _zeroed = false;
            _baseline = null;
            YawSpeed = RollSpeed = PitchSpeed = 0;
        }

        /// <summary>Fraction (0..0.9) of the normalized range ignored around zero; the rest is rescaled to 0..1.</summary>
        public double deadzone;

        /// <summary>Flip the sign of the yaw (left/right) or pitch (up/down) output.</summary>
        public bool invertYaw, invertPitch;

        public float NormalizedYaw { get { return Normalize(invertYaw ? -YawSpeed : YawSpeed); } }
        public float NormalizedRoll { get { return Normalize(RollSpeed); } }
        public float NormalizedPitch { get { return Normalize(invertPitch ? -PitchSpeed : PitchSpeed); } }

        private float Normalize(double speed)
        {
            double max = maxDegreesPerSecond <= 0 ? DefaultMaxDegreesPerSecond : maxDegreesPerSecond;
            double n = speed / max;

            if (n > 1.0) n = 1.0;
            if (n < -1.0) n = -1.0;

            double dz = Math.Min(Math.Max(deadzone, 0), 0.9);
            if (dz > 0)
            {
                double magnitude = Math.Abs(n);
                n = magnitude <= dz ? 0 : Math.Sign(n) * (magnitude - dz) / (1 - dz);
            }

            return (float)n;
        }
    }

    /// <summary>
    /// Individual IR sensor point.
    /// </summary>
    public struct IRPoint
    {
        /// <summary></summary>
        public int rawX, rawY, size;
        //public float x, y;
        /// <summary>
        /// If this point is visible or not
        /// </summary>
        public bool visible;
    }

    /// <summary>
    /// Collection of IR sensor data.
    /// IR resolution is 1024x768
    /// </summary>
    public struct IR : INintrollerParsable, INintrollerNormalizable
    {
        /// <summary>
        /// Individual IR Point
        /// </summary>
        public IRPoint point1, point2, point3, point4;
        /// <summary>
        /// Calculated rotation angle
        /// </summary>
        //public float rotation;
        /// <summary>
        /// Distance between points 1 and 2
        /// </summary>
        //spublic float distance;
        /// <summary>
        /// Normalized pointer position
        /// </summary>
        public float X, Y;
        /// <summary>
        /// Normalized pointer position without deadzone consideration.
        /// </summary>
        public float X_NoDeadzone, Y_NoDeadzone;
        /// <summary>
        /// Area in which normalization returns 0
        /// </summary>
        public INintrollerBounds deadArea;
        /// <summary>
        /// Area in which everything outside of it is "out of bounds" resulting in max value.
        /// </summary>
        public int leftBounds, rightBounds, topBounds, bottomBounds;
        /// <summary>
        /// How the values should be set when no points are visible.
        /// </summary>
        public IRCamOffscreenBehavior offscreenBehavior;
        /// <summary>
        /// How many points need to be visible to produce output.
        /// </summary>
        public IRCamMinimumVisiblePoints minimumVisiblePoints;

        public void Parse(byte[] input, int offset = 0)
        {
            Parse(input, offset, offset == 3);
        }

        /// <summary>
        /// Parse IR sensor data
        /// </summary>
        /// <param name="input"></param>
        /// <param name="offset"></param>
        /// <param name="basic"></param>
        public void Parse(byte[] input, int offset, bool basic)
        {
            point1.rawX = input[offset] | ((input[offset + 2] & 0b_0011_0000) << 4);
            point1.rawY = input[offset + 1] | ((input[offset + 2] & 0b_1100_0000) << 2);

            if (basic)
            {
                // Basic Mode
                point2.rawX = input[offset + 3] | ((input[offset + 2] & 0b_0000_0011) << 8);
                point2.rawY = input[offset + 4] | ((input[offset + 2] & 0b_0000_1100) << 6);
                point3.rawX = input[offset + 5] | ((input[offset + 7] & 0b_0011_0000) << 4);
                point3.rawY = input[offset + 6] | ((input[offset + 7] & 0b_1100_0000) << 2);
                point4.rawX = input[offset + 8] | ((input[offset + 7] & 0b_0000_0011) << 8);
                point4.rawY = input[offset + 9] | ((input[offset + 7] & 0b_0000_1100) << 6);

                point1.size = 0x00;
                point2.size = 0x00;
                point3.size = 0x00;
                point4.size = 0x00;

                point1.visible = !(input[offset] == 0xFF && input[offset + 1] == 0xFF);
                point2.visible = !(input[offset + 3] == 0xFF && input[offset + 4] == 0xFF);
                point3.visible = !(input[offset + 5] == 0xFF && input[offset + 6] == 0xFF);
                point4.visible = !(input[offset + 8] == 0xFF && input[offset + 9] == 0xFF);
            }
            else
            {
                // Extended Mode
                point2.rawX = input[offset + 3] | ((input[offset + 5] & 0b_0011_0000) << 4);
                point2.rawY = input[offset + 4] | ((input[offset + 5] & 0b_1100_0000) << 2);
                point3.rawX = input[offset + 6] | ((input[offset + 8] & 0b_0011_0000) << 4);
                point3.rawY = input[offset + 7] | ((input[offset + 8] & 0b_1100_0000) << 2);
                point4.rawX = input[offset + 9] | ((input[offset + 11] & 0b_0011_0000) << 4);
                point4.rawY = input[offset + 10] | ((input[offset + 11] & 0b_1100_0000) << 2);

                point1.size = input[offset + 2] & 0x0F;
                point2.size = input[offset + 5] & 0x0F;
                point3.size = input[offset + 8] & 0x0F;
                point4.size = input[offset + 11] & 0x0F;

                point1.visible = !(input[offset] == 0xFF && input[offset + 1] == 0xFF);
                point2.visible = !(input[offset + 3] == 0xFF && input[offset + 4] == 0xFF);
                point3.visible = !(input[offset + 6] == 0xFF && input[offset + 7] == 0xFF);
                point4.visible = !(input[offset + 9] == 0xFF && input[offset + 10] == 0xFF);
            }
        }

        /// <summary>
        /// Calculates (X,Y) point, rotation, and distance
        /// </summary>
        public void Normalize()
        {
            int visiblePoints = point1.visible ? 1 : 0;
            if (point2.visible) visiblePoints += 1;
            // TODO: work with more points

            var viz = minimumVisiblePoints;
            if (viz == IRCamMinimumVisiblePoints.Default)
            {
                viz = IRCamMinimumVisiblePoints.Two;
            }

            if (viz == IRCamMinimumVisiblePoints.One && visiblePoints < 1)
            {
                SetFallback();
                return;
            }

            if (viz == IRCamMinimumVisiblePoints.Two && visiblePoints < 2)
            {
                SetFallback();
                return;
            }

            IRPoint midPoint = new IRPoint();

            if (point1.visible && point2.visible)
            {
                midPoint.rawX = point1.rawX + (point2.rawX - point1.rawX) / 2;
                midPoint.rawY = point1.rawY + (point2.rawY - point1.rawY) / 2;
                midPoint.visible = true;
            }
            else if (point1.visible)
            {
                midPoint = point1;
            }
            else if (point2.visible)
            {
                midPoint = point2;
            }

            if (midPoint.visible)
            {
                if (midPoint.rawX < leftBounds)
                {
                    X_NoDeadzone = 1f;
                }
                else if (midPoint.rawX > rightBounds)
                {
                    X_NoDeadzone = -1f;
                }
                else
                {
                    float size = rightBounds - leftBounds;
                    if (size != 0)
                        X_NoDeadzone = 1f - ((midPoint.rawX - leftBounds) / size * 2f);
                }

                if (midPoint.rawY < topBounds)
                {
                    Y_NoDeadzone = 1f;
                }
                else if (midPoint.rawY > bottomBounds)
                {
                    Y_NoDeadzone = -1f;
                }
                else
                {
                    float size = bottomBounds - topBounds;
                    if (size != 0)
                        Y_NoDeadzone = 1f - ((midPoint.rawY - topBounds) / size * 2f);
                }

                if (deadArea != null && deadArea.InBounds(midPoint.rawX, midPoint.rawY))
                {
                    X = 0;
                    Y = 0;
                }
                else //if (deadArea is SquareBoundry square)
                {
                    X = X_NoDeadzone;
                    Y = Y_NoDeadzone;
                }
            }
            else
            {
                SetFallback();
            }
        }

        private void SetFallback()
        {
            if (offscreenBehavior == IRCamOffscreenBehavior.ReturnToCenter)
            {
                X = 0;
                Y = 0;
                X_NoDeadzone = 0;
                Y_NoDeadzone = 0;
            }
        }

        /// <summary>
        /// Creates a readable string of the IR normalized oint.
        /// </summary>
        /// <returns>String representing IR Point</returns>
        public override string ToString()
        {
            return string.Format("X:{0} Y:{1}", X, Y);
        }
    }

    /// <summary>
    /// Class to represent Trigger input
    /// </summary>
    public struct Trigger : INintrollerParsable, INintrollerNormalizable
    {
        /// <summary>
        /// Raw input value
        /// </summary>
        public short rawValue;
        /// <summary>
        /// Normalized input value
        /// </summary>
        public float value;
        /// <summary>
        /// Fully pressed
        /// </summary>
        public bool full;

        /// <summary>
        /// Calibration
        /// </summary>
        public int min, max;

        /// <summary>
        /// Parses trigger data
        /// </summary>
        /// <param name="input"></param>
        /// <param name="offset"></param>
        public void Parse(byte[] input, int offset = 0)
        {
            Parse(input, offset, false);
        }

        // TODO: Check if we shoud be using rawValue here, & set full
        public void Parse(byte[] input, int offset, bool isLeft)
        {
            if (isLeft)
            {
                value = (byte)(((input[offset] & 0x60) >> 2) | (input[offset + 1] >> 5));
            }
            else
            {
                value = (byte)(input[offset] & 0x1F);
            }
        }

        /// <summary>
        /// Copy calibration members from another Trigger object
        /// </summary>
        /// <param name="calibration">Calibration data to copy</param>
        public void Calibrate(Trigger calibration)
        {
            min = calibration.min;
            max = calibration.max;
        }

        /// <summary>
        /// Normalize value
        /// </summary>
        public void Normalize()
        {
            if (rawValue < min)
            {
                value = 0f;
            }
            else
            {
                value = (float)(rawValue - min) / (float)(max == 0 ? 31 : max - min);
            }
        }
    }

    /// <summary>
    /// Class representing joystick data
    /// </summary>
    public struct Joystick : INintrollerNormalizable
    {
        /// <summary>
        /// Raw value
        /// </summary>
        public int rawX, rawY;
        /// <summary>
        /// Normalized value
        /// </summary>
        public float X, Y;

        // calibration values
        /// <summary>Middle / Neutral position.</summary>
        public int centerX, centerY;
        /// <summary>Minimum position (registers as -1 when normalized)</summary>
        public int minX, minY;
        /// <summary>Maximum position (registers as +1 when normalized)</summary>
        public int maxX, maxY;
        /// <summary>Magnitude where positions should be ignored when within.</summary>
        public int deadX, deadY;
        /// <summary>Asymetrical positions should be ignored when within.</summary>
        public int deadXp, deadXn, deadYp, deadYn;
        /// <summary>Minimum normalized output amount</summary>
        public float antiDeadzone;

        /// <summary>
        /// Copy calibration values from another Joystick object
        /// </summary>
        /// <param name="calibration">Joystick data to copy from</param>
        public void Calibrate(Joystick calibration)
        {
            centerX = calibration.centerX;
            centerY = calibration.centerY;

            minX = calibration.minX;
            minY = calibration.minY;

            maxX = calibration.maxX;
            maxY = calibration.maxY;

            if (calibration.deadXp == 0 && calibration.deadXn == 0)
            {
                deadX = calibration.deadX;
                deadXp = deadX;
                deadXn = -deadXp;
            }
            else
            {
                deadXp = calibration.deadXp;
                deadXn = calibration.deadXn;
                deadX = deadXp;
            }

            if (calibration.deadYp == 0 && calibration.deadYn == 0)
            {
                deadY = calibration.deadY;
                deadYp = deadY;
                deadYn = -deadY;
            }
            else
            {
                deadYp = calibration.deadYp;
                deadYn = calibration.deadYn;
                deadY = deadYp;
            }

            antiDeadzone = calibration.antiDeadzone;
        }

        /// <summary>
        /// Normalizes raw values to calculate X and Y
        /// </summary>
        public void Normalize()
        {
            // This is a square deadzone
            if ((rawX - centerX < deadXp && rawX - centerX > deadXn) && (rawY - centerY < deadYp && rawY - centerY > deadYn))
            {
                X = 0;
                Y = 0;
                return;
            }

            X = Nintroller.Normalize(rawX, minX, centerX, maxX, deadXp, deadXn);
            Y = Nintroller.Normalize(rawY, minY, centerY, maxY, deadYp, deadYn);

            if (antiDeadzone != 0)
            {
                if (X != 0)
                    X = X * (1f - antiDeadzone) + antiDeadzone * Math.Sign(X);

                if (Y != 0)
                    Y = Y * (1f - antiDeadzone) + antiDeadzone * Math.Sign(Y);
            }
        }

        /// <summary>
        /// Creates a readable string value representing X and Y
        /// </summary>
        /// <returns>String of X and Y Axes</returns>
        public override string ToString()
        {
            return string.Format("X:{0} Y:{1}", X, Y);
        }
    }

    /// <summary>
    /// Represents a circular boundry
    /// </summary>
    public struct CircularBoundry : INintrollerBounds
    {
        /// <summary>Center X of circle</summary>
        public int center_x;
        /// <summary>Center Y of circle</summary>
        public int center_y;
        /// <summary>Size of the circle</summary>
        public int radius;

        /// <summary>
        /// Creates a circular boundry with the given parameters.
        /// </summary>
        /// <param name="center_x">Center point X</param>
        /// <param name="center_y">Center point Y</param>
        /// <param name="radius">Size of the boundy</param>
        public CircularBoundry(int center_x, int center_y, int radius)
        {
            this.center_x = center_x;
            this.center_y = center_y;
            this.radius = radius;
        }

        /// <summary>
        /// Checks if point is within boundry.
        /// </summary>
        /// <param name="x">X point</param>
        /// <param name="y">Y point</param>
        /// <returns>True if within boundry</returns>
        public bool InBounds(float x, float y = 0)
        {
            var dist = Math.Sqrt(Math.Pow(center_x - x, 2) + Math.Pow(center_y - y, 2));

            if (dist <= radius) 
                return true;
            else 
                return false;
        }
    }

    /// <summary>
    /// Represents a square/rectangular boundry
    /// </summary>
    public struct SquareBoundry : INintrollerBounds
    {
        /// <summary>Center X point of box</summary>
        public int center_x;
        /// <summary>Center Y point of box</summary>
        public int center_y;
        /// <summary>Width of box</summary>
        public int width;
        /// <summary>Height of box</summary>
        public int height;

        /// <summary>
        /// Creates a bounding area based on the given parameters.
        /// </summary>
        /// <param name="x">Center X</param>
        /// <param name="y">Center Y</param>
        /// <param name="w">Width</param>
        /// <param name="h">Height</param>
        public SquareBoundry(int x, int y, int w, int h)
        {
            center_x = x;
            center_y = y;
            width = w;
            height = h;
        }

        /// <summary>
        /// Checks if the given point is in the boundry
        /// </summary>
        /// <param name="x">X value</param>
        /// <param name="y">Y value</param>
        /// <returns>True if within the boundry</returns>
        public bool InBounds(float x, float y = 0)
        {
            if (x > (center_x - width/2) && x < (center_x + width/2))
            {
                if (y > (center_y - height/2) && y < (center_y + height/2))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public struct ZonePoint
    {
        public float X;
        public float Y;
    }

    public struct RectangularZone
    {
        /// <summary>
        /// Makes up where the expected center pont is.
        /// </summary>
        public int centerX, centerY;
        /// <summary>
        /// Defines the area in which the output is (0, 0).
        /// </summary>
        public int deadX, deadY, deadWidth, deadHeight;
        /// <summary>
        /// Defines the outter space where the output is (1, 1).
        /// </summary>
        public int limitMinX, limitMaxX, limitMinY, limitMaxY;
        
        public ZonePoint Evaluate(int rawX, int rawY)
        {
            var result = new ZonePoint { X = 0, Y = 0 };

            // Deadzone check
            if (rawX > (deadX - deadWidth / 2) && rawX < (deadX + deadWidth / 2))
            {
                if (rawY > (deadY - deadHeight / 2) && rawY < (deadY + deadWidth / 2))
                {
                    return result;
                }
            }

            // Evaluate X
            if (rawX >= limitMaxX)
            {
                result.X = 1f;
            }
            else if (rawX <= limitMinX)
            {
                result.X = -1f;
            }
            else if (rawX > centerX)
            {
                float range = limitMaxX - centerX;
                result.X = range == 0 ? 0 : (limitMaxX - rawX) / range;
            }
            else
            {
                float range = centerX - limitMinX;
                result.X = range == 0 ? 0 : (rawX - limitMinX) / range;
            }

            // Evaluate Y
            if (rawY >= limitMaxY)
            {
                result.Y = 1f;
            }
            else if (rawY <= limitMinY)
            {
                result.Y = -1f;
            }
            else if (rawY > centerY)
            {
                float range = limitMaxY - centerY;
                result.Y = range == 0 ? 0 : (limitMaxY - rawX) / range;
            }
            else
            {
                float range = centerY - limitMinY;
                result.Y = range == 0 ? 0 : (rawY - limitMinY) / range;
            }

            return result;
        }
    }
}
