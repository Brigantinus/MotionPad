using System.Collections.Generic;

namespace NintrollerLib
{
    public interface INintrollerState : IEnumerable<KeyValuePair<string, float>>
    {
        void Update(byte[] data);
        float GetValue(string input);
        void SetCalibration(Calibrations.CalibrationPreset preset);
        void SetCalibration(INintrollerState from);
        void SetCalibration(string calibrationString);
        string GetCalibrationString();
        bool CalibrationEmpty { get; }
    }

    public interface IWiimoteExtension
    {
        Wiimote wiimote { get; set;  }
    }

    /// <summary>
    /// Implemented by states that track a drifting sensor (e.g. a Motion Plus gyro) which
    /// needs to be re-zeroed on demand, such as from a dedicated recenter button.
    /// </summary>
    public interface IRecenterable
    {
        void Recenter();
    }

    /// <summary>
    /// Implemented by states with a Motion Plus gyro whose rotation speed is normalized to a
    /// -1..1 axis value. <see cref="GyroMaxDegreesPerSecond"/> is the rotation speed that maps
    /// to full deflection - lower means more sensitive. Values &lt;= 0 fall back to the default.
    /// </summary>
    public interface IGyroSensitivity
    {
        double GyroMaxDegreesPerSecond { get; set; }
        double GyroDeadzone { get; set; }
        bool GyroInvertYaw { get; set; }
        bool GyroInvertPitch { get; set; }
        bool IsGyroCalibrated { get; }
        bool IsGyroWaitingForStillness { get; }
        /// <summary>Whether the Motion Plus reports something in its pass-through port; null if not known yet.</summary>
        bool? GyroPassthroughConnected { get; }
    }

    // TODO: I likely don't need this interface. Also clashes with IR
    public interface INintrollerParsable
    {
        void Parse(byte[] input, int offset = 0);
    }

    public interface INintrollerNormalizable
    {
        void Normalize();
    }

    public interface INintrollerBounds
    {
        bool InBounds(float x, float y = 0);
    }
}
