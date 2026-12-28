namespace DualSenseFlow.Core.Models;

public enum AppThemeId
{
    StealthOled = 0,
    ObsidianSlate = 1,
    BrushedGraphite = 2,
    PorcelainLight = 3
}

public enum AppAccentId
{
    MonochromeSilver = 0,
    IceBlue = 1,
    MutedEmerald = 2,
    WarmAmber = 3,
    Custom = 4
}

public enum OverlayCornerPosition
{
    TopRight = 0,
    TopLeft = 1,
    BottomRight = 2,
    BottomLeft = 3
}

public sealed class ColorSwatchItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Custom Color";
    public string Hex { get; set; } = "#0070FF";

    public ColorSwatchItem Clone() => new() { Id = Id, Name = Name, Hex = Hex };

    public static List<ColorSwatchItem> CreateDefaults() =>
    [
        new() { Id = "ps-blue", Name = "PlayStation Blue", Hex = "#0070FF" },
        new() { Id = "cyber-magenta", Name = "Cyber Magenta", Hex = "#FF18A8" },
        new() { Id = "emerald", Name = "Emerald", Hex = "#00E676" },
        new() { Id = "sunset-amber", Name = "Sunset Amber", Hex = "#FF6E00" },
        new() { Id = "crimson-red", Name = "Crimson Red", Hex = "#FF1C30" },
        new() { Id = "ultraviolet", Name = "Ultraviolet", Hex = "#9B59FF" },
        new() { Id = "electric-cyan", Name = "Electric Cyan", Hex = "#00E5FF" },
        new() { Id = "pure-white", Name = "Pure White", Hex = "#FFFFFF" }
    ];
    public static List<ColorSwatchItem> CreateDefaultAccents() =>
    [
        new() { Id = "accent-silver", Name = "Monochrome Silver", Hex = "#DCE1EA" },
        new() { Id = "accent-ice", Name = "Ice Blue", Hex = "#7AA8E8" },
        new() { Id = "accent-emerald", Name = "Muted Emerald", Hex = "#5CC491" },
        new() { Id = "accent-amber", Name = "Warm Amber", Hex = "#E0A458" }
    ];
}

/// <summary>
/// Application-wide persistent preferences stored in %LocalAppData%\DSFlow\settings.json.
/// </summary>
public sealed class AppSettings
{
    public string ActiveProfileId { get; set; } = "default-rainbow";
    public AppThemeId Theme { get; set; } = AppThemeId.StealthOled;
    public AppAccentId Accent { get; set; } = AppAccentId.MonochromeSilver;
    public string CustomAccentHex { get; set; } = "#7AA8E8";
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTray { get; set; } = false;
    public bool CloseToTray { get; set; } = true;
    public bool AutoApplyProfileOnConnect { get; set; } = true;
    public bool ResetControllerOnExit { get; set; } = true;

    // Battery notifications & Fullscreen Overlay Toast
    public bool EnableLowBatteryNotifications { get; set; } = true;
    public int LowBatteryThresholdPercent { get; set; } = 20;
    public int CriticalBatteryThresholdPercent { get; set; } = 10;
    public bool NotifyOnFullCharge { get; set; } = true;
    public bool EnableFullscreenOverlayToast { get; set; } = true;
    public OverlayCornerPosition OverlayPosition { get; set; } = OverlayCornerPosition.TopRight;
    public bool ShowTrayBalloonOnConnect { get; set; } = false;

    // Auto-Updater, Multi-Controller & Customization
    public bool AutoCheckUpdatesOnStartup { get; set; } = true;
    public bool AutoSelectEmulationTarget { get; set; } = true;
    public bool AutoCombineJoyConPair { get; set; } = true;
    public List<ColorSwatchItem> CustomColorSwatches { get; set; } = ColorSwatchItem.CreateDefaults();
    public List<ColorSwatchItem> CustomAccentSwatches { get; set; } = ColorSwatchItem.CreateDefaultAccents();

    // Controller-to-Keyboard/Mouse Remapper (NovaDock integration)
    public bool RemappingEnabled { get; set; } = false;
    public bool ToggleRemappingComboEnabled { get; set; } = true;
    public double RemapTriggerThreshold { get; set; } = 0.50;
    public int RemapTurboRateHz { get; set; } = 12;
}
