using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DualSenseFlow.Core.Ipc;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Profiles;
using DualSenseFlow.Core.Updates;

namespace DualSenseFlow.Services;

/// <summary>
/// Named Pipe IPC client ("DSFlow_IPC") used exclusively by the disposable --ui WPF process.
/// Keeps the UI completely decoupled from HID, ViGEm, and background loops so closing/minimizing
/// the UI immediately drops 100% of WPF/DirectX memory to 0 MB.
/// </summary>
public sealed class IpcClientService : IDisposable
{
    private readonly object _pipeLock = new();
    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private bool _disposed;

    public TelemetrySnapshotDto Telemetry { get; private set; }
    public AppSettings Settings { get; private set; } = new();
    public List<ControllerProfile> Profiles { get; private set; } = ProfilePresets.CreateDefaults();
    public ControllerProfile ActiveProfile { get; private set; }
    public string StorageDirectory { get; private set; } = ProfileStorageService.DefaultDataDirectory;
    public bool IsConnectedToDaemon => _pipe?.IsConnected == true;

    public event Action? FullSnapshotUpdated;

    public IpcClientService()
    {
        ActiveProfile = Profiles[0];
        Telemetry = new TelemetrySnapshotDto(
            ConnectionSnapshotDto.Disconnected,
            DualSenseInputState.Neutral,
            RgbColor.PlayStationBlue,
            IsRgbPaused: false,
            PollingRateHz: 0,
            PacketsReceived: 0,
            PacketsSent: 0,
            ViGEmDriverInstalled: false,
            ViGEmDriverMessage: "Connecting to DSFlow background service...",
            ViGEmActiveMode: VirtualControllerMode.Off,
            IsGyroAimActive: false,
            IsCalibratingGyro: false,
            ActiveProfileId: ActiveProfile.Id,
            UpdateStatus: UpdateStatusSnapshot.Idle(GitHubUpdateService.ResolveRunningVersion()));
    }

