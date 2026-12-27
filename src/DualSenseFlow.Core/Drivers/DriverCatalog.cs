using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Updates;

namespace DualSenseFlow.Core.Drivers;

public sealed record DriverDescriptor(
    string Id,
    string Name,
    string Version,
    string Description,
    string InstallerUrl,
    string SilentArgs,
    string ServiceName,
    bool IsRequiredForEmulation,
    ControllerFamily[] SupportedFamilies,
    string GitHubRepo = "",
    string ReleasesPageUrl = "");

public sealed record DriverStatusDto(
    string Id,
    string Name,
    string InstalledVersion,
    string LatestVersion,
    string Description,
    bool IsInstalled,
    bool HasUpdate,
    bool IsInstalling,
    double ProgressPercent,
    bool IsRequiredForEmulation,
    string StatusMessage,
    string ReleasesPageUrl = "");

/// <summary>
/// Registry of Windows controller &amp; virtual bus drivers managed by DSFlow's Smart Driver Manager.
/// </summary>
public static class DriverCatalog
{
    public const string ViGEmBusId = "vigembus";
    public const string HidHideId = "hidhide";
    public const string BthPs3Id = "bthps3";

    public static IReadOnlyList<DriverDescriptor> AllDrivers { get; } =
    [
        new(
            Id: ViGEmBusId,
            Name: "ViGEmBus Virtual Gamepad Driver",
            Version: "1.22.0",
            Description: "Required for Xbox 360 / DualShock 4 virtual controller emulation across PlayStation, Xbox, and Nintendo Switch controllers.",
            InstallerUrl: "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe",
            SilentArgs: "/qn /norestart",
            ServiceName: "ViGEmBus",
            IsRequiredForEmulation: true,
            SupportedFamilies: [ControllerFamily.PlayStation, ControllerFamily.Xbox, ControllerFamily.NintendoSwitch],
            GitHubRepo: "nefarius/ViGEmBus",
            ReleasesPageUrl: "https://github.com/nefarius/ViGEmBus/releases/latest"),

        new(
            Id: HidHideId,
            Name: "HidHide Anti-Double-Input Driver",
            Version: "1.5.230",
            Description: "Optional kernel filter driver that hides physical controllers from games while emulated, eliminating double-input conflicts.",
            InstallerUrl: "https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe",
            SilentArgs: "/exenoui /qn /norestart",
            ServiceName: "HidHide",
            IsRequiredForEmulation: false,
            SupportedFamilies: [ControllerFamily.PlayStation, ControllerFamily.NintendoSwitch],
            GitHubRepo: "nefarius/HidHide",
            ReleasesPageUrl: "https://github.com/nefarius/HidHide/releases/latest"),

        new(
            Id: BthPs3Id,
            Name: "BthPS3 / Legacy PlayStation Bluetooth Driver",
            Version: "3.2.1",
            Description: "Enables native wireless Bluetooth pairing and input for Sony PS3 DualShock 3 controllers on Windows 10/11.",
            InstallerUrl: "https://github.com/nefarius/BthPS3/releases/download/setup-v3.2.1/Nefarius_BthPS3_Drivers_x64_arm64_v3.2.1.msi",
            SilentArgs: "/qn /norestart",
            ServiceName: "BthPS3",
            IsRequiredForEmulation: false,
            SupportedFamilies: [ControllerFamily.PlayStation],
            GitHubRepo: "nefarius/BthPS3",
            ReleasesPageUrl: "https://github.com/nefarius/BthPS3/releases/latest")
    ];

    public static DriverDescriptor? FindById(string id) =>
        AllDrivers.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

    public static string GetLatestReleaseApiUrl(DriverDescriptor descriptor) =>
        string.IsNullOrWhiteSpace(descriptor.GitHubRepo)
            ? string.Empty
            : $"https://api.github.com/repos/{descriptor.GitHubRepo}/releases/latest";

    /// <summary>
    /// Selects the best Windows x64 installer asset (.exe or .msi) from a GitHub Releases asset list.
    /// Prefers x64 / multi-arch installers and ignores archives, symbols, and checksum files.
    /// </summary>
    public static ReleaseAssetInfo? SelectInstallerAsset(IEnumerable<ReleaseAssetInfo>? assets)
    {
        if (assets is null)
            return null;

        var candidates = assets
            .Where(a =>
                !string.IsNullOrWhiteSpace(a.Name) &&
                !string.IsNullOrWhiteSpace(a.DownloadUrl) &&
                (a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                 a.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (candidates.Count == 0)
            return null;

        return candidates
            .OrderByDescending(ScoreInstallerAsset)
            .First();
    }

    private static int ScoreInstallerAsset(ReleaseAssetInfo asset)
    {
        string name = asset.Name;
        int score = 0;

        bool hasX64 = name.Contains("x64", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("amd64", StringComparison.OrdinalIgnoreCase);
        bool hasArm64Only = name.Contains("arm64", StringComparison.OrdinalIgnoreCase) && !hasX64;
        bool hasX86Only = (name.Contains("x86", StringComparison.OrdinalIgnoreCase) ||
                           name.Contains("win32", StringComparison.OrdinalIgnoreCase)) && !hasX64;

        if (hasX64) score += 100;
        if (hasArm64Only) score -= 80;
        if (hasX86Only) score -= 40;
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) score += 10;
        else if (name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)) score += 8;

        return score;
    }

    /// <summary>
    /// Validates that a downloaded driver installer has a genuine Windows PE ("MZ") or MSI (OLE Compound)
    /// header and meets a safe minimum file size.
    /// </summary>
    public static bool IsValidInstallerBinary(string fileName, ReadOnlySpan<byte> headerBytes, long totalFileBytes)
    {
        if (totalFileBytes < 65536 || headerBytes.Length < 4)
            return false;

        if (fileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            return headerBytes[0] == 0xD0 &&
                   headerBytes[1] == 0xCF &&
                   headerBytes[2] == 0x11 &&
                   headerBytes[3] == 0xE0;
        }

        if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return headerBytes[0] == (byte)'M' && headerBytes[1] == (byte)'Z';
        }

        return false;
    }
}
