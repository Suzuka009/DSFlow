namespace DualSenseFlow.Core.Input;

public enum StickHealthStatus
{
    Healthy = 0,
    MinorDrift = 1,
    DriftDetected = 2
}

public sealed record StickDriftReport(
    double NormalizedX,
    double NormalizedY,
    double DriftPercent,
    double RecommendedDeadzone,
    StickHealthStatus Health);

/// <summary>
/// Precision analog stick drift analysis, circularity error measurement, and auto-deadzone calculation.
/// </summary>
public static class StickDiagnosticsMath
{
    public const int CircularitySectorCount = 72; // 5° per bucket around 360°

    /// <summary>
    /// Evaluates current resting stick coordinates (-1.0..+1.0) and reports drift %, health, and recommended deadzone.
    /// </summary>
    public static StickDriftReport EvaluateRestingDrift(byte rawX, byte rawY, double configuredDeadzone)
    {
        double nx = StickMath.NormalizeAxis(rawX);
        double ny = StickMath.NormalizeAxis(rawY);
        double magnitude = Math.Sqrt(nx * nx + ny * ny);
        double driftPct = Math.Round(Math.Clamp(magnitude * 100.0, 0.0, 100.0), 2);

        // Recommended deadzone = resting offset + 3% safety headroom, clamped to [0.04, 0.35]
        double recommended = Math.Clamp(Math.Ceiling((magnitude + 0.03) * 100.0) / 100.0, 0.04, 0.35);

        StickHealthStatus health = magnitude switch
        {
            <= 0.045 => StickHealthStatus.Healthy,
            <= 0.095 when magnitude <= configuredDeadzone => StickHealthStatus.MinorDrift,
            _ => StickHealthStatus.DriftDetected
        };

        return new StickDriftReport(
            Math.Round(nx, 3),
            Math.Round(ny, 3),
            driftPct,
            recommended,
            health);
    }

    /// <summary>
    /// Records the peak radial reach of an analog stick into a 72-sector (5° bucket) array for circularity testing.
    /// </summary>
    public static void RecordCircularitySample(double[] sectorMaxRadii, double nx, double ny)
    {
        if (sectorMaxRadii.Length == 0)
            return;

        double r = Math.Sqrt(nx * nx + ny * ny);
        if (r < 0.25) // Ignore resting center noise
            return;

        double angleDeg = Math.Atan2(ny, nx) * (180.0 / Math.PI);
        if (angleDeg < 0) angleDeg += 360.0;

        int sector = (int)Math.Round(angleDeg / (360.0 / sectorMaxRadii.Length)) % sectorMaxRadii.Length;
        if (r > sectorMaxRadii[sector])
        {
            sectorMaxRadii[sector] = Math.Min(r, 1.4142);
        }
    }

    /// <summary>
    /// Computes average circularity error percentage (deviation from ideal unit circle r = 1.0)
    /// across all visited angular sectors.
    /// </summary>
    public static (double ErrorPercent, int VisitedSectors) ComputeCircularityError(double[] sectorMaxRadii)
    {
        double sumError = 0;
        int visited = 0;

        for (int i = 0; i < sectorMaxRadii.Length; i++)
        {
            double r = sectorMaxRadii[i];
            if (r > 0.25)
            {
                sumError += Math.Abs(r - 1.0);
                visited++;
            }
        }

        if (visited == 0)
            return (0.0, 0);

        return (Math.Round((sumError / visited) * 100.0, 1), visited);
    }
}
