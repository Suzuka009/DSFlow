using DualSenseFlow.Core.Remapping;

namespace DualSenseFlow.Core.Models;

public enum VirtualControllerMode
{
    Off = 0,
    Xbox360 = 1,
    DualShock4 = 2
}

public enum GyroOutputMode
{
    Off = 0,
    Mouse = 1,
    RightStick = 2
}

public enum GyroActivationMode
{
    AlwaysOn = 0,
    HoldL2 = 1,
    HoldL1 = 2,
    TouchpadTouch = 3
}

public sealed class HapticsSettings
{
    /// <summary>Master rumble / haptics intensity multiplier (0..100%).</summary>
    public double MasterIntensityPercent { get; set; } = 100.0;

    /// <summary>Hardware vibration attenuation (0 = strongest, 7 = softest).</summary>
    public int RumbleAttenuation { get; set; } = 0;

    /// <summary>Hardware adaptive trigger motor attenuation (0 = strongest, 7 = softest).</summary>
    public int TriggerAttenuation { get; set; } = 0;

    /// <summary>Use DualSense improved full-scale rumble flag on firmware >= 0224.</summary>
    public bool UseImprovedRumble { get; set; } = true;

    /// <summary>Forward ViGEm virtual controller game rumble back to DualSense motors.</summary>
    public bool ForwardEmulatedRumble { get; set; } = true;

    public HapticsSettings Clone() => new()
    {
        MasterIntensityPercent = MasterIntensityPercent,
        RumbleAttenuation = RumbleAttenuation,
        TriggerAttenuation = TriggerAttenuation,
        UseImprovedRumble = UseImprovedRumble,
        ForwardEmulatedRumble = ForwardEmulatedRumble
    };
}

public sealed class StickDeadzoneSettings
{
    /// <summary>Left stick radial deadzone (0.0 .. 0.50, default 0.08 = 8%).</summary>
    public double LeftDeadzone { get; set; } = 0.08;

    /// <summary>Right stick radial deadzone (0.0 .. 0.50, default 0.08 = 8%).</summary>
    public double RightDeadzone { get; set; } = 0.08;

    /// <summary>Left stick anti-deadzone / outer limit (default 1.0).</summary>
    public double LeftOuterThreshold { get; set; } = 0.98;

    /// <summary>Right stick outer limit (default 1.0).</summary>
    public double RightOuterThreshold { get; set; } = 0.98;

    public StickDeadzoneSettings Clone() => new()
    {
        LeftDeadzone = LeftDeadzone,
        RightDeadzone = RightDeadzone,
        LeftOuterThreshold = LeftOuterThreshold,
        RightOuterThreshold = RightOuterThreshold
    };
}

public sealed class TouchpadSettings
{
    public bool EnableTouchpadMouse { get; set; } = false;
    public double Sensitivity { get; set; } = 1.0;
    public bool TapToClick { get; set; } = true;
    public bool TwoFingerTapRightClick { get; set; } = true;
    public bool RightSideClickRightButton { get; set; } = true;
    public bool TwoFingerScroll { get; set; } = true;
    public double ScrollSensitivity { get; set; } = 1.0;
    public bool InvertScroll { get; set; } = false;

    public TouchpadSettings Clone() => new()
    {
        EnableTouchpadMouse = EnableTouchpadMouse,
        Sensitivity = Sensitivity,
        TapToClick = TapToClick,
        TwoFingerTapRightClick = TwoFingerTapRightClick,
        RightSideClickRightButton = RightSideClickRightButton,
        TwoFingerScroll = TwoFingerScroll,
        ScrollSensitivity = ScrollSensitivity,
        InvertScroll = InvertScroll
    };
}

public sealed class GyroSettings
{
    public GyroOutputMode OutputMode { get; set; } = GyroOutputMode.Off;
    public GyroActivationMode ActivationMode { get; set; } = GyroActivationMode.HoldL2;
    public double SensitivityX { get; set; } = 1.0;
    public double SensitivityY { get; set; } = 1.0;
    public double DeadzoneDps { get; set; } = 2.0;
    public bool InvertX { get; set; } = false;
    public bool InvertY { get; set; } = false;
    /// <summary>L2 analog threshold (0..255) for HoldL2 activation.</summary>
    public int L2ActivationThreshold { get; set; } = 40;

    public GyroSettings Clone() => new()
    {
        OutputMode = OutputMode,
        ActivationMode = ActivationMode,
        SensitivityX = SensitivityX,
        SensitivityY = SensitivityY,
        DeadzoneDps = DeadzoneDps,
        InvertX = InvertX,
        InvertY = InvertY,
        L2ActivationThreshold = L2ActivationThreshold
    };
}

/// <summary>
/// Complete JSON-serializable controller configuration profile.
/// </summary>
public sealed class ControllerProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Default (Rainbow Flow)";
    public string Description { get; set; } = "Continuous smooth RGB lightbar cycling with balanced defaults.";
    public bool IsBuiltIn { get; set; }

    public LightingSettings Lighting { get; set; } = new();
    public TriggerConfig LeftTrigger { get; set; } = new();
    public TriggerConfig RightTrigger { get; set; } = new();
    public HapticsSettings Haptics { get; set; } = new();
    public StickDeadzoneSettings Sticks { get; set; } = new();
    public VirtualControllerMode EmulationMode { get; set; } = VirtualControllerMode.Xbox360;
    public EmulationTargetMode EmulationTarget { get; set; } = EmulationTargetMode.Xbox360;
    public TouchpadSettings Touchpad { get; set; } = new();
    public GyroSettings Gyro { get; set; } = new();
    public RemapperProfileConfig Remapper { get; set; } = new();

    public ControllerProfile Clone(string? newName = null, bool clearBuiltIn = false) => new()
    {
        Id = newName is null ? Id : Guid.NewGuid().ToString("N"),
        Name = newName ?? Name,
        Description = Description,
        IsBuiltIn = clearBuiltIn ? false : IsBuiltIn,
        Lighting = Lighting.Clone(),
        LeftTrigger = LeftTrigger.Clone(),
        RightTrigger = RightTrigger.Clone(),
        Haptics = Haptics.Clone(),
        Sticks = Sticks.Clone(),
        EmulationMode = EmulationMode,
        EmulationTarget = EmulationTarget,
        Touchpad = Touchpad.Clone(),
        Gyro = Gyro.Clone(),
        Remapper = (Remapper ?? new RemapperProfileConfig()).Clone()
    };
}
