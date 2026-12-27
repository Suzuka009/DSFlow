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
    private readonly ViGEmService _viGEm;
    private readonly string _driversDirectory;
    private readonly ConcurrentDictionary<string, (bool IsInstalling, double Progress, string Status)> _liveOps = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _remoteVersions = new(StringComparer.OrdinalIgnoreCase);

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
            string msg = op.IsInstalling
                ? op.Status
                : installed
                    ? (hasUpdate
                        ? $"Update available ({installedVer} → {latestVer})"
                        : string.IsNullOrWhiteSpace(installedVer) ? "Installed and ready" : $"Installed (v{installedVer})")
                    : drv.IsRequiredForEmulation
                        ? "Missing — required for virtual controller emulation"
                        : "Not installed (optional)";

            list.Add(new DriverStatusDto(
                Id: drv.Id,
                Name: drv.Name,
                InstalledVersion: installedVer,
                LatestVersion: latestVer,
                Description: drv.Description,
                IsInstalled: installed,
                HasUpdate: hasUpdate,
                IsInstalling: op.IsInstalling,
                ProgressPercent: op.Progress,
                IsRequiredForEmulation: drv.IsRequiredForEmulation,
                StatusMessage: msg));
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
    /// Checks GitHub Releases for newer versions of ViGEmBus, HidHide, and BthPS3 using a transient HttpClient.
    /// </summary>
    public async Task<List<DriverStatusDto>> CheckForDriverUpdatesAsync(CancellationToken ct = default)
    {
        var repos = new (string Id, string ApiUrl)[]
        {
            (DriverCatalog.ViGEmBusId, "https://api.github.com/repos/nefarius/ViGEmBus/releases/latest"),
            (DriverCatalog.HidHideId, "https://api.github.com/repos/nefarius/HidHide/releases/latest"),
            (DriverCatalog.BthPs3Id, "https://api.github.com/repos/nefarius/BthPS3/releases/latest")
        };

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DSFlow-DriverManager");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            foreach (var (id, apiUrl) in repos)
            {
                try
                {
                    using var resp = await http.GetAsync(apiUrl, ct).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode) continue;
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                    if (doc.RootElement.TryGetProperty("tag_name", out var tagProp))
                    {
                        string? raw = tagProp.GetString();
                        if (UpdateVersionHelper.TryParseSemVer(raw, out var ver))
                        {
                            _remoteVersions[id] = $"{ver.Major}.{ver.Minor}.{ver.Build}";
                        }
                    }
                }
                catch { /* continue checking remaining drivers */ }
            }
        }
        catch { /* offline fallback */ }
        finally
        {
            MemoryTrimHelper.CompactAndTrimWorkingSet();
        }

        _viGEm.RetryDriverDetection();
        _detected.Clear();
        return GetAllDriverStatuses();
    }

    /// <summary>
    /// Downloads the official driver installer into %AppData%\DSFlow\Drivers\ with live progress
    /// and executes silent installation (UAC prompt only when required, zero manual wizard steps).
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
            _liveOps[driverId] = (true, 5, $"Downloading {drv.Name}...");
        }
        string cacheDir = _driversDirectory;

        try
        {
            Directory.CreateDirectory(cacheDir);
            string fileName = Path.GetFileName(new Uri(drv.InstallerUrl).LocalPath);
            string installerPath = Path.Combine(cacheDir, fileName);

            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("DSFlow-DriverManager");
                using var resp = await http.GetAsync(drv.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();

                long total = resp.Content.Headers.ContentLength ?? -1;
                await using var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fs = new FileStream(installerPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long downloaded = 0;
                int n;
                while ((n = await netStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    downloaded += n;
                    if (total > 0)
                    {
                        double pct = Math.Clamp(downloaded * 75.0 / total, 5, 80);
                        _liveOps[driverId] = (true, Math.Round(pct, 1), $"Downloading {drv.Name}... {pct:0}%");
                    }
                }
            }

            _liveOps[driverId] = (true, 85, $"Installing {drv.Name} silently (confirm UAC if prompted)...");

            bool isMsi = installerPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            var psi = new ProcessStartInfo
            {
                FileName = isMsi ? "msiexec.exe" : installerPath,
                Arguments = isMsi ? $"/i \"{installerPath}\" {drv.SilentArgs}" : drv.SilentArgs,
                UseShellExecute = true,
                Verb = "runas", // Triggers UAC strictly for kernel driver installation
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            if (proc is not null)
            {
                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            }

            _liveOps[driverId] = (true, 95, "Verifying driver installation...");
            await Task.Delay(500, ct).ConfigureAwait(false);

            if (string.Equals(driverId, DriverCatalog.ViGEmBusId, StringComparison.OrdinalIgnoreCase))
            {
                _viGEm.RetryDriverDetection();
            }

            _detected.Clear();
            var (installedNow, _) = DetectDriver(drv);
            _liveOps[driverId] = (false, installedNow ? 100 : 0, installedNow ? "Installed and ready" : "Installation cancelled or requires reboot");

            try { if (File.Exists(installerPath)) File.Delete(installerPath); } catch { /* ignore */ }
            MemoryTrimHelper.CompactAndTrimWorkingSet();

            return installedNow
                ? (true, $"{drv.Name} installed successfully.")
                : (false, $"{drv.Name} installation did not complete or requires a system restart.");
        }
        catch (Exception ex)
        {
            _liveOps[driverId] = (false, 0, $"Install error: {ex.Message}");
            return (false, $"Driver installation failed: {ex.Message}");
        }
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
