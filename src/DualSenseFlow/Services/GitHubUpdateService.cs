using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using DualSenseFlow.Core.Updates;

namespace DualSenseFlow.Services;

/// <summary>
/// Zero-idle-RAM GitHub Auto-Updater for DSFlow.
/// Instantiates HttpClient strictly inside active check/download scopes and disposes immediately,
/// downloads exclusively to %LocalAppData%\DSFlow\updates\DSFlow.new.exe, validates the PE MZ header,
/// and applies an atomic self-deleting update script in %TEMP%.
/// </summary>
public sealed class GitHubUpdateService : IDisposable
{
    private readonly ProfileStorageService _profileStorage;
    private readonly Action _requestDaemonExit;
    private readonly SemaphoreSlim _opLock = new(1, 1);

    private CancellationTokenSource? _startupCheckCts;
    private UpdateStatusSnapshot _status;
    private bool _disposed;

    public string CurrentVersion { get; }
    public UpdateStatusSnapshot CurrentStatus => _status;

    public event Action<string>? UpdateAvailableDetected;

    public GitHubUpdateService(ProfileStorageService profileStorage, Action requestDaemonExit)
    {
        _profileStorage = profileStorage;
        _requestDaemonExit = requestDaemonExit;
        CurrentVersion = ResolveRunningVersion();
        _status = UpdateStatusSnapshot.Idle(CurrentVersion);
    }

    public static string ResolveRunningVersion()
    {
        try
        {
            var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoAttr))
            {
                int plus = infoAttr.IndexOf('+');
                string clean = plus >= 0 ? infoAttr[..plus] : infoAttr;
                if (UpdateVersionHelper.TryParseSemVer(clean, out var parsed))
                    return $"v{parsed.Major}.{parsed.Minor}.{parsed.Build}";
            }

            var v = asm.GetName().Version;
            if (v is not null)
                return $"v{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
        catch { /* ignore */ }

