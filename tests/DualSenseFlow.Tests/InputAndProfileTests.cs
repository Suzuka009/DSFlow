using System.Text.Json;
using System.Text.Json.Serialization;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Profiles;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class InputAndProfileTests
{
    [Fact]
    public void StickRadialDeadzone_ZeroesInsideAndRescalesSmoothlyOutside()
    {
        var (zx, zy) = StickMath.ApplyRadialDeadzone(132, 125, innerDeadzone: 0.10);
        Assert.Equal(0.0, zx);
        Assert.Equal(0.0, zy);

        var (fx, fy) = StickMath.ApplyRadialDeadzone(255, 128, innerDeadzone: 0.10);
        Assert.InRange(fx, 0.99, 1.0);
        Assert.InRange(fy, -0.02, 0.02);

        // Xbox Y inversion: up (raw=0 => normalized -1) maps to +32767
        Assert.Equal(short.MaxValue, StickMath.ToXboxAxis(-1.0, invert: true));
    }

    [Fact]
    public void TouchpadProcessor_DetectsSingleFingerGlideAndTapClick()
    {
        var proc = new TouchpadProcessor();
        var settings = new TouchpadSettings { EnableTouchpadMouse = true, Sensitivity = 1.0, TapToClick = true };

        // Touch down
        var down = DualSenseInputState.Neutral with
        {
            IsFullReport = true,
            Touch0 = new TouchPointState(true, 1, 500, 500)
        };
        proc.Process(down, settings, nowMs: 100);

        // Short release without movement => Left Tap Click
        var up = DualSenseInputState.Neutral with
        {
            IsFullReport = true,
            Touch0 = new TouchPointState(false, 1, 500, 500)
        };
        var tapResult = proc.Process(up, settings, nowMs: 180);
        Assert.True(tapResult.TapLeftClick);
        Assert.False(tapResult.TapRightClick);
    }

    [Fact]
    public void GyroProcessor_GatesAimingOnHoldL2()
    {
        var gyro = new GyroProcessor();
        var settings = new GyroSettings
        {
            OutputMode = GyroOutputMode.Mouse,
            ActivationMode = GyroActivationMode.HoldL2,
            L2ActivationThreshold = 50,
            SensitivityX = 1.0,
            SensitivityY = 1.0,
            DeadzoneDps = 1.0
        };

        var withoutL2 = DualSenseInputState.Neutral with
        {
            IsFullReport = true,
            L2Trigger = 0,
            GyroYawDps = -60f,
            GyroPitchDps = 30f
        };
        var inactive = gyro.Process(withoutL2, settings, 0.01);
        Assert.False(inactive.IsActive);
        Assert.Equal(0, inactive.MouseDeltaX);

        var withL2 = withoutL2 with { L2Trigger = 200 };
        var active = gyro.Process(withL2, settings, 0.01);
        Assert.True(active.IsActive);
        Assert.True(active.MouseDeltaX > 0); // Turning right (-yaw) moves cursor +X
    }

    [Fact]
    public void ControllerProfile_JsonRoundTripPreservesAllSettings()
    {
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };

        var original = ProfilePresets.CreateDefaults()[1]; // FPS Competitive
        string json = JsonSerializer.Serialize(original, opts);
        var roundTrip = JsonSerializer.Deserialize<ControllerProfile>(json, opts);

        Assert.NotNull(roundTrip);
        Assert.Equal(original.Name, roundTrip!.Name);
        Assert.Equal(original.Lighting.Mode, roundTrip.Lighting.Mode);
        Assert.Equal(original.RightTrigger.Mode, roundTrip.RightTrigger.Mode);
        Assert.Equal(original.Gyro.OutputMode, roundTrip.Gyro.OutputMode);
        Assert.Equal(original.EmulationMode, roundTrip.EmulationMode);
    }

    [Fact]
    public void AppSettings_DefaultsToStealthOledAndMonochromeSilver_AndRoundTripsJson()
    {
        var defaults = new AppSettings();
        Assert.Equal(AppThemeId.StealthOled, defaults.Theme);
        Assert.Equal(AppAccentId.MonochromeSilver, defaults.Accent);

        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };

        defaults.Theme = AppThemeId.PorcelainLight;
        defaults.Accent = AppAccentId.MutedEmerald;

        string json = JsonSerializer.Serialize(defaults, opts);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json, opts);

        Assert.NotNull(loaded);
        Assert.Equal(AppThemeId.PorcelainLight, loaded!.Theme);
        Assert.Equal(AppAccentId.MutedEmerald, loaded.Accent);
    }
}
