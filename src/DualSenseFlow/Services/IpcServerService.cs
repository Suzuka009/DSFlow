using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DualSenseFlow.Core.Hid;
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
        bool startedTestRumble = false;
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
                        if (request?.Command == "SetManualRumble") startedTestRumble = true;
                        else if (request?.Command == "StopManualRumble") startedTestRumble = false;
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
        finally
        {
            // The UI went away mid rumble test: don't leave the motors spinning
            if (startedTestRumble)
                _coordinator.StopManualTestRumble();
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
                _coordinator.MultiScanner.TriggerScan();
                return new IpcResponse(true);

            case "RecalibrateGyro":
                _coordinator.HidService.BeginGyroZeroCalibration(120);
                return new IpcResponse(true);

            case "RetryViGEm":
                _coordinator.ViGEm.RetryDriverDetection();
                return OkPayload(BuildTelemetrySnapshot());

            case "SelectPlayerSlot":
            {
                int slot = DeserializePayload<int>(req.PayloadJson);
                _coordinator.SelectPlayerSlot(slot);
                return OkPayload(BuildTelemetrySnapshot());
            }

            case "ReorderPlayerSlots":
            {
                var p = DeserializePayload<ReorderSlotsPayload>(req.PayloadJson);
                if (p is null) return new IpcResponse(false, Error: "Missing reorder payload.");
                _coordinator.ReorderPlayerSlots(p.FromSlot, p.ToSlot);
                return OkPayload(BuildFullSnapshot());
            }

            case "SplitJoyConPair":
            {
                int slot = DeserializePayload<int>(req.PayloadJson);
                _coordinator.SplitJoyConPair(slot);
                return OkPayload(BuildFullSnapshot());
            }

            case "CombineJoyConPair":
            {
                _coordinator.CombineJoyConPair();
                return OkPayload(BuildFullSnapshot());
            }

            case "DisconnectAllVirtualControllers":
            {
                _coordinator.DisconnectAllVirtualControllers();
                return OkPayload(BuildFullSnapshot());
            }

            case "ClearCachedDriverInstallers":
            {
                var (filesDeleted, freedMb) = _coordinator.DriverManager.ClearCachedInstallers();
                return OkPayload(new ClearCacheResult(filesDeleted, freedMb));
            }

            case "SetSlotEmulationTarget":
            {
                var p = DeserializePayload<SlotEmulationPayload>(req.PayloadJson);
                if (p is null) return new IpcResponse(false, Error: "Missing slot emulation payload.");
                _coordinator.SetEmulationTarget(p.Target, p.SlotNumber, persist: true);
                return OkPayload(BuildFullSnapshot());
            }

            case "ApplySwitchColors":
            {
                var p = DeserializePayload<SwitchColorPayload>(req.PayloadJson);
                if (p is null) return new IpcResponse(false, Error: "Missing Switch color payload.");
                var (ok, msg) = _coordinator.ApplySwitchColorsForSlot(p.SlotNumber, p.Colors);
                return ok ? OkPayload(msg) : new IpcResponse(false, Error: msg);
            }

            case "ResetSwitchColors":
            {
                int slot = DeserializePayload<int>(req.PayloadJson);
                var (ok, restored, msg) = _coordinator.ResetSwitchColorsForSlot(slot);
                return OkPayload(new SwitchColorResetResult(ok, restored, msg));
            }

            case "DownloadPack":
            {
                string? packId = DeserializePayload<string>(req.PayloadJson);
                if (string.IsNullOrWhiteSpace(packId)) return new IpcResponse(false, Error: "Missing pack ID.");
                _ = Task.Run(() => _coordinator.PackService.DownloadOrUpdatePackAsync(packId), CancellationToken.None);
                return new IpcResponse(true);
            }

            case "DeletePack":
            {
                string? packId = DeserializePayload<string>(req.PayloadJson);
                if (string.IsNullOrWhiteSpace(packId)) return new IpcResponse(false, Error: "Missing pack ID.");
                bool ok = _coordinator.PackService.DeletePack(packId);
                return OkPayload(ok);
            }

            case "DismissPackPrompt":
            {
                string? packId = DeserializePayload<string>(req.PayloadJson);
                if (!string.IsNullOrWhiteSpace(packId))
                    _coordinator.PackService.DismissPackPrompt(packId);
                return new IpcResponse(true);
            }

            case "CheckDriverUpdates":
            {
                var list = await _coordinator.DriverManager.CheckForDriverUpdatesAsync(ct).ConfigureAwait(false);
                return OkPayload(list);
            }

            case "InstallDriver":
            {
                string? driverId = DeserializePayload<string>(req.PayloadJson);
                if (string.IsNullOrWhiteSpace(driverId)) return new IpcResponse(false, Error: "Missing driver ID.");
                _ = Task.Run(() => _coordinator.DriverManager.DownloadAndSilentInstallAsync(driverId), CancellationToken.None);
                return new IpcResponse(true);
            }

            case "PreviewOverlayToast":
                _coordinator.PreviewOverlayToast();
                return new IpcResponse(true);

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

            case "SetRemappingEnabled":
            {
                bool enabled = DeserializePayload<bool>(req.PayloadJson);
                _coordinator.SetRemappingEnabled(enabled, fromHardwareCombo: false, persist: true);
                return OkPayload(BuildFullSnapshot());
            }

            case "ExportBackupJson":
            {
                string json = _coordinator.ProfileStorage.ExportBackupJson();
                return OkPayload(json);
            }

            case "ImportBackupJson":
            {
                string? json = DeserializePayload<string>(req.PayloadJson);
                if (string.IsNullOrWhiteSpace(json))
                    return new IpcResponse(false, Error: "Backup JSON is empty.");

                var (ok, msg) = _coordinator.ProfileStorage.ImportBackupJson(json);
                if (!ok)
                    return new IpcResponse(false, Error: msg);

                _coordinator.Remapper.ReleaseAll();
                _coordinator.ApplyActiveProfileToHardware();
                return OkPayload(new BackupImportIpcResult(true, msg, BuildFullSnapshot()));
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
        // A UI copy of a profile that is no longer active must not overwrite the current one
        if (incoming.Id != active.Id)
            return;

        active.Lighting = incoming.Lighting.Clone();
        active.LeftTrigger = incoming.LeftTrigger.Clone();
        active.RightTrigger = incoming.RightTrigger.Clone();
        active.Haptics = incoming.Haptics.Clone();
        active.Sticks = incoming.Sticks.Clone();
        active.Touchpad = incoming.Touchpad.Clone();
        active.Gyro = incoming.Gyro.Clone();
        active.Remapper = (incoming.Remapper ?? new DualSenseFlow.Core.Remapping.RemapperProfileConfig()).Clone();

        _coordinator.ApplyLightingChanges(persist: false);
        _coordinator.ApplyBothTriggers(persist: false);
        _coordinator.ApplyHapticsSettings(persist: false);
        // Emulation is changed only through SetSlotEmulationTarget: applying it here would
        // overwrite the selected player's target on every slider tick.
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
        if (!string.IsNullOrWhiteSpace(incoming.CustomAccentHex))
            s.CustomAccentHex = incoming.CustomAccentHex.Trim();
        s.StartMinimizedToTray = incoming.StartMinimizedToTray;
        s.MinimizeToTray = incoming.MinimizeToTray;
        s.CloseToTray = incoming.CloseToTray;
        s.AutoApplyProfileOnConnect = incoming.AutoApplyProfileOnConnect;
        s.ResetControllerOnExit = incoming.ResetControllerOnExit;
        s.EnableLowBatteryNotifications = incoming.EnableLowBatteryNotifications;
        s.LowBatteryThresholdPercent = Math.Clamp(incoming.LowBatteryThresholdPercent, 5, 50);
        s.CriticalBatteryThresholdPercent = Math.Clamp(incoming.CriticalBatteryThresholdPercent, 5, s.LowBatteryThresholdPercent);
        s.NotifyOnFullCharge = incoming.NotifyOnFullCharge;
        s.EnableFullscreenOverlayToast = incoming.EnableFullscreenOverlayToast;
        s.OverlayPosition = incoming.OverlayPosition;
        s.AutoCheckUpdatesOnStartup = incoming.AutoCheckUpdatesOnStartup;
        s.AutoSelectEmulationTarget = incoming.AutoSelectEmulationTarget;
        s.AutoCombineJoyConPair = incoming.AutoCombineJoyConPair;
        _coordinator.SlotManager.AutoCombineJoyConPair = incoming.AutoCombineJoyConPair;

        if (s.RemappingEnabled != incoming.RemappingEnabled)
        {
            _coordinator.SetRemappingEnabled(incoming.RemappingEnabled, fromHardwareCombo: false, persist: false);
        }
        s.ToggleRemappingComboEnabled = incoming.ToggleRemappingComboEnabled;
        s.RemapTriggerThreshold = Math.Clamp(incoming.RemapTriggerThreshold, 0.10, 0.95);
        s.RemapTurboRateHz = Math.Clamp(incoming.RemapTurboRateHz, 2, 30);

        if (incoming.CustomColorSwatches is { Count: > 0 })
        {
            s.CustomColorSwatches = incoming.CustomColorSwatches.Select(sw => sw.Clone()).ToList();
        }
        if (incoming.CustomAccentSwatches is { Count: > 0 })
        {
            s.CustomAccentSwatches = incoming.CustomAccentSwatches.Select(sw => sw.Clone()).ToList();
        }

        _coordinator.ProfileStorage.SaveSettings();
    }

    private TelemetrySnapshotDto BuildTelemetrySnapshot()
    {
        var c = _coordinator.HidService.ConnectionInfo;
        var activeSlot = _coordinator.GetActiveDisplaySlot();
        var allSlots = _coordinator.SlotManager.GetAllSlotsSnapshot();

        var players = allSlots.Select(s => new PlayerSlotSnapshotDto(
            SlotNumber: s.SlotNumber,
            IsConnected: s.IsConnected,
            DeviceId: s.DeviceId,
            HardwareType: s.HardwareType,
            Family: s.Family,
            ControllerName: s.ControllerName,
            ConnectionType: s.ConnectionType,
            BatteryPercent: s.BatteryPercent,
            ChargingState: s.ChargingState,
            ProfileId: s.ProfileId,
            EmulationTarget: s.EmulationTarget,
            ActiveVirtualTarget: s.ActiveVirtualTarget,
            Capabilities: s.Capabilities,
            SwitchColors: s.SwitchColors,
            Input: s.IsConnected ? s.LatestInput : DualSenseInputState.Neutral,
            PacketsReceived: s.IsConnected ? s.PacketsReceived : 0,
            PollingRateHz: s.IsConnected ? s.PollingRateHz : 0,
            IsCombinedJoyConPair: s.IsCombinedJoyConPair,
            SecondaryDeviceId: s.SecondaryDeviceId)).ToList();

        bool slotConnected = activeSlot?.IsConnected == true;
        bool anyConnected = slotConnected || c.IsConnected;
        var resolvedHw = slotConnected
            ? activeSlot!.HardwareType
            : (c.IsConnected ? ControllerCatalog.IdentifyHardware(DualSenseConstants.VendorId, c.ProductId) : ControllerHardwareType.None);
        var resolvedFamily = ControllerCatalog.GetFamily(resolvedHw);
        var resolvedName = slotConnected ? activeSlot!.ControllerName : c.ControllerName;
        var resolvedConnType = slotConnected ? activeSlot!.ConnectionType : c.ConnectionType;
        var resolvedTarget = anyConnected
            ? (activeSlot?.EmulationTarget ?? EmulationTargetMode.Off)
            : EmulationTargetMode.Off;

        // Strict active-player telemetry binding: NEVER bleed P1 DualSense data into P2 Switch/Xbox/DS4
        DualSenseInputState activeInput = slotConnected
            ? activeSlot!.LatestInput
            : (c.IsConnected ? _coordinator.HidService.LatestInput : DualSenseInputState.Neutral);
        double activePollingHz = slotConnected
            ? activeSlot!.PollingRateHz
            : (c.IsConnected ? _coordinator.HidService.PollingRateHz : 0);
        long activePacketsRx = slotConnected
            ? activeSlot!.PacketsReceived
            : (c.IsConnected ? _coordinator.HidService.PacketsReceived : 0);

        string? pendingPackPrompt = anyConnected
            ? _coordinator.PackService.GetMissingPackIdForFamily(resolvedFamily)
            : null;
        string? missingDriverAlert = anyConnected
            ? _coordinator.DriverManager.GetMissingRequiredDriverId()
            : null;

        return new TelemetrySnapshotDto(
            Connection: new ConnectionSnapshotDto(
                IsConnected: anyConnected,
                ConnectionType: resolvedConnType,
                ProductId: slotConnected ? activeSlot!.ProductId : c.ProductId,
                ControllerName: resolvedName,
                DevicePath: slotConnected ? activeSlot!.DeviceId : c.DevicePath,
                MacAddress: slotConnected && !string.IsNullOrEmpty(activeSlot!.MacAddress) ? activeSlot.MacAddress : c.MacAddress,
                MaxInputReportLength: c.MaxInputReportLength,
                MaxOutputReportLength: c.MaxOutputReportLength,
                HardwareType: resolvedHw,
                Family: resolvedFamily,
                AssignedPlayerSlot: slotConnected ? activeSlot!.SlotNumber : 0),
            Input: activeInput,
            LiveLightbarColor: _coordinator.RgbAnimation.CurrentColor,
            IsRgbPaused: _coordinator.RgbAnimation.IsPaused,
            PollingRateHz: activePollingHz,
            PacketsReceived: activePacketsRx,
            PacketsSent: _coordinator.HidService.PacketsSent,
            ViGEmDriverInstalled: _coordinator.ViGEm.IsDriverInstalled,
            ViGEmDriverMessage: _coordinator.ViGEm.DriverStatusMessage,
            ViGEmActiveMode: slotConnected
                ? _coordinator.ViGEm.GetSlotActiveWireMode(activeSlot!.SlotNumber)
                : VirtualControllerMode.Off,
            IsGyroAimActive: _coordinator.TouchpadGyro.IsGyroAimActive,
            IsCalibratingGyro: _coordinator.HidService.IsCalibratingGyro,
            ActiveProfileId: _coordinator.ActiveProfile.Id,
            UpdateStatus: _updater.CurrentStatus,
            Players: players,
            SelectedPlayerSlot: _coordinator.SelectedPlayerSlot,
            ActiveEmulationTarget: resolvedTarget,
            Packs: _coordinator.PackService.GetAllPackStatuses(),
            Drivers: _coordinator.DriverManager.GetAllDriverStatuses(),
            PendingPackPromptId: pendingPackPrompt,
            MissingDriverAlertId: missingDriverAlert,
            CanSplitJoyConPair: _coordinator.SlotManager.HasSeparableJoyConPair(),
            CanCombineJoyCons: _coordinator.SlotManager.HasCombinableJoyCons(),
            IsRemappingEnabled: _coordinator.Settings.RemappingEnabled);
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
    public sealed record SlotEmulationPayload(int SlotNumber, EmulationTargetMode Target);
    public sealed record ReorderSlotsPayload(int FromSlot, int ToSlot);
    public sealed record ClearCacheResult(int FilesDeleted, double FreedMb);
    public sealed record SwitchColorPayload(int SlotNumber, SwitchControllerColors Colors);
    public sealed record SwitchColorResetResult(bool Ok, SwitchControllerColors Colors, string Message);
    public sealed record BackupImportIpcResult(bool Ok, string Message, FullDaemonSnapshotDto? Snapshot);
}