        return "v1.3.0";
    }

    /// <summary>
    /// Schedules an asynchronous update check 15 seconds after boot (if enabled in settings),
    /// keeping startup instantaneous and trimming memory immediately afterward.
    /// </summary>
    public void ScheduleStartupCheckIfEnabled()
    {
        if (!_profileStorage.Settings.AutoCheckUpdatesOnStartup)
            return;

        _startupCheckCts = new CancellationTokenSource();
        var ct = _startupCheckCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
                await CheckForUpdatesAsync(notifyIfAvailable: true, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown
            }
            catch
            {
                // Never crash daemon on offline startup
            }
            finally
            {
                // Return transient HTTP/TLS pages back to Windows immediately
                MemoryTrimHelper.CompactAndTrimWorkingSet();
            }
        }, ct);
    }

    public async Task<UpdateStatusSnapshot> CheckForUpdatesAsync(
        bool notifyIfAvailable = false,
        CancellationToken ct = default)
    {
        if (!await _opLock.WaitAsync(0, ct).ConfigureAwait(false))
            return _status;

        try
        {
            _status = _status with
            {
                IsChecking = true,
                StatusMessage = "Checking GitHub Releases..."
            };

            using var http = CreateTransientHttpClient(TimeSpan.FromSeconds(15));
            using var response = await http.GetAsync(UpdateVersionHelper.LatestReleaseApiUrl, ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _status = _status with
                {
                    IsChecking = false,
                    StatusMessage = $"Update check failed (HTTP {(int)response.StatusCode})."
                };
                return _status;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? string.Empty : string.Empty;
            string releaseUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? string.Empty : string.Empty;
            string body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? string.Empty : string.Empty;

            var assets = new List<ReleaseAssetInfo>();
            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in assetsProp.EnumerateArray())
                {
                    string name = item.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    string dl = item.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? string.Empty : string.Empty;
                    long sz = item.TryGetProperty("size", out var s) && s.TryGetInt64(out long parsedSz) ? parsedSz : 0;
                    if (!string.IsNullOrEmpty(name))
                    {
                        assets.Add(new ReleaseAssetInfo(name, dl, sz));
                    }
                }
            }

            var exeAsset = UpdateVersionHelper.SelectExecutableAsset(assets);
            bool isNewer = UpdateVersionHelper.IsNewerVersion(tagName, CurrentVersion) && exeAsset is not null;

            _status = new UpdateStatusSnapshot(
                CurrentVersion: CurrentVersion,
                IsChecking: false,
                IsDownloading: false,
                DownloadProgressPercent: 0,
                IsUpdateAvailable: isNewer,
                LatestVersion: string.IsNullOrWhiteSpace(tagName) ? CurrentVersion : tagName,
                ReleaseUrl: releaseUrl,
                DownloadUrl: exeAsset?.DownloadUrl ?? string.Empty,
                ReleaseNotesSummary: UpdateVersionHelper.SummarizeReleaseNotes(body),
                StatusMessage: isNewer
                    ? $"Update {tagName} is available."
                    : $"You are on the latest version ({CurrentVersion}).");

            if (isNewer && notifyIfAvailable)
            {
                UpdateAvailableDetected?.Invoke(tagName);
            }

            return _status;
        }
        catch (OperationCanceledException)
        {
            _status = _status with { IsChecking = false, StatusMessage = "Update check cancelled." };
            return _status;
        }
        catch (Exception ex)
        {
            _status = _status with { IsChecking = false, StatusMessage = $"Unable to check for updates: {ex.Message}" };
            return _status;
        }
        finally
        {
            _opLock.Release();
        }
    }

    /// <summary>
    /// Downloads DSFlow.exe into %LocalAppData%\DSFlow\updates\DSFlow.new.exe, verifies its MZ PE header,
    /// spawns a hidden self-deleting helper script in %TEMP% to swap DSFlow.exe atomically, and triggers clean exit.
    /// </summary>
    public async Task<(bool Started, string Message)> DownloadAndInstallUpdateAsync(bool relaunchWithUi, CancellationToken ct = default)
    {
        if (!_status.IsUpdateAvailable || string.IsNullOrWhiteSpace(_status.DownloadUrl))
        {
            return (false, "No update is currently available.");
        }

        string? currentExePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExePath) || !File.Exists(currentExePath))
        {
            return (false, "Unable to locate running DSFlow.exe path.");
        }

        if (!await _opLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return (false, "An update operation is already in progress.");
        }

        try
        {
            string updatesDir = Path.Combine(ProfileStorageService.DefaultDataDirectory, "updates");
            Directory.CreateDirectory(updatesDir);
            string stagedExePath = Path.Combine(updatesDir, "DSFlow.new.exe");

            _status = _status with
            {
                IsDownloading = true,
                DownloadProgressPercent = 0,
                StatusMessage = $"Downloading DSFlow {_status.LatestVersion}..."
            };

            using (var http = CreateTransientHttpClient(TimeSpan.FromMinutes(5)))
            using (var response = await http.GetAsync(_status.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                long totalBytes = response.Content.Headers.ContentLength ?? -1;

                await using var netStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fileStream = new FileStream(stagedExePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    downloaded += read;
                    if (totalBytes > 0)
                    {
                        double pct = Math.Clamp(downloaded * 100.0 / totalBytes, 0, 100);
                        _status = _status with
                        {
                            DownloadProgressPercent = Math.Round(pct, 1),
                            StatusMessage = $"Downloading DSFlow {_status.LatestVersion}... {pct:0}%"
                        };
                    }
                }
            }

            // Validate downloaded executable: non-empty + valid Windows PE "MZ" header
            var fi = new FileInfo(stagedExePath);
            byte[] header = new byte[2];
            using (var fs = File.OpenRead(stagedExePath))
            {
                _ = fs.Read(header, 0, 2);
            }

            if (!UpdateVersionHelper.IsValidPeExecutable(header, fi.Length))
            {
                try { File.Delete(stagedExePath); } catch { /* ignore */ }
                _status = _status with
                {
                    IsDownloading = false,
                    DownloadProgressPercent = 0,
                    StatusMessage = "Downloaded file failed PE executable verification."
                };
                return (false, _status.StatusMessage);
            }

            _status = _status with
            {
                IsDownloading = false,
                DownloadProgressPercent = 100,
                StatusMessage = "Installing update and restarting DSFlow..."
            };

            SpawnAtomicSelfReplaceScript(
                daemonPid: Environment.ProcessId,
                targetExePath: currentExePath,
                stagedExePath: stagedExePath,
                updatesDir: updatesDir,
                relaunchArgs: relaunchWithUi ? string.Empty : StartupRegistryService.MinimizedArgument);

            // Trigger clean daemon shutdown so the helper script can swap DSFlow.exe immediately
            _requestDaemonExit();
            return (true, "Update downloaded. Restarting DSFlow...");
        }
        catch (Exception ex)
        {
            _status = _status with
            {
                IsDownloading = false,
                DownloadProgressPercent = 0,
                StatusMessage = $"Update download failed: {ex.Message}"
            };
            return (false, _status.StatusMessage);
        }
        finally
        {
            _opLock.Release();
        }
    }

    private static void SpawnAtomicSelfReplaceScript(
        int daemonPid,
        string targetExePath,
        string stagedExePath,
        string updatesDir,
        string relaunchArgs)
    {
        string scriptPath = Path.Combine(Path.GetTempPath(), $"dsflow_update_{Guid.NewGuid():N}.cmd");
        string exeName = Path.GetFileName(targetExePath);

        string script = $"""
@echo off
setlocal
set "TARGET={targetExePath}"
set "STAGED={stagedExePath}"
set "UPDATES_DIR={updatesDir}"
set "EXE_NAME={exeName}"

:: Wait cleanly for DSFlow daemon & any --ui processes to finish exiting (up to ~15s)
for /L %%i in (1,1,30) do (
    tasklist /FI "IMAGENAME eq %EXE_NAME%" 2>nul | find /I "%EXE_NAME%" >nul
    if errorlevel 1 goto :replace
    ping -n 1 -w 500 127.0.0.1 >nul
)

:replace
move /Y "%STAGED%" "%TARGET%" >nul 2>&1
if errorlevel 1 (
    ping -n 2 127.0.0.1 >nul
    move /Y "%STAGED%" "%TARGET%" >nul 2>&1
)

:: Relaunch updated DSFlow.exe cleanly
start "" "%TARGET%" {relaunchArgs}

:: Clean up staged updates folder and self-delete this helper script
rmdir /S /Q "%UPDATES_DIR%" >nul 2>&1
del /F /Q "%~f0" >nul 2>&1
""";

        File.WriteAllText(scriptPath, script);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }

    private static HttpClient CreateTransientHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DSFlow-Updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try { _startupCheckCts?.Cancel(); } catch { /* ignore */ }
        try { _startupCheckCts?.Dispose(); } catch { /* ignore */ }
        _opLock.Dispose();
    }
}
