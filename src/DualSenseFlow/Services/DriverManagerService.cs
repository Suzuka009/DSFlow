using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using DualSenseFlow.Core.Drivers;
using DualSenseFlow.Core.Updates;
using Microsoft.Win32;

namespace DualSenseFlow.Services;

/// <summary>
/// Smart Windows Driver Manager for ViGEmBus, HidHide, and BthPS3.
/// Detects installed kernel services via Windows Registry + ViGEm probe, downloads official
/// installers into %AppData%\DSFlow\Drivers\ with live progress, runs silent installation
/// (UAC only when required, zero manual wizard steps), and checks for driver updates.
/// </summary>
public sealed class DriverManagerService
{
    private sealed record DriverLiveOp(bool IsInstalling, double Progress, string Status, bool IsStickyMessage);

    private readonly ViGEmService _viGEm;
    private readonly string _driversDirectory;
    private readonly ConcurrentDictionary<string, DriverLiveOp> _liveOps = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _remoteVersions = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _remoteAssetUrls = new(StringComparer.OrdinalIgnoreCase);

    // Detection walks the registry, and telemetry asks ~30 times a second
    private const long DetectionCacheMs = 5000;
    private readonly ConcurrentDictionary<string, (long At, bool Installed, string Version)> _detected = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _installStartLock = new();

    public static string DefaultDriversDirectory => Path.Combine(
        ProfileStorageService.DefaultRoamingDataDirectory,
        "Drivers");

    public string DriversDirectory => _driversDirectory;

    public DriverManagerService(ViGEmService viGEm, string? overrideDriversDirectory = null)
    {
        _viGEm = viGEm;
        _driversDirectory = overrideDriversDirectory ?? DefaultDriversDirectory;
        Directory.CreateDirectory(_driversDirectory);
        _viGEm.StatusChanged += _detected.Clear;
    }

