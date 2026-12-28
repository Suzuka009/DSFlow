using System.Text.Json;
using System.Text.Json.Serialization;
using DualSenseFlow.Core.Drivers;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Packs;
using DualSenseFlow.Core.Updates;

namespace DualSenseFlow.Core.Ipc;

public static class IpcConstants
{
    public const string PipeName = "DSFlow_IPC";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
}

public sealed record ConnectionSnapshotDto(
    bool IsConnected,
    ConnectionType ConnectionType,
    int ProductId,
    string ControllerName,
    string DevicePath,
    string MacAddress,
    int MaxInputReportLength,
    int MaxOutputReportLength,
    ControllerHardwareType HardwareType = ControllerHardwareType.None,
    ControllerFamily Family = ControllerFamily.Unknown,
    int AssignedPlayerSlot = 0)
{
    public static ConnectionSnapshotDto Disconnected => new(
        false, ConnectionType.Disconnected, 0, "No Controller", string.Empty, string.Empty, 0, 0,
        ControllerHardwareType.None, ControllerFamily.Unknown, 0);
}

public sealed record PlayerSlotSnapshotDto(
    int SlotNumber,
    bool IsConnected,
    string DeviceId,
    ControllerHardwareType HardwareType,
    ControllerFamily Family,
    string ControllerName,
    ConnectionType ConnectionType,
    int BatteryPercent,
    BatteryChargingState ChargingState,
    string ProfileId,
    EmulationTargetMode EmulationTarget,
    VirtualControllerMode ActiveVirtualTarget,
    ControllerCapabilities Capabilities,
    SwitchControllerColors? SwitchColors,
    DualSenseInputState Input = default,
    long PacketsReceived = 0,
    double PollingRateHz = 0,
    bool IsCombinedJoyConPair = false,
    string SecondaryDeviceId = "");

public sealed record TelemetrySnapshotDto(
    ConnectionSnapshotDto Connection,
    DualSenseInputState Input,
    RgbColor LiveLightbarColor,
    bool IsRgbPaused,
    double PollingRateHz,
    long PacketsReceived,
    long PacketsSent,
    bool ViGEmDriverInstalled,
    string ViGEmDriverMessage,
    VirtualControllerMode ViGEmActiveMode,
    bool IsGyroAimActive,
    bool IsCalibratingGyro,
    string ActiveProfileId,
    UpdateStatusSnapshot UpdateStatus,
    List<PlayerSlotSnapshotDto>? Players = null,
    int SelectedPlayerSlot = 1,
    EmulationTargetMode ActiveEmulationTarget = EmulationTargetMode.Off,
    List<ControllerPackStatusDto>? Packs = null,
    List<DriverStatusDto>? Drivers = null,
    string? PendingPackPromptId = null,
    string? MissingDriverAlertId = null,
    bool CanSplitJoyConPair = false,
    bool CanCombineJoyCons = false,
    bool IsRemappingEnabled = false);

public sealed record FullDaemonSnapshotDto(
    TelemetrySnapshotDto Telemetry,
    AppSettings Settings,
    List<ControllerProfile> Profiles,
    string StorageDirectory);

public sealed record IpcRequest(
    string Command,
    string? PayloadJson = null);

public sealed record IpcResponse(
    bool Ok,
    string? PayloadJson = null,
    string? Error = null);
