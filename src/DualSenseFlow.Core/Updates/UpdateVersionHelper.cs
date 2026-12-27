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
    public const string TempUpdateFolderName = "DSFlow_Update";
    public const string ApplyScriptFileName = "apply_update.ps1";

    public static string LatestReleaseApiUrl =>
        $"https://api.github.com/repos/{DefaultRepositoryOwner}/{DefaultRepositoryName}/releases/latest";

    /// <summary>
    /// Returns %TEMP%\DSFlow_Update (never inside the user's DSFlow.exe directory).
    /// </summary>
    public static string GetTempUpdateDirectory(string tempRoot) =>
        Path.Combine(tempRoot, TempUpdateFolderName);

    /// <summary>
    /// Returns %TEMP%\DSFlow_Update\DSFlow.exe.
    /// </summary>
    public static string GetStagedExePath(string tempRoot) =>
        Path.Combine(GetTempUpdateDirectory(tempRoot), ExpectedExecutableAssetName);

    /// <summary>
    /// Returns %TEMP%\DSFlow_Update\apply_update.ps1.
    /// </summary>
    public static string GetApplyScriptPath(string tempRoot) =>
        Path.Combine(GetTempUpdateDirectory(tempRoot), ApplyScriptFileName);

    /// <summary>
    /// Builds the hidden PowerShell helper script that waits for all DSFlow PIDs and file locks
    /// to release, sets the old executable aside (restored if the swap fails, deleted once it succeeds),
    /// moves the verified staged executable into TargetExePath (preserving exact folder/filename,
    /// spaces, and Unicode/Arabic paths), relaunches it, and deletes %TEMP%\DSFlow_Update completely.
    /// </summary>
    public static string BuildPowerShellUpdateScript() =>
        """
        param(
            [Parameter(Mandatory = $true)][string]$TargetExePath,
            [Parameter(Mandatory = $true)][string]$StagedExePath,
            [Parameter(Mandatory = $true)][string]$TempDir,
            [string]$WaitPids = "",
            [string]$RelaunchArgs = ""
        )

        $ErrorActionPreference = 'SilentlyContinue'

        # 1. Wait cleanly for all known DSFlow PIDs (daemon + --ui) to exit (up to 20s)
        $pidList = @()
        if (-not [string]::IsNullOrWhiteSpace($WaitPids)) {
            $pidList = $WaitPids -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^\d+$' } | ForEach-Object { [int]$_ }
        }

        $deadline = (Get-Date).AddSeconds(20)
        while ((Get-Date) -lt $deadline) {
            $stillRunning = $false
            foreach ($id in $pidList) {
                if (Get-Process -Id $id -ErrorAction SilentlyContinue) {
                    $stillRunning = $true
                    break
                }
            }
            if (-not $stillRunning) {
                $matching = Get-Process | Where-Object {
                    try { $_.MainModule.FileName -eq $TargetExePath } catch { $false }
                }
                if (-not $matching) { break }
            }
            Start-Sleep -Milliseconds 250
        }

        # 2. Wait until the Windows file lock on TargetExePath is completely released
        $lockDeadline = (Get-Date).AddSeconds(15)
        while ((Test-Path -LiteralPath $TargetExePath) -and ((Get-Date) -lt $lockDeadline)) {
            try {
                $stream = [System.IO.File]::Open($TargetExePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
                $stream.Close()
                $stream.Dispose()
                break
            } catch {
                Start-Sleep -Milliseconds 250
            }
        }

        # 3. Swap the new binary into the exact path. The old one is kept aside until the move
        #    succeeds, so a failed move never leaves the user without an executable.
        $installed = $false
        if (Test-Path -LiteralPath $StagedExePath) {
            $backupPath = "$TargetExePath.previous"
            for ($attempt = 1; $attempt -le 20; $attempt++) {
                try {
                    if (Test-Path -LiteralPath $TargetExePath) {
                        Move-Item -LiteralPath $TargetExePath -Destination $backupPath -Force -ErrorAction Stop
                    }
                    Move-Item -LiteralPath $StagedExePath -Destination $TargetExePath -Force -ErrorAction Stop
                    $installed = $true
                    break
                } catch {
                    if ((Test-Path -LiteralPath $backupPath) -and -not (Test-Path -LiteralPath $TargetExePath)) {
                        Move-Item -LiteralPath $backupPath -Destination $TargetExePath -Force
                    }
                    Start-Sleep -Milliseconds 300
                }
            }
            if ($installed -and (Test-Path -LiteralPath $backupPath)) {
                Remove-Item -LiteralPath $backupPath -Force
            }
        }

        # 4. Relaunch updated executable from its exact original path
        if (Test-Path -LiteralPath $TargetExePath) {
            $workDir = [System.IO.Path]::GetDirectoryName($TargetExePath)
            # ProcessStartInfo, because Start-Process treats [ ] in a folder name as wildcards
            $startInfo = New-Object System.Diagnostics.ProcessStartInfo
            $startInfo.FileName = $TargetExePath
            $startInfo.WorkingDirectory = $workDir
            $startInfo.Arguments = $RelaunchArgs
            [void][System.Diagnostics.Process]::Start($startInfo)
        }

        # 5. Clean up %TEMP%\DSFlow_Update\ completely (including this script itself)
        Start-Sleep -Milliseconds 300
        # A failed install keeps the downloaded file for a retry
        if ($installed -and (Test-Path -LiteralPath $TempDir)) {
            Remove-Item -LiteralPath $TempDir -Recurse -Force -ErrorAction SilentlyContinue
        }
        """;

    /// <summary>
    /// Parses a version string such as "v1.3.0", "1.3.0", "1.3.0.0", "v1.3.0-beta.1",
    /// or prefixed tags like "setup-v3.2.1" into a normalized 3-part <see cref="Version"/> (Major.Minor.Build).
    /// </summary>
    public static bool TryParseSemVer(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string cleaned = raw.Trim();

        // Handle prefixed tags like "setup-v3.2.1" or "release_v1.5.0" without accepting "v-1.0.0"
        int sepIdx = cleaned.IndexOfAny(['-', '_', '/']);
        if (sepIdx >= 2 &&
            cleaned.Length > sepIdx + 2 &&
            char.ToLowerInvariant(cleaned[sepIdx + 1]) == 'v' &&
            char.IsDigit(cleaned[sepIdx + 2]) &&
            cleaned[..sepIdx].All(char.IsLetter))
        {
            cleaned = cleaned[(sepIdx + 2)..];
        }
        else if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[1..];
        }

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
