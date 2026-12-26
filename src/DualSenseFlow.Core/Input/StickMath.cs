namespace DualSenseFlow.Core.Input;

/// <summary>
/// Analog stick normalization, smooth radial deadzone rescaling, and virtual gamepad conversions.
/// </summary>
public static class StickMath
{
    /// <summary>
    /// Converts raw DualSense 0..255 axis value into normalized [-1.0 .. +1.0].
    /// </summary>
    public static double NormalizeAxis(byte raw) =>
        Math.Clamp((raw - 127.5) / 127.5, -1.0, 1.0);

    /// <summary>
    /// Applies smooth radial inner deadzone and outer saturation threshold without sudden snap jumps.
    /// </summary>
    public static (double X, double Y) ApplyRadialDeadzone(
        byte rawX,
        byte rawY,
        double innerDeadzone,
        double outerThreshold = 0.98)
    {
        double x = NormalizeAxis(rawX);
        double y = NormalizeAxis(rawY);
        double mag = Math.Sqrt(x * x + y * y);

        double dead = Math.Clamp(innerDeadzone, 0.0, 0.6);
        double outer = Math.Clamp(outerThreshold, dead + 0.1, 1.0);

        if (mag <= dead || mag <= 1e-6)
            return (0.0, 0.0);

        double rescaled = Math.Clamp((mag - dead) / (outer - dead), 0.0, 1.0);
        double scale = rescaled / mag;
        return (Math.Clamp(x * scale, -1.0, 1.0), Math.Clamp(y * scale, -1.0, 1.0));
    }

    /// <summary>
    /// Converts normalized [-1 .. +1] axis to signed 16-bit Xbox 360 stick coordinate.
    /// Note: Xbox 360 Y axis is inverted relative to HID (up = +32767).
    /// </summary>
    public static short ToXboxAxis(double normalized, bool invert = false)
    {
        double v = Math.Clamp(invert ? -normalized : normalized, -1.0, 1.0);
        return v >= 0.0
            ? (short)Math.Round(v * short.MaxValue)
            : (short)Math.Round(v * 32768.0);
    }

    /// <summary>
    /// Converts normalized [-1 .. +1] axis back to unsigned 0..255 byte (DualShock 4 HID space).
    /// </summary>
    public static byte ToByteAxis(double normalized)
    {
        double v = Math.Clamp(normalized, -1.0, 1.0);
        return (byte)Math.Clamp((int)Math.Round((v + 1.0) * 127.5), 0, 255);
    }
}
