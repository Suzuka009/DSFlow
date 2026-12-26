using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Packs;

public sealed record ControllerPackDescriptor(
    string Id,
    string Name,
    ControllerFamily Family,
    string Version,
    string SizeLabel,
    long EstimatedSizeBytes,
    string Description,
    string DownloadUrl,
    string[] IncludedModels);

public sealed record ControllerPackStatusDto(
    string Id,
    string Name,
    ControllerFamily Family,
    string LatestVersion,
    string InstalledVersion,
    string SizeLabel,
    string Description,
    bool IsInstalled,
    bool HasUpdate,
    bool IsDownloading,
    double DownloadProgressPercent,
    string StatusMessage);

/// <summary>
/// Catalog of on-demand downloadable Controller Packs (1:1 vector assets, icons, presets)
/// keeping the base DSFlow.exe lightweight while caching packs in %LocalAppData%\DSFlow\Packs\.
/// </summary>
public static class ControllerPackCatalog
{
    public const string PacksFolderName = "Packs";

    public static IReadOnlyList<ControllerPackDescriptor> AvailablePacks { get; } =
    [
        new(
            Id: "playstation-pack",
            Name: "PlayStation Pack",
            Family: ControllerFamily.PlayStation,
            Version: "1.4.0",
            SizeLabel: "1.8 MB",
            EstimatedSizeBytes: 1_850_000,
            Description: "1:1 vector assets, adaptive trigger curves, and presets for PS5 DualSense, DualSense Edge, DS4, PS3, PS2 & PS1.",
            DownloadUrl: "https://raw.githubusercontent.com/Suzuka009/DSFlow/main/packs/playstation-pack.json",
            IncludedModels: ["DualSense", "DualSense Edge", "DualShock 4", "DualShock 3", "DualShock 2", "PS1"]),

        new(
            Id: "xbox-pack",
            Name: "Xbox Controller Pack",
            Family: ControllerFamily.Xbox,
            Version: "1.4.0",
            SizeLabel: "1.2 MB",
            EstimatedSizeBytes: 1_240_000,
            Description: "1:1 vector silhouettes, Impulse Trigger curves, and XInput presets for Xbox Series X|S, Xbox One, Xbox 360 & Original Xbox.",
            DownloadUrl: "https://raw.githubusercontent.com/Suzuka009/DSFlow/main/packs/xbox-pack.json",
            IncludedModels: ["Xbox Series X|S", "Xbox One", "Xbox 360", "Original Xbox"]),

        new(
            Id: "nintendo-switch-pack",
            Name: "Nintendo Switch Pack",
            Family: ControllerFamily.NintendoSwitch,
            Version: "1.4.0",
            SizeLabel: "1.5 MB",
            EstimatedSizeBytes: 1_520_000,
            Description: "1:1 Joy-Con (L/R/Pair) & Pro Controller vector models, SPI color themes, HD Rumble profiles, and 6-axis gyro presets.",
            DownloadUrl: "https://raw.githubusercontent.com/Suzuka009/DSFlow/main/packs/nintendo-switch-pack.json",
            IncludedModels: ["Switch Pro Controller", "Joy-Con (L)", "Joy-Con (R)", "Joy-Con Dual Pair"])
    ];

    public static ControllerPackDescriptor? FindById(string id) =>
        AvailablePacks.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public static ControllerPackDescriptor? FindForFamily(ControllerFamily family) =>
        AvailablePacks.FirstOrDefault(p => p.Family == family);
}
