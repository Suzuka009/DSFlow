using System.Buffers.Binary;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// DualSense IMU calibration parsed from Feature Report 0x05 (41 bytes),
/// with optional user zero-bias recalibration and safe nominal fallbacks.
/// </summary>
public sealed class ImuCalibration
{
    // Nominal DualSense scales when Feature Report 0x05 is unavailable
    private const float DefaultGyroDpsPerUnit = 2000.0f / 32768.0f; // ~0.061 deg/s per LSB
    private const float DefaultAccelGPerUnit = 1.0f / 8192.0f;      // 8192 LSB/g

    public float GyroPitchBias { get; private set; }
    public float GyroYawBias { get; private set; }
    public float GyroRollBias { get; private set; }

    public float GyroPitchScale { get; private set; } = DefaultGyroDpsPerUnit;
    public float GyroYawScale { get; private set; } = DefaultGyroDpsPerUnit;
    public float GyroRollScale { get; private set; } = DefaultGyroDpsPerUnit;

    public float AccelXBias { get; private set; }
    public float AccelYBias { get; private set; }
    public float AccelZBias { get; private set; }

    public float AccelXScale { get; private set; } = DefaultAccelGPerUnit;
    public float AccelYScale { get; private set; } = DefaultAccelGPerUnit;
    public float AccelZScale { get; private set; } = DefaultAccelGPerUnit;

    public float UserGyroPitchOffset { get; private set; }
    public float UserGyroYawOffset { get; private set; }
    public float UserGyroRollOffset { get; private set; }

    public static ImuCalibration CreateDefault() => new();

    /// <summary>
    /// Parses Feature Report 0x05 (41 bytes) following Sony hid-playstation.c layout.
    /// </summary>
    public static ImuCalibration ParseFeatureReport05(ReadOnlySpan<byte> report)
    {
        var cal = new ImuCalibration();
        if (report.Length < 37 || report[0] != DualSenseConstants.FeatureReportCalibration)
            return cal;

        short gyroPitchBias = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(1, 2));
        short gyroYawBias = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(3, 2));
        short gyroRollBias = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(5, 2));

        short gyroPitchPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(7, 2));
        short gyroPitchMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(9, 2));
        short gyroYawPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(11, 2));
        short gyroYawMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(13, 2));
        short gyroRollPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(15, 2));
        short gyroRollMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(17, 2));

        short speedPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(19, 2));
        short speedMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(21, 2));

        short accelXPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(23, 2));
        short accelXMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(25, 2));
        short accelYPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(27, 2));
        short accelYMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(29, 2));
        short accelZPlus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(31, 2));
        short accelZMinus = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(33, 2));

        int speed2x = speedPlus + speedMinus;
        if (speed2x > 0)
        {
            int pitchRange = gyroPitchPlus - gyroPitchMinus;
            int yawRange = gyroYawPlus - gyroYawMinus;
            int rollRange = gyroRollPlus - gyroRollMinus;

            cal.GyroPitchBias = gyroPitchBias;
            cal.GyroYawBias = gyroYawBias;
            cal.GyroRollBias = gyroRollBias;

            if (pitchRange != 0) cal.GyroPitchScale = (float)speed2x / pitchRange;
            if (yawRange != 0) cal.GyroYawScale = (float)speed2x / yawRange;
            if (rollRange != 0) cal.GyroRollScale = (float)speed2x / rollRange;
        }

        int rangeX = accelXPlus - accelXMinus;
        int rangeY = accelYPlus - accelYMinus;
        int rangeZ = accelZPlus - accelZMinus;

        if (rangeX != 0)
        {
            cal.AccelXBias = (accelXPlus + accelXMinus) * 0.5f;
            cal.AccelXScale = 2.0f / rangeX;
        }
        if (rangeY != 0)
        {
            cal.AccelYBias = (accelYPlus + accelYMinus) * 0.5f;
            cal.AccelYScale = 2.0f / rangeY;
        }
        if (rangeZ != 0)
        {
            cal.AccelZBias = (accelZPlus + accelZMinus) * 0.5f;
            cal.AccelZScale = 2.0f / rangeZ;
        }

        return cal;
    }

    public void SetUserGyroZeroOffset(float pitchDps, float yawDps, float rollDps)
    {
        UserGyroPitchOffset = pitchDps;
        UserGyroYawOffset = yawDps;
        UserGyroRollOffset = rollDps;
    }

    public void ResetUserGyroOffset()
    {
        UserGyroPitchOffset = 0;
        UserGyroYawOffset = 0;
        UserGyroRollOffset = 0;
    }

    public (float PitchDps, float YawDps, float RollDps) CalibrateGyro(short rawPitch, short rawYaw, short rawRoll) =>
    (
        (rawPitch - GyroPitchBias) * GyroPitchScale - UserGyroPitchOffset,
        (rawYaw - GyroYawBias) * GyroYawScale - UserGyroYawOffset,
        (rawRoll - GyroRollBias) * GyroRollScale - UserGyroRollOffset
    );

    public (float X, float Y, float Z) CalibrateAccel(short rawX, short rawY, short rawZ) =>
    (
        (rawX - AccelXBias) * AccelXScale,
        (rawY - AccelYBias) * AccelYScale,
        (rawZ - AccelZBias) * AccelZScale
    );
}
