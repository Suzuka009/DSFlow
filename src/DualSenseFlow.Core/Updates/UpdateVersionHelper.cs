namespace DualSenseFlow.Core.Updates;

public sealed record ReleaseAssetInfo(
    string Name,
    string DownloadUrl,
    long SizeBytes);

public sealed record UpdateStatusSnapshot(
    string CurrentVersion,
    bool IsChecking,
    bool IsDownloading,
    double DownloadProgressPercent,
    bool IsUpdateAvailable,
    string LatestVersion,
    string ReleaseUrl,
    string DownloadUrl,
    string ReleaseNotesSummary,
    string StatusMessage)
{
    public static UpdateStatusSnapshot Idle(string currentVersion) => new(
        currentVersion,
        IsChecking: false,
        IsDownloading: false,
        DownloadProgressPercent: 0,
        IsUpdateAvailable: false,
        LatestVersion: currentVersion,
        ReleaseUrl: string.Empty,
        DownloadUrl: string.Empty,
        ReleaseNotesSummary: string.Empty,
        StatusMessage: "Up to date");
}

/// <summary>
/// Platform-agnostic semantic version comparison, GitHub Release asset selection,
/// and PE executable header validation for the DSFlow Auto-Updater.
/// </summary>
public static class UpdateVersionHelper
{
    public const string DefaultRepositoryOwner = "Suzuka009";
    public const string DefaultRepositoryName = "DSFlow";
    public const string ExpectedExecutableAssetName = "DSFlow.exe";

    public static string LatestReleaseApiUrl =>
        $"https://api.github.com/repos/{DefaultRepositoryOwner}/{DefaultRepositoryName}/releases/latest";

    /// <summary>
    /// Parses a version string such as "v1.3.0", "1.3.0", "1.3.0.0", or "v1.3.0-beta.1"
    /// into a normalized 3-part <see cref="Version"/> (Major.Minor.Build).
    /// </summary>
    public static bool TryParseSemVer(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string cleaned = raw.Trim();
        if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned[1..];

        // Strip pre-release or build metadata suffixes (-beta.1, +sha)
        int suffixIdx = cleaned.IndexOfAny(['-', '+']);
        if (suffixIdx >= 0)
            cleaned = cleaned[..suffixIdx];

        string[] parts = cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return false;

        if (!int.TryParse(parts[0], out int major) || major < 0) return false;
        if (!int.TryParse(parts[1], out int minor) || minor < 0) return false;
        int patch = 0;
        if (parts.Length >= 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
            return false;

        version = new Version(major, minor, patch);
        return true;
    }

    /// <summary>
    /// Returns true strictly when <paramref name="remoteTag"/> represents a higher semantic version
    /// than <paramref name="currentVersion"/>.
    /// </summary>
    public static bool IsNewerVersion(string? remoteTag, string? currentVersion)
    {
        if (!TryParseSemVer(remoteTag, out var remote) || !TryParseSemVer(currentVersion, out var current))
            return false;

        return remote > current;
    }

    /// <summary>
    /// Selects the exact Windows executable asset (default "DSFlow.exe") from a GitHub release asset list.
    /// Never selects .pdb, .zip, or source archives.
    /// </summary>
    public static ReleaseAssetInfo? SelectExecutableAsset(
        IEnumerable<ReleaseAssetInfo>? assets,
        string expectedAssetName = ExpectedExecutableAssetName)
    {
        if (assets is null)
            return null;

        // 1. Exact case-insensitive match for DSFlow.exe
        var exact = assets.FirstOrDefault(a =>
            string.Equals(a.Name, expectedAssetName, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(a.DownloadUrl));
        if (exact is not null)
            return exact;

        // 2. Fallback: any single .exe asset if renamed in a future release
        return assets.FirstOrDefault(a =>
            a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(a.DownloadUrl));
    }

    /// <summary>
    /// Validates that a downloaded binary begins with the Windows PE "MZ" magic header
    /// and meets a sane minimum size threshold.
    /// </summary>
    public static bool IsValidPeExecutable(ReadOnlySpan<byte> headerBytes, long totalFileBytes)
    {
        if (totalFileBytes < 65536 || headerBytes.Length < 2)
            return false;

        return headerBytes[0] == (byte)'M' && headerBytes[1] == (byte)'Z';
    }

    /// <summary>
    /// Produces a compact, clean plain-text summary of GitHub release notes for the Settings card.
    /// </summary>
    public static string SummarizeReleaseNotes(string? markdownBody, int maxLength = 340)
    {
        if (string.IsNullOrWhiteSpace(markdownBody))
            return "Performance improvements and bug fixes.";

        string compact = string.Join(
            " ",
            markdownBody
                .Replace("\r", string.Empty)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(line => !line.StartsWith("###", StringComparison.Ordinal) &&
                               !line.StartsWith("**SHA-256", StringComparison.OrdinalIgnoreCase))
                .Select(line => line.TrimStart('-', '*', ' ').Replace("**", string.Empty).Replace("``", string.Empty).Replace("`", string.Empty)));

        if (string.IsNullOrWhiteSpace(compact))
            return "New DSFlow release ready to install.";

        return compact.Length <= maxLength ? compact : compact[..(maxLength - 1)].TrimEnd() + "…";
    }
}
