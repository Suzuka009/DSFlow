namespace DualSenseFlow.Core.Input;

public enum StickHealthStatus
{
    Healthy = 0,
    ActiveMoving = 1,
    MinorDrift = 2,
    DriftDetected = 3
}

public sealed record StickDriftReport(
    double NormalizedX,
    double NormalizedY,
    double DriftPercent,
    double RecommendedDeadzone,
    StickHealthStatus Health);

/// <summary>
/// Stateful per-stick idle/resting drift evaluator.
/// NEVER falsely flags Stick Drift Detected while the user is actively moving the stick
/// or running the 360-degree Circularity Test. Confirms drift strictly when the stick has been
/// stationary (near-zero movement velocity) for >= 600ms while resting off-center beyond deadzone.
/// </summary>
public sealed class StickDriftTracker
{
    public const double MovementVelocityThreshold = 0.015;
    public const double IdleConfirmMs = 600.0;
    public const double HealthyCenterTolerance = 0.045;

    private double _lastX;
    private double _lastY;
    private long _lastTimestampMs;
    private double _idleElapsedMs;
    private bool _hasBaseline;

    public void Reset()
    {
        _lastX = 0;
        _lastY = 0;
        _lastTimestampMs = 0;
        _idleElapsedMs = 0;
        _hasBaseline = false;
    }

    public StickDriftReport Update(
        byte rawX,
        byte rawY,
        double configuredDeadzone,
        long timestampMs,
        bool isCircularityTestActive = false)
    {
        double nx = StickMath.NormalizeAxis(rawX);
        double ny = StickMath.NormalizeAxis(rawY);
        double magnitude = Math.Sqrt(nx * nx + ny * ny);
        double driftPct = Math.Round(Math.Clamp(magnitude * 100.0, 0.0, 100.0), 1);
        double recommended = Math.Clamp(Math.Ceiling((magnitude + 0.03) * 100.0) / 100.0, 0.04, 0.35);

        if (!_hasBaseline)
        {
            _lastX = nx;
            _lastY = ny;
            _lastTimestampMs = timestampMs;
            _idleElapsedMs = 0;
            _hasBaseline = true;
        }
        else
        {
            double deltaPos = Math.Sqrt((nx - _lastX) * (nx - _lastX) + (ny - _lastY) * (ny - _lastY));
            double deltaMs = Math.Clamp(timestampMs - _lastTimestampMs, 0, 500);
            _lastX = nx;
            _lastY = ny;
            _lastTimestampMs = timestampMs;

            if (deltaPos > MovementVelocityThreshold)
            {
                _idleElapsedMs = 0;
            }
            else
            {
                _idleElapsedMs = Math.Min(IdleConfirmMs + 500.0, _idleElapsedMs + deltaMs);
            }
        }

        // While actively moving or running the Circularity Test at outer edges, NEVER flag stick drift
        if (isCircularityTestActive && magnitude > 0.20)
        {
            return new StickDriftReport(Math.Round(nx, 3), Math.Round(ny, 3), driftPct, recommended, StickHealthStatus.ActiveMoving);
        }

        if (_idleElapsedMs < IdleConfirmMs)
        {
            var status = magnitude <= HealthyCenterTolerance
                ? StickHealthStatus.Healthy
                : StickHealthStatus.ActiveMoving;
            return new StickDriftReport(Math.Round(nx, 3), Math.Round(ny, 3), driftPct, recommended, status);
        }

        // Stick has been resting stationary for >= 600ms: evaluate true resting drift!
        StickHealthStatus restingHealth;
        if (magnitude <= HealthyCenterTolerance)
        {
            restingHealth = StickHealthStatus.Healthy;
        }
        else if (magnitude > 0.72)
        {
            // User is intentionally holding the stick at the physical outer rim
            restingHealth = StickHealthStatus.ActiveMoving;
        }
        else if (magnitude <= Math.Max(configuredDeadzone, HealthyCenterTolerance))
        {
            restingHealth = StickHealthStatus.MinorDrift;
        }
        else
        {
            restingHealth = StickHealthStatus.DriftDetected;
        }

        return new StickDriftReport(
            Math.Round(nx, 3),
            Math.Round(ny, 3),
            driftPct,
            recommended,
            restingHealth);
    }
}

/// <summary>
/// Precision analog stick drift analysis, circularity error measurement, and auto-deadzone calculation.
/// </summary>
public static class StickDiagnosticsMath
{
    public const int CircularitySectorCount = 72; // 5° per bucket around 360°

    /// <summary>
    /// Evaluates resting stick coordinates (-1.0..+1.0) at a single snapshot and reports drift %, health, and recommended deadzone.
    /// </summary>
    public static StickDriftReport EvaluateRestingDrift(byte rawX, byte rawY, double configuredDeadzone)
    {
        double nx = StickMath.NormalizeAxis(rawX);
        double ny = StickMath.NormalizeAxis(rawY);
        double magnitude = Math.Sqrt(nx * nx + ny * ny);
        double driftPct = Math.Round(Math.Clamp(magnitude * 100.0, 0.0, 100.0), 2);
        double recommended = Math.Clamp(Math.Ceiling((magnitude + 0.03) * 100.0) / 100.0, 0.04, 0.35);

        StickHealthStatus health = magnitude switch
        {
            <= 0.045 => StickHealthStatus.Healthy,
            > 0.72 => StickHealthStatus.ActiveMoving,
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
        if (r < 0.25)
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
