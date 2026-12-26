using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Profiles;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class RgbAndColorMathTests
{
    [Fact]
    public void DefaultSettingsAndProfile_UseContinuousRainbowCycle()
    {
        var lighting = new LightingSettings();
        Assert.Equal(LedMode.RainbowCycle, lighting.Mode);

        var defaults = ProfilePresets.CreateDefaults();
        var primary = defaults.First(p => p.Id == ProfilePresets.DefaultProfileId);
        Assert.Equal(LedMode.RainbowCycle, primary.Lighting.Mode);
    }

    [Fact]
    public void HsvToRgb_IsSeamlessAcross0And360Boundary()
    {
        var justBefore360 = ColorMath.HsvToRgb(359.5, 1.0, 1.0);
        var exact0 = ColorMath.HsvToRgb(0.0, 1.0, 1.0);
        var justAfter0 = ColorMath.HsvToRgb(0.5, 1.0, 1.0);

        Assert.InRange(Math.Abs(justBefore360.R - exact0.R), 0, 3);
        Assert.InRange(Math.Abs(justBefore360.G - exact0.G), 0, 3);
        Assert.InRange(Math.Abs(justBefore360.B - exact0.B), 0, 3);

        Assert.InRange(Math.Abs(justAfter0.R - exact0.R), 0, 3);
        Assert.InRange(Math.Abs(justAfter0.G - exact0.G), 0, 3);
        Assert.InRange(Math.Abs(justAfter0.B - exact0.B), 0, 3);
    }

    [Fact]
    public void RgbEngine_RainbowCycleAdvancesSmoothlyAndRespectsPause()
    {
        var engine = new RgbEngine();
        var settings = new LightingSettings
        {
            Mode = LedMode.RainbowCycle,
            CycleSpeed = 0.5, // 180 deg/sec
            Brightness = 100,
            Saturation = 100
        };

        var c1 = engine.Step(settings, 0.1, 80, BatteryChargingState.Discharging);
        double hueAfterFirst = engine.CurrentHue;
        Assert.InRange(hueAfterFirst, 17.5, 18.5);

        engine.IsPaused = true;
        var cPaused = engine.Step(settings, 0.2, 80, BatteryChargingState.Discharging);
        Assert.Equal(hueAfterFirst, engine.CurrentHue);
        Assert.Equal(c1, cPaused);
    }

    [Fact]
    public void BatteryIndicatorColor_TransitionsFromRedToGreen()
    {
        var low = ColorMath.BatteryLevelColor(0, 1.0);
        var high = ColorMath.BatteryLevelColor(100, 1.0);

        Assert.True(low.R > 200 && low.G < 20);
        Assert.True(high.G > 200 && high.R < 50);
    }
}