    public bool ConnectOrStartDaemon()
    {
        if (TryConnectPipe(timeoutMs: 600))
        {
            RefreshFullSnapshot();
            return true;
        }

        // Daemon not running yet — spawn DSFlow.exe --minimized silently and connect
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = StartupRegistryService.MinimizedArgument,
                    UseShellExecute = false
                });
            }
        }
        catch { /* ignore */ }

        for (int attempt = 0; attempt < 20; attempt++)
        {
            if (TryConnectPipe(timeoutMs: 250))
            {
                RefreshFullSnapshot();
                return true;
            }
            Thread.Sleep(150);
        }

        return false;
    }

    private bool TryConnectPipe(int timeoutMs)
    {
        lock (_pipeLock)
        {
            if (_pipe?.IsConnected == true)
                return true;

            CleanupPipeLocked();
            try
            {
                var pipe = new NamedPipeClientStream(".", IpcConstants.PipeName, PipeDirection.InOut, PipeOptions.None);
                pipe.Connect(timeoutMs);
                _pipe = pipe;
                _reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                _writer = new StreamWriter(pipe, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true) { AutoFlush = true };
                return true;
            }
            catch
            {
                CleanupPipeLocked();
                return false;
            }
        }
    }

    private IpcResponse? SendCommand(string command, object? payload = null)
    {
        string? payloadJson = payload is null ? null : JsonSerializer.Serialize(payload, IpcConstants.JsonOptions);
        string line = JsonSerializer.Serialize(new IpcRequest(command, payloadJson), IpcConstants.JsonOptions);

        lock (_pipeLock)
        {
            if (_pipe?.IsConnected != true && !TryConnectPipe(250))
                return null;

            try
            {
                _writer!.WriteLine(line);
                string? respLine = _reader!.ReadLine();
                if (string.IsNullOrEmpty(respLine))
                {
                    CleanupPipeLocked();
                    return null;
                }
                return JsonSerializer.Deserialize<IpcResponse>(respLine, IpcConstants.JsonOptions);
            }
            catch
            {
                CleanupPipeLocked();
                return null;
            }
        }
    }

    public bool RefreshTelemetry()
    {
        var resp = SendCommand("GetTelemetry");
        if (resp?.Ok != true || string.IsNullOrEmpty(resp.PayloadJson))
            return false;

        var snap = JsonSerializer.Deserialize<TelemetrySnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
        if (snap is null)
            return false;

        bool profileChanged = snap.ActiveProfileId != ActiveProfile.Id;
        Telemetry = snap;

        if (profileChanged)
        {
            RefreshFullSnapshot();
        }
        return true;
    }

    public bool RefreshFullSnapshot()
    {
        var resp = SendCommand("GetFullSnapshot");
        if (resp?.Ok != true || string.IsNullOrEmpty(resp.PayloadJson))
            return false;

        var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
        if (full is null)
            return false;

        ApplyFullSnapshot(full);
        return true;
    }

    private void ApplyFullSnapshot(FullDaemonSnapshotDto full)
    {
        Telemetry = full.Telemetry;
        Settings = full.Settings;
        Profiles = full.Profiles;
        StorageDirectory = full.StorageDirectory;
        ActiveProfile = Profiles.FirstOrDefault(p => p.Id == full.Telemetry.ActiveProfileId)
                        ?? Profiles.FirstOrDefault()
                        ?? new ControllerProfile();
        FullSnapshotUpdated?.Invoke();
    }

    public void PushActiveProfile()
    {
        var resp = SendCommand("UpdateActiveProfile", ActiveProfile);
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null)
            {
                Telemetry = full.Telemetry;
                Profiles = full.Profiles;
            }
        }
    }

    public void SwitchProfile(string profileId)
    {
        var resp = SendCommand("SwitchProfile", profileId);
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null) ApplyFullSnapshot(full);
        }
    }

    public void CreateProfile(string name)
    {
        var resp = SendCommand("CreateProfile", name);
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null) ApplyFullSnapshot(full);
        }
    }

    public void DuplicateProfile(string id)
    {
        var resp = SendCommand("DuplicateProfile", id);
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null) ApplyFullSnapshot(full);
        }
    }

    public void DeleteProfile(string id)
    {
        var resp = SendCommand("DeleteProfile", id);
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null) ApplyFullSnapshot(full);
        }
    }

    public void SaveProfileMetadata(string id, string name, string description)
    {
        var resp = SendCommand("SaveProfileMetadata", new IpcServerService.ProfileMetadataPayload(id, name, description));
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null) ApplyFullSnapshot(full);
        }
    }

    public void ResetBuiltInProfiles()
    {
        var resp = SendCommand("ResetBuiltInProfiles");
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null) ApplyFullSnapshot(full);
        }
    }

    public bool ToggleRgbPause()
    {
        var resp = SendCommand("ToggleRgbPause");
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            bool paused = JsonSerializer.Deserialize<bool>(resp.PayloadJson, IpcConstants.JsonOptions);
            Telemetry = Telemetry with { IsRgbPaused = paused };
            return paused;
        }
        return Telemetry.IsRgbPaused;
    }

    public void SetManualTestRumble(byte left, byte right) =>
        SendCommand("SetManualRumble", new IpcServerService.RumblePayload(left, right));

    public void StopManualTestRumble() => SendCommand("StopManualRumble");
    public void TriggerRescan() => SendCommand("RescanController");
    public void BeginGyroCalibration() => SendCommand("RecalibrateGyro");

    public void RetryViGEmDetection()
    {
        var resp = SendCommand("RetryViGEm");
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var snap = JsonSerializer.Deserialize<TelemetrySnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (snap is not null) Telemetry = snap;
        }
    }

    public void PushAppSettings()
    {
        var resp = SendCommand("UpdateAppSettings", Settings);
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var full = JsonSerializer.Deserialize<FullDaemonSnapshotDto>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (full is not null)
            {
                Settings = full.Settings;
                Telemetry = full.Telemetry;
            }
        }
    }

    public Task<UpdateStatusSnapshot> CheckForUpdatesAsync() => Task.Run(() =>
    {
        var resp = SendCommand("CheckForUpdates");
        if (resp?.Ok == true && !string.IsNullOrEmpty(resp.PayloadJson))
        {
            var status = JsonSerializer.Deserialize<UpdateStatusSnapshot>(resp.PayloadJson, IpcConstants.JsonOptions);
            if (status is not null)
            {
                Telemetry = Telemetry with { UpdateStatus = status };
                return status;
            }
        }
        return Telemetry.UpdateStatus;
    });

    public void TriggerDownloadAndInstallUpdate(bool relaunchWithUi = true) =>
        SendCommand("DownloadAndInstallUpdate", relaunchWithUi);

    private void CleanupPipeLocked()
    {
        try { _writer?.Dispose(); } catch { /* ignore */ }
        try { _reader?.Dispose(); } catch { /* ignore */ }
        try { _pipe?.Dispose(); } catch { /* ignore */ }
        _writer = null;
        _reader = null;
        _pipe = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        lock (_pipeLock)
        {
            CleanupPipeLocked();
        }
    }
}
