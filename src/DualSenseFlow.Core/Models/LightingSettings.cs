using DualSenseFlow.Core.Hid;

namespace DualSenseFlow.Core.Models;

public enum LedMode
{
    RainbowCycle = 0,     // Default active mode: continuous 0..360° HSV wheel
    Static = 1,
    Breathing = 2,
    BatteryIndicator = 3,
    Off = 4
}

public enum PlayerLedPreset
{
    Off = 0,
    Player1 = 1,
    Player2 = 2,
    Player3 = 3,
    Player4 = 4,
    All = 5,
    Custom = 6
}

public sealed class LightingSettings
{
    /// <summary>
    /// Continuous RGB Rainbow Cycle is the default active LED mode on launch and connect.
    /// </summary>
    public LedMode Mode { get; set; } = LedMode.RainbowCycle;

    /// <summary>
    /// Cycles per second for Rainbow Cycle / Breathing (0.02 = very slow ambient, 1.5 = fast RGB flow).
    /// </summary>
    public double CycleSpeed { get; set; } = 0.18;

    /// <summary>
    /// Brightness percentage 0..100.
    /// </summary>
    public double Brightness { get; set; } = 90.0;

    /// <summary>
    /// Saturation percentage 0..100 for HSV Rainbow Cycle.
    /// </summary>
    public double Saturation { get; set; } = 100.0;

    // Static / Breathing base color
    public byte StaticRed { get; set; } = 0;
    public byte StaticGreen { get; set; } = 120;
    public byte StaticBlue { get; set; } = 255;

    // 5 White Player LEDs under the touchpad
    public PlayerLedPreset PlayerLedPreset { get; set; } = PlayerLedPreset.Player1;
    public byte CustomPlayerLedMask { get; set; } = DualSenseConstants.PlayerLedMask1;
    public LedBrightnessLevel PlayerLedBrightness { get; set; } = LedBrightnessLevel.High;
    public bool PlayerLedsInstant { get; set; } = true;

    // Mic Mute button amber LED
    public MuteLedMode MuteLedMode { get; set; } = MuteLedMode.Off;

    public byte ResolvePlayerLedMask() => PlayerLedPreset switch
    {
        PlayerLedPreset.Off => DualSenseConstants.PlayerLedMaskOff,
        PlayerLedPreset.Player1 => DualSenseConstants.PlayerLedMask1,
        PlayerLedPreset.Player2 => DualSenseConstants.PlayerLedMask2,
        PlayerLedPreset.Player3 => DualSenseConstants.PlayerLedMask3,
        PlayerLedPreset.Player4 => DualSenseConstants.PlayerLedMask4,
        PlayerLedPreset.All => DualSenseConstants.PlayerLedMaskAll,
        PlayerLedPreset.Custom => (byte)(CustomPlayerLedMask & 0x1F),
        _ => DualSenseConstants.PlayerLedMask1
    };

    public LightingSettings Clone() => new()
    {
        Mode = Mode,
        CycleSpeed = CycleSpeed,
        Brightness = Brightness,
        Saturation = Saturation,
        StaticRed = StaticRed,
        StaticGreen = StaticGreen,
        StaticBlue = StaticBlue,
        PlayerLedPreset = PlayerLedPreset,
        CustomPlayerLedMask = CustomPlayerLedMask,
        PlayerLedBrightness = PlayerLedBrightness,
        PlayerLedsInstant = PlayerLedsInstant,
        MuteLedMode = MuteLedMode
    };
}
