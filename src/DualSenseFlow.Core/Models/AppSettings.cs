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
    WarmAmber = 3
}

/// <summary>
/// Application-wide persistent preferences stored in %LocalAppData%\DSFlow\settings.json.
/// </summary>
public sealed class AppSettings
{
    public string ActiveProfileId { get; set; } = "default-rainbow";
    public AppThemeId Theme { get; set; } = AppThemeId.StealthOled;
    public AppAccentId Accent { get; set; } = AppAccentId.MonochromeSilver;
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool AutoApplyProfileOnConnect { get; set; } = true;
    public bool ResetControllerOnExit { get; set; } = true;
    public bool EnableLowBatteryNotifications { get; set; } = true;
    public int LowBatteryThresholdPercent { get; set; } = 20;
    public bool ShowTrayBalloonOnConnect { get; set; } = false;
    public bool AutoCheckUpdatesOnStartup { get; set; } = true;
}