    public (int FilesDeleted, double FreedMb) ClearCachedInstallers()
    {
        int count = 0;
        long bytes = 0;
        try
        {
            if (Directory.Exists(_driversDirectory))
            {
                foreach (string file in Directory.GetFiles(_driversDirectory))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        long len = fi.Length;
                        fi.Delete();
                        count++;
                        bytes += len;
                    }
                    catch { /* skip locked files */ }
                }
            }
        }
        catch { /* ignore */ }

        return (count, Math.Round(bytes / (1024.0 * 1024.0), 2));
    }

    public List<DriverStatusDto> GetAllDriverStatuses()
    {
        var list = new List<DriverStatusDto>(DriverCatalog.AllDrivers.Count);
        foreach (var drv in DriverCatalog.AllDrivers)
        {
            var (installed, installedVer) = DetectDriver(drv);
            string latestVer = _remoteVersions.TryGetValue(drv.Id, out string? rv) ? rv : drv.Version;
            bool hasUpdate = installed &&
                             !string.IsNullOrWhiteSpace(installedVer) &&
                             UpdateVersionHelper.IsNewerVersion(latestVer, installedVer);

            _liveOps.TryGetValue(drv.Id, out var op);
            bool isInstalling = op?.IsInstalling == true;
            double progress = op?.Progress ?? 0;

            string msg;
            if (isInstalling)
            {
                msg = op!.Status;
            }
            else if (op is not null && op.IsStickyMessage && !string.IsNullOrWhiteSpace(op.Status) &&
                     (!installed || op.Status.Contains("restart", StringComparison.OrdinalIgnoreCase) || op.Status.Contains("reboot", StringComparison.OrdinalIgnoreCase)))
            {
                msg = op.Status;
            }
            else if (installed)
            {
                msg = hasUpdate
                    ? $"Update available ({installedVer} → {latestVer})"
                    : string.IsNullOrWhiteSpace(installedVer) ? "Installed and ready" : $"Installed (v{installedVer})";
            }
            else
            {
                msg = drv.IsRequiredForEmulation
                    ? "Missing — required for virtual controller emulation"
                    : "Not installed (optional)";
            }

            list.Add(new DriverStatusDto(
                Id: drv.Id,
                Name: drv.Name,
                InstalledVersion: installedVer,
                LatestVersion: latestVer,
                Description: drv.Description,
                IsInstalled: installed,
                HasUpdate: hasUpdate,
                IsInstalling: isInstalling,
                ProgressPercent: progress,
                IsRequiredForEmulation: drv.IsRequiredForEmulation,
                StatusMessage: msg,
                ReleasesPageUrl: drv.ReleasesPageUrl));
        }

        return list;
    }

    public string? GetMissingRequiredDriverId()
    {
        if (!_viGEm.IsDriverInstalled)
            return DriverCatalog.ViGEmBusId;
        return null;
    }

    /// <summary>
    /// Checks GitHub Releases for newer versions and installer asset URLs of ViGEmBus, HidHide, and BthPS3
    /// using a transient HttpClient.
    /// </summary>
    public async Task<List<DriverStatusDto>> CheckForDriverUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using var http = CreateGitHubHttpClient(TimeSpan.FromSeconds(12));

            foreach (var drv in DriverCatalog.AllDrivers)
            {
                try
                {
                    await ResolveLatestReleaseMetadataAsync(http, drv, ct).ConfigureAwait(false);
                }
                catch { /* continue checking remaining drivers */ }
            }
        }
        catch { /* offline fallback */ }
        finally
        {
            MemoryTrimHelper.CompactAndTrimWorkingSet();
        }

        // Clear any stale error banners on an explicit refresh (without touching active installs)
        foreach (var kv in _liveOps)
        {
            if (!kv.Value.IsInstalling)
                _liveOps.TryRemove(kv.Key, out _);
        }

        _viGEm.RetryDriverDetection();
        _detected.Clear();
        return GetAllDriverStatuses();
    }

    /// <summary>
    /// Downloads the official driver installer into %AppData%\DSFlow\Drivers\ with live progress
    /// and executes silent installation (UAC prompt only when required, zero manual wizard steps).
    /// Dynamically resolves the latest GitHub Release asset with automatic fallback to the catalog URL.
    /// </summary>
    public async Task<(bool Success, string Message)> DownloadAndSilentInstallAsync(string driverId, CancellationToken ct = default)
    {
        var drv = DriverCatalog.FindById(driverId);
        if (drv is null)
            return (false, $"Unknown driver: {driverId}");

        lock (_installStartLock)
        {
            if (_liveOps.TryGetValue(driverId, out var running) && running.IsInstalling)
                return (false, $"{drv.Name} is already being installed.");
            _liveOps[driverId] = new DriverLiveOp(true, 3, $"Checking latest {drv.Name} release...", false);
        }

        string cacheDir = _driversDirectory;
        string? installerPath = null;

        try
        {
            Directory.CreateDirectory(cacheDir);

            // 1. Build ordered download URL candidates: live GitHub latest asset first, catalog URL as reliable fallback
            var candidateUrls = new List<string>(2);
            if (_remoteAssetUrls.TryGetValue(drv.Id, out string? cachedAssetUrl) && !string.IsNullOrWhiteSpace(cachedAssetUrl))
            {
                candidateUrls.Add(cachedAssetUrl);
            }
            else if (!string.IsNullOrWhiteSpace(drv.GitHubRepo))
            {
                try
                {
                    using var metaHttp = CreateGitHubHttpClient(TimeSpan.FromSeconds(8));
                    string? resolved = await ResolveLatestReleaseMetadataAsync(metaHttp, drv, ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(resolved))
                        candidateUrls.Add(resolved);
                }
                catch
                {
                    // Offline or GitHub API rate-limited — fall back directly to curated release URL
                }
            }

            if (!candidateUrls.Any(u => string.Equals(u, drv.InstallerUrl, StringComparison.OrdinalIgnoreCase)))
                candidateUrls.Add(drv.InstallerUrl);

            // 2. Download installer with live progress, falling back across candidate URLs if one fails
            Exception? lastDownloadEx = null;
            using (var http = CreateGitHubHttpClient(TimeSpan.FromMinutes(3)))
            {
                foreach (string downloadUrl in candidateUrls)
                {
                    string fileName = Path.GetFileName(new Uri(downloadUrl).LocalPath);
                    if (string.IsNullOrWhiteSpace(fileName))
                        fileName = $"{drv.Id}_setup.exe";

                    string candidatePath = Path.Combine(cacheDir, fileName);
                    try
                    {
                        _liveOps[driverId] = new DriverLiveOp(true, 6, $"Downloading {fileName}...", false);
                        using var resp = await http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                        resp.EnsureSuccessStatusCode();

                        long total = resp.Content.Headers.ContentLength ?? -1;
                        await using var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                        await using (var fs = new FileStream(candidatePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                        {
                            var buffer = new byte[81920];
                            long downloaded = 0;
                            int n;
                            while ((n = await netStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                            {
                                await fs.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                                downloaded += n;
                                if (total > 0)
                                {
                                    double pct = Math.Clamp(6.0 + downloaded * 74.0 / total, 6, 80);
                                    _liveOps[driverId] = new DriverLiveOp(true, Math.Round(pct, 1), $"Downloading {fileName}... {pct:0}%", false);
                                }
                            }
                        }

                        // Verify genuine PE (.exe) or MSI OLE header before invoking UAC
                        var fi = new FileInfo(candidatePath);
                        byte[] header = new byte[4];
                        await using (var checkFs = new FileStream(candidatePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            _ = await checkFs.ReadAsync(header.AsMemory(0, 4), ct).ConfigureAwait(false);
                        }

                        if (!DriverCatalog.IsValidInstallerBinary(fileName, header, fi.Length))
                        {
                            try { File.Delete(candidatePath); } catch { /* ignore */ }
                            throw new InvalidDataException($"Downloaded file {fileName} is not a valid Windows installer.");
                        }

                        installerPath = candidatePath;
                        lastDownloadEx = null;
                        break;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        lastDownloadEx = ex;
                        try { if (File.Exists(candidatePath)) File.Delete(candidatePath); } catch { /* ignore */ }
                    }
                }
            }

            if (installerPath is null)
            {
                string detail = lastDownloadEx is HttpRequestException hre && hre.StatusCode is not null
                    ? $"HTTP {(int)hre.StatusCode}"
                    : lastDownloadEx?.Message ?? "network error";
                string failMsg = $"Download failed ({detail}). Check your connection or use Releases to install manually.";
                _liveOps[driverId] = new DriverLiveOp(false, 0, failMsg, IsStickyMessage: true);
                return (false, failMsg);
            }

            _liveOps[driverId] = new DriverLiveOp(true, 85, $"Installing {drv.Name} silently (confirm UAC if prompted)...", false);

            bool isMsi = installerPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            var psi = new ProcessStartInfo
            {
                FileName = isMsi ? "msiexec.exe" : installerPath,
                Arguments = isMsi ? $"/i \"{installerPath}\" /qn /norestart" : drv.SilentArgs,
                UseShellExecute = true,
                Verb = "runas", // Triggers UAC strictly for kernel driver installation
                WindowStyle = ProcessWindowStyle.Hidden
            };

            int exitCode = 0;
            try
            {
                using var proc = Process.Start(psi);
                if (proc is not null)
                {
                    await proc.WaitForExitAsync(ct).ConfigureAwait(false);
                    exitCode = proc.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception wex) when (wex.NativeErrorCode == 1223)
            {
                // ERROR_CANCELLED: user clicked No on the Windows UAC elevation prompt
                try { if (File.Exists(installerPath)) File.Delete(installerPath); } catch { /* ignore */ }
                const string uacMsg = "Administrator (UAC) prompt cancelled — click Download & Install to retry.";
                _liveOps[driverId] = new DriverLiveOp(false, 0, uacMsg, IsStickyMessage: true);
                return (false, uacMsg);
            }

            _liveOps[driverId] = new DriverLiveOp(true, 95, "Verifying driver installation...", false);
            await Task.Delay(600, ct).ConfigureAwait(false);

            if (string.Equals(driverId, DriverCatalog.ViGEmBusId, StringComparison.OrdinalIgnoreCase))
            {
                _viGEm.RetryDriverDetection();
            }

            _detected.Clear();
            var (installedNow, installedVer) = DetectDriver(drv);

            const int ErrorSuccessRebootRequired = 3010;
            const int ErrorSuccessRebootInitiated = 1641;
            const int ErrorInstallUserExit = 1602;

            bool rebootRequired = exitCode is ErrorSuccessRebootRequired or ErrorSuccessRebootInitiated;
            bool succeeded = installedNow || exitCode == 0 || rebootRequired;

            string finalStatus;
            bool sticky;
            if (rebootRequired)
            {
                finalStatus = installedNow && !string.IsNullOrWhiteSpace(installedVer)
                    ? $"Installed (v{installedVer}) — restart Windows to complete activation"
                    : "Installed — restart Windows to activate driver";
                sticky = true;
            }
            else if (exitCode == ErrorInstallUserExit)
            {
                finalStatus = "Installation cancelled — click Download & Install to retry.";
                sticky = true;
                succeeded = false;
            }
            else if (installedNow)
            {
                finalStatus = string.IsNullOrWhiteSpace(installedVer) ? "Installed and ready" : $"Installed (v{installedVer})";
                sticky = false;
            }
            else if (exitCode == 0)
            {
                finalStatus = "Setup finished — restart Windows if the driver does not appear immediately.";
                sticky = true;
            }
            else
            {
                finalStatus = $"Installer exited with code {exitCode}. Try again or click Releases to run setup manually.";
                sticky = true;
                succeeded = false;
            }

            _liveOps[driverId] = new DriverLiveOp(false, succeeded ? 100 : 0, finalStatus, IsStickyMessage: sticky);

            try { if (File.Exists(installerPath)) File.Delete(installerPath); } catch { /* ignore */ }
            MemoryTrimHelper.CompactAndTrimWorkingSet();

            return (succeeded, finalStatus);
        }
        catch (Exception ex)
        {
            if (installerPath is not null)
            {
                try { if (File.Exists(installerPath)) File.Delete(installerPath); } catch { /* ignore */ }
            }

            string errMsg = $"Install failed: {ex.Message}";
            _liveOps[driverId] = new DriverLiveOp(false, 0, errMsg, IsStickyMessage: true);
            return (false, errMsg);
        }
    }

    private static HttpClient CreateGitHubHttpClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DSFlow-DriverManager");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    private async Task<string?> ResolveLatestReleaseMetadataAsync(HttpClient http, DriverDescriptor drv, CancellationToken ct)
    {
        string apiUrl = DriverCatalog.GetLatestReleaseApiUrl(drv);
        if (string.IsNullOrWhiteSpace(apiUrl))
            return null;

        using var resp = await http.GetAsync(apiUrl, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            return null;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var root = doc.RootElement;

        if (root.TryGetProperty("tag_name", out var tagProp))
        {
            string? raw = tagProp.GetString();
            if (UpdateVersionHelper.TryParseSemVer(raw, out var ver))
            {
                _remoteVersions[drv.Id] = $"{ver.Major}.{ver.Minor}.{ver.Build}";
            }
        }

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            var assets = new List<ReleaseAssetInfo>();
            foreach (var item in assetsEl.EnumerateArray())
            {
                string name = item.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                string url = item.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? string.Empty : string.Empty;
                long size = item.TryGetProperty("size", out var s) && s.TryGetInt64(out long sz) ? sz : 0;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(url))
                    assets.Add(new ReleaseAssetInfo(name, url, size));
            }

            var best = DriverCatalog.SelectInstallerAsset(assets);
            if (best is not null)
            {
                _remoteAssetUrls[drv.Id] = best.DownloadUrl;
                return best.DownloadUrl;
            }
        }

        return null;
    }

    private (bool Installed, string Version) DetectDriver(DriverDescriptor drv)
    {
        long now = Environment.TickCount64;
        if (_detected.TryGetValue(drv.Id, out var hit) && now - hit.At < DetectionCacheMs)
            return (hit.Installed, hit.Version);

        var (installed, version) = DetectDriverUncached(drv);
        _detected[drv.Id] = (now, installed, version);
        return (installed, version);
    }

    private (bool Installed, string Version) DetectDriverUncached(DriverDescriptor drv)
    {
        if (string.Equals(drv.Id, DriverCatalog.ViGEmBusId, StringComparison.OrdinalIgnoreCase))
        {
            bool ok = _viGEm.IsDriverInstalled || IsKernelServicePresent(drv.ServiceName);
            string ver = TryReadUninstallVersion("ViGEm") ?? (ok ? drv.Version : string.Empty);
            return (ok, ver);
        }

        bool serviceFound = IsKernelServicePresent(drv.ServiceName);
        string? detectedVer = TryReadUninstallVersion(drv.ServiceName);
        bool installed = serviceFound || !string.IsNullOrWhiteSpace(detectedVer);
        return (installed, detectedVer ?? (installed ? drv.Version : string.Empty));
    }

    private static bool IsKernelServicePresent(string serviceName)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryReadUninstallVersion(string nameFragment)
    {
        if (!OperatingSystem.IsWindows()) return null;

        string[] uninstallRoots =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        ];

        foreach (string rootPath in uninstallRoots)
        {
            try
            {
                using var root = Registry.LocalMachine.OpenSubKey(rootPath);
                if (root is null) continue;
                foreach (string subName in root.GetSubKeyNames())
                {
                    using var sub = root.OpenSubKey(subName);
                    string? displayName = sub?.GetValue("DisplayName") as string;
                    if (!string.IsNullOrWhiteSpace(displayName) &&
                        displayName.Contains(nameFragment, StringComparison.OrdinalIgnoreCase))
                    {
                        return sub?.GetValue("DisplayVersion") as string;
                    }
                }
            }
            catch { /* ignore restricted registry keys */ }
        }

        return null;
    }
}
