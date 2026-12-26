using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Lighting;

/// <summary>
/// Frame-rate independent DualSense lightbar animation state machine.
/// Drives Continuous RGB Rainbow Cycle (default), Static, Breathing, Battery-Level, and Off modes.
/// </summary>
public sealed class RgbEngine
{
    private double _currentHue;
    private double _breathPhase;

    public double CurrentHue => _currentHue;
    public bool IsPaused { get; set; }
    public RgbColor LastComputedColor { get; private set; } = RgbColor.PlayStationBlue;

    /// <summary>
    /// Advances animation state by <paramref name="deltaSeconds"/> and returns the computed RGB lightbar color.
    /// </summary>
    public RgbColor Step(
        LightingSettings settings,
        double deltaSeconds,
        int batteryPercent,
        BatteryChargingState chargingState)
    {
        double dt = Math.Clamp(deltaSeconds, 0.0, 0.25);
        double brightness = Math.Clamp(settings.Brightness / 100.0, 0.0, 1.0);
        double saturation = Math.Clamp(settings.Saturation / 100.0, 0.0, 1.0);
        double speed = Math.Clamp(settings.CycleSpeed, 0.01, 2.5);

        switch (settings.Mode)
        {
            case LedMode.RainbowCycle:
                if (!IsPaused)
                {
                    _currentHue = (_currentHue + speed * 360.0 * dt) % 360.0;
                    if (_currentHue < 0.0) _currentHue += 360.0;
                }
                LastComputedColor = ColorMath.HsvToRgb(_currentHue, saturation, brightness);
                return LastComputedColor;

            case LedMode.Static:
            {
                var baseColor = new RgbColor(settings.StaticRed, settings.StaticGreen, settings.StaticBlue);
                LastComputedColor = ColorMath.ScaleBrightness(baseColor, brightness);
                return LastComputedColor;
            }

            case LedMode.Breathing:
            {
                if (!IsPaused)
                {
                    _breathPhase = (_breathPhase + speed * dt) % 1.0;
                }
                double env = ColorMath.BreathingEnvelope(_breathPhase, minFloor: 0.06);
                var baseColor = new RgbColor(settings.StaticRed, settings.StaticGreen, settings.StaticBlue);
                LastComputedColor = ColorMath.ScaleBrightness(baseColor, brightness * env);
                return LastComputedColor;
            }

            case LedMode.BatteryIndicator:
            {
                double effectiveBrightness = brightness;
                if (chargingState == BatteryChargingState.Charging && !IsPaused)
                {
                    // Gentle breathing pulse while actively charging
                    _breathPhase = (_breathPhase + 0.35 * dt) % 1.0;
                    effectiveBrightness *= ColorMath.BreathingEnvelope(_breathPhase, minFloor: 0.25);
                }
                LastComputedColor = ColorMath.BatteryLevelColor(batteryPercent, effectiveBrightness);
                return LastComputedColor;
            }

            case LedMode.Off:
            default:
                LastComputedColor = RgbColor.Black;
                return LastComputedColor;
        }
    }

    public bool RequiresContinuousAnimation(LightingSettings settings, BatteryChargingState chargingState)
    {
        if (IsPaused)
            return false;

        return settings.Mode switch
        {
            LedMode.RainbowCycle => true,
            LedMode.Breathing => true,
            LedMode.BatteryIndicator => chargingState == BatteryChargingState.Charging,
            _ => false
        };
    }

    public void ResetPhase(double initialHue = 0.0)
    {
        _currentHue = ((initialHue % 360.0) + 360.0) % 360.0;
        _breathPhase = 0.0;
    }
}
