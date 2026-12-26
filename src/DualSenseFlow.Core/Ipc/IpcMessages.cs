using System.Text.Json;
using System.Text.Json.Serialization;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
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
    int MaxOutputReportLength)
{
    public static ConnectionSnapshotDto Disconnected => new(
        false, ConnectionType.Disconnected, 0, "No Controller", string.Empty, string.Empty, 0, 0);
}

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
    UpdateStatusSnapshot UpdateStatus);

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
