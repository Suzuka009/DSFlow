using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DualSenseFlow.Core.Ipc;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Services;

/// <summary>
/// Lightweight Named Pipe IPC server ("DSFlow_IPC") hosted inside the zero-WPF daemon.
/// Serves live controller telemetry and executes commands from the disposable --ui process.
/// </summary>
public sealed class IpcServerService : IDisposable
{
    private readonly ControllerCoordinatorService _coordinator;
    private readonly GitHubUpdateService _updater;
    private readonly Action _requestDaemonExit;

    private CancellationTokenSource? _cts;
    private Task? _listenTask;
    private bool _disposed;

    public IpcServerService(
        ControllerCoordinatorService coordinator,
        GitHubUpdateService updater,
        Action requestDaemonExit)
    {
        _coordinator = coordinator;
        _updater = updater;
        _requestDaemonExit = requestDaemonExit;
    }

    public void Start()
    {
        if (_cts is not null)
            return;

        _cts = new CancellationTokenSource();
        _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    IpcConstants.PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                var connectedPipe = server;
                server = null; // Ownership transferred to client handler
                _ = Task.Run(() => HandleClientAsync(connectedPipe, ct), ct);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch
            {
                server?.Dispose();
                try { await Task.Delay(150, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        try
        {
            await using (pipe)
            using (var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true))
            await using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true) { AutoFlush = true })
            {
                while (!ct.IsCancellationRequested && pipe.IsConnected)
                {
                    string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null)
                        break;

                    IpcResponse response;
                    try
                    {
                        var request = JsonSerializer.Deserialize<IpcRequest>(line, IpcConstants.JsonOptions);
                        response = request is null
                            ? new IpcResponse(false, Error: "Invalid IPC request.")
                            : await DispatchCommandAsync(request, ct).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        response = new IpcResponse(false, Error: ex.Message);
                    }

                    string outLine = JsonSerializer.Serialize(response, IpcConstants.JsonOptions);
                    await writer.WriteLineAsync(outLine.AsMemory(), ct).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            // Client disconnected cleanly (e.g. --ui process closed/minimized)
        }
    }

    private async Task<IpcResponse> DispatchCommandAsync(IpcRequest req, CancellationToken ct)
    {
        switch (req.Command)
        {
            case "GetTelemetry":
                return OkPayload(BuildTelemetrySnapshot());

            case "GetFullSnapshot":
                return OkPayload(BuildFullSnapshot());

            case "UpdateActiveProfile":
            {
                var updated = DeserializePayload<ControllerProfile>(req.PayloadJson);
                if (updated is null) return new IpcResponse(false, Error: "Missing profile payload.");
                ApplyProfileEdits(updated);
                return OkPayload(BuildFullSnapshot());
            }

            case "SwitchProfile":
            {
                string? id = DeserializePayload<string>(req.PayloadJson);
                if (string.IsNullOrWhiteSpace(id)) return new IpcResponse(false, Error: "Missing profile ID.");
                _coordinator.SwitchProfile(id);
                return OkPayload(BuildFullSnapshot());
            }

            case "CreateProfile":
            {
                string? name = DeserializePayload<string>(req.PayloadJson);
                var created = _coordinator.ProfileStorage.CreateNewProfile(name ?? "Custom Profile");
                _coordinator.SwitchProfile(created.Id);
                return OkPayload(BuildFullSnapshot());
            }

            case "DuplicateProfile":
            {
                string? id = DeserializePayload<string>(req.PayloadJson);
                var src = _coordinator.ProfileStorage.Profiles.FirstOrDefault(p => p.Id == id);
                if (src is null) return new IpcResponse(false, Error: "Profile not found.");
                var copy = _coordinator.ProfileStorage.DuplicateProfile(src);
                _coordinator.SwitchProfile(copy.Id);
                return OkPayload(BuildFullSnapshot());
            }

            case "DeleteProfile":
            {
                string? id = DeserializePayload<string>(req.PayloadJson);
                if (string.IsNullOrWhiteSpace(id)) return new IpcResponse(false, Error: "Missing profile ID.");
                bool ok = _coordinator.ProfileStorage.DeleteProfile(id);
                if (ok) _coordinator.ApplyActiveProfileToHardware();
                return OkPayload(BuildFullSnapshot());
            }

            case "SaveProfileMetadata":
            {
                var meta = DeserializePayload<ProfileMetadataPayload>(req.PayloadJson);
                if (meta is null) return new IpcResponse(false, Error: "Missing metadata payload.");
                var target = _coordinator.ProfileStorage.Profiles.FirstOrDefault(p => p.Id == meta.Id);
                if (target is null) return new IpcResponse(false, Error: "Profile not found.");
                if (!string.IsNullOrWhiteSpace(meta.Name)) target.Name = meta.Name.Trim();
                target.Description = meta.Description?.Trim() ?? string.Empty;
                _coordinator.ProfileStorage.SaveProfile(target);
                return OkPayload(BuildFullSnapshot());
            }

            case "ResetBuiltInProfiles":
                _coordinator.ProfileStorage.ResetBuiltInDefaults();
                _coordinator.ApplyActiveProfileToHardware();
                return OkPayload(BuildFullSnapshot());

            case "ToggleRgbPause":
            {
                bool paused = _coordinator.ToggleRgbPause();
                return OkPayload(paused);
            }

            case "SetManualRumble":
            {
                var r = DeserializePayload<RumblePayload>(req.PayloadJson);
                if (r is not null)
                    _coordinator.SetManualTestRumble(r.Left, r.Right);
                return new IpcResponse(true);
            }

            case "StopManualRumble":
                _coordinator.StopManualTestRumble();
                return new IpcResponse(true);

            case "RescanController":
                _coordinator.HidService.TriggerReconnectScan();
                return new IpcResponse(true);

            case "RecalibrateGyro":
                _coordinator.HidService.BeginGyroZeroCalibration(120);
                return new IpcResponse(true);

            case "RetryViGEm":
                _coordinator.ViGEm.RetryDriverDetection();
                return OkPayload(BuildTelemetrySnapshot());

            case "UpdateAppSettings":
            {
                var incoming = DeserializePayload<AppSettings>(req.PayloadJson);
                if (incoming is null) return new IpcResponse(false, Error: "Missing settings payload.");
                ApplyAppSettings(incoming);
                return OkPayload(BuildFullSnapshot());
            }

            case "CheckForUpdates":
            {
                var result = await _updater.CheckForUpdatesAsync(notifyIfAvailable: false, ct).ConfigureAwait(false);
                return OkPayload(result);
            }

            case "DownloadAndInstallUpdate":
            {
                bool relaunchUi = DeserializePayload<bool>(req.PayloadJson);
                _ = Task.Run(() => _updater.DownloadAndInstallUpdateAsync(relaunchUi), CancellationToken.None);
                return new IpcResponse(true);
            }

            case "ShutdownDaemon":
                _requestDaemonExit();
                return new IpcResponse(true);

            default:
                return new IpcResponse(false, Error: $"Unknown IPC command: {req.Command}");
        }
    }

    private void ApplyProfileEdits(ControllerProfile incoming)
    {
        var active = _coordinator.ActiveProfile;
        active.Lighting = incoming.Lighting.Clone();
        active.LeftTrigger = incoming.LeftTrigger.Clone();
        active.RightTrigger = incoming.RightTrigger.Clone();
        active.Haptics = incoming.Haptics.Clone();
        active.Sticks = incoming.Sticks.Clone();
        active.EmulationMode = incoming.EmulationMode;
        active.Touchpad = incoming.Touchpad.Clone();
        active.Gyro = incoming.Gyro.Clone();

        _coordinator.ApplyLightingChanges(persist: false);
        _coordinator.ApplyBothTriggers(persist: false);
        _coordinator.ApplyHapticsSettings(persist: false);
        _coordinator.SetEmulationMode(active.EmulationMode, persist: false);
        _coordinator.SaveActiveProfile();
    }

    private void ApplyAppSettings(AppSettings incoming)
    {
        var s = _coordinator.Settings;
        if (s.StartWithWindows != incoming.StartWithWindows)
        {
            _coordinator.StartupRegistry.SetStartWithWindows(incoming.StartWithWindows);
            s.StartWithWindows = _coordinator.StartupRegistry.IsStartWithWindowsEnabled();
        }

        s.Theme = incoming.Theme;
        s.Accent = incoming.Accent;
        s.StartMinimizedToTray = incoming.StartMinimizedToTray;
        s.MinimizeToTray = incoming.MinimizeToTray;
        s.CloseToTray = incoming.CloseToTray;
        s.AutoApplyProfileOnConnect = incoming.AutoApplyProfileOnConnect;
        s.ResetControllerOnExit = incoming.ResetControllerOnExit;
        s.EnableLowBatteryNotifications = incoming.EnableLowBatteryNotifications;
        s.LowBatteryThresholdPercent = Math.Clamp(incoming.LowBatteryThresholdPercent, 5, 50);
        s.AutoCheckUpdatesOnStartup = incoming.AutoCheckUpdatesOnStartup;

        _coordinator.ProfileStorage.SaveSettings();
    }

    private TelemetrySnapshotDto BuildTelemetrySnapshot()
    {
        var c = _coordinator.HidService.ConnectionInfo;
        return new TelemetrySnapshotDto(
            Connection: new ConnectionSnapshotDto(
                c.IsConnected, c.ConnectionType, c.ProductId, c.ControllerName,
                c.DevicePath, c.MacAddress, c.MaxInputReportLength, c.MaxOutputReportLength),
            Input: _coordinator.HidService.LatestInput,
            LiveLightbarColor: _coordinator.RgbAnimation.CurrentColor,
            IsRgbPaused: _coordinator.RgbAnimation.IsPaused,
            PollingRateHz: _coordinator.HidService.PollingRateHz,
            PacketsReceived: _coordinator.HidService.PacketsReceived,
            PacketsSent: _coordinator.HidService.PacketsSent,
            ViGEmDriverInstalled: _coordinator.ViGEm.IsDriverInstalled,
            ViGEmDriverMessage: _coordinator.ViGEm.DriverStatusMessage,
            ViGEmActiveMode: _coordinator.ViGEm.ActiveMode,
            IsGyroAimActive: _coordinator.TouchpadGyro.IsGyroAimActive,
            IsCalibratingGyro: _coordinator.HidService.IsCalibratingGyro,
            ActiveProfileId: _coordinator.ActiveProfile.Id,
            UpdateStatus: _updater.CurrentStatus);
    }

    private FullDaemonSnapshotDto BuildFullSnapshot() => new(
        Telemetry: BuildTelemetrySnapshot(),
        Settings: _coordinator.Settings,
        Profiles: _coordinator.ProfileStorage.Profiles.Select(p => p.Clone()).ToList(),
        StorageDirectory: _coordinator.ProfileStorage.StorageDirectory);

    private static IpcResponse OkPayload<T>(T value) =>
        new(true, JsonSerializer.Serialize(value, IpcConstants.JsonOptions));

    private static T? DeserializePayload<T>(string? json) =>
        string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, IpcConstants.JsonOptions);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try { _cts?.Cancel(); } catch { /* ignore */ }
        try { _cts?.Dispose(); } catch { /* ignore */ }
    }

    public sealed record RumblePayload(byte Left, byte Right);
    public sealed record ProfileMetadataPayload(string Id, string Name, string Description);
}
