namespace DualSenseFlow.Core.Lighting;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public static RgbColor Black => new(0, 0, 0);
    public static RgbColor PlayStationBlue => new(0, 112, 255);
    public static RgbColor CyberMagenta => new(255, 24, 168);
    public static RgbColor Emerald => new(0, 230, 118);
    public static RgbColor SunsetAmber => new(255, 110, 0);
    public static RgbColor PureWhite => new(255, 255, 255);
    public static RgbColor CrimsonRed => new(255, 28, 48);
}

/// <summary>
/// Smooth HSV-to-RGB color wheel math, sinusoidal breathing curves,
/// and battery-level gradient computation.
/// </summary>
public static class ColorMath
{
    /// <summary>
    /// Converts HSV (Hue 0..360 continuous wrap, Saturation 0..1, Value 0..1)
    /// into smooth 8-bit sRGB with zero discontinuities across the 0°/360° boundary.
    /// </summary>
    public static RgbColor HsvToRgb(double hueDegrees, double saturation, double value)
    {
        double h = ((hueDegrees % 360.0) + 360.0) % 360.0;
        double s = Math.Clamp(saturation, 0.0, 1.0);
        double v = Math.Clamp(value, 0.0, 1.0);

        if (v <= 0.0)
            return RgbColor.Black;

        if (s <= 0.0)
        {
            byte gray = (byte)Math.Round(v * 255.0);
            return new RgbColor(gray, gray, gray);
        }

        double sector = h / 60.0;
        int i = (int)Math.Floor(sector);
        double f = sector - i;

        double p = v * (1.0 - s);
        double q = v * (1.0 - s * f);
        double t = v * (1.0 - s * (1.0 - f));

        var (r, g, b) = i switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q)
        };

        return new RgbColor(
            (byte)Math.Clamp((int)Math.Round(r * 255.0), 0, 255),
            (byte)Math.Clamp((int)Math.Round(g * 255.0), 0, 255),
            (byte)Math.Clamp((int)Math.Round(b * 255.0), 0, 255));
    }

    public static (double Hue, double Saturation, double Value) RgbToHsv(RgbColor color)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double h = 0.0;
        if (delta > 1e-6)
        {
            if (max == r)
                h = 60.0 * (((g - b) / delta) % 6.0);
            else if (max == g)
                h = 60.0 * (((b - r) / delta) + 2.0);
            else
                h = 60.0 * (((r - g) / delta) + 4.0);
        }

        if (h < 0.0) h += 360.0;

        double s = max <= 1e-6 ? 0.0 : delta / max;
        return (h, s, max);
    }

    public static RgbColor ScaleBrightness(RgbColor color, double brightnessFactor)
    {
        double k = Math.Clamp(brightnessFactor, 0.0, 1.0);
        return new RgbColor(
            (byte)Math.Clamp((int)Math.Round(color.R * k), 0, 255),
            (byte)Math.Clamp((int)Math.Round(color.G * k), 0, 255),
            (byte)Math.Clamp((int)Math.Round(color.B * k), 0, 255));
    }

    /// <summary>
    /// Computes a smooth battery-level indicator color:
    /// 0% = Crimson Red (0°), 50% = Warm Amber/Yellow (55°), 100% = Emerald Green (130°).
    /// </summary>
    public static RgbColor BatteryLevelColor(int batteryPercent, double brightnessFactor)
    {
        double ratio = Math.Clamp(batteryPercent / 100.0, 0.0, 1.0);
        double hue = ratio * 130.0; // Smooth 0° (Red) -> 60° (Yellow) -> 130° (Green)
        return HsvToRgb(hue, 1.0, Math.Clamp(brightnessFactor, 0.0, 1.0));
    }

    /// <summary>
    /// Smooth raised-cosine breathing envelope in [minFloor .. 1.0] for phase in [0 .. 1).
    /// </summary>
    public static double BreathingEnvelope(double phase01, double minFloor = 0.08)
    {
        double wave = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * phase01);
        return minFloor + (1.0 - minFloor) * wave;
    }
}
