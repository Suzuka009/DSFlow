using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Drivers;

public sealed record DriverDescriptor(
    string Id,
    string Name,
    string Version,
    string Description,
    string InstallerUrl,
    string SilentArgs,
    string ServiceName,
    bool IsRequiredForEmulation,
    ControllerFamily[] SupportedFamilies);

public sealed record DriverStatusDto(
    string Id,
    string Name,
    string InstalledVersion,
    string LatestVersion,
    string Description,
    bool IsInstalled,
    bool HasUpdate,
    bool IsInstalling,
    double ProgressPercent,
    bool IsRequiredForEmulation,
    string StatusMessage);

/// <summary>
/// Registry of Windows controller &amp; virtual bus drivers managed by DSFlow's Smart Driver Manager.
/// </summary>
public static class DriverCatalog
{
    public const string ViGEmBusId = "vigembus";
    public const string HidHideId = "hidhide";
    public const string BthPs3Id = "bthps3";

    public static IReadOnlyList<DriverDescriptor> AllDrivers { get; } =
    [
        new(
            Id: ViGEmBusId,
            Name: "ViGEmBus Virtual Gamepad Driver",
            Version: "1.22.0",
            Description: "Required for Xbox 360 / DualShock 4 virtual controller emulation across PlayStation, Xbox, and Nintendo Switch controllers.",
            InstallerUrl: "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe",
            SilentArgs: "/quiet /norestart",
            ServiceName: "ViGEmBus",
            IsRequiredForEmulation: true,
            SupportedFamilies: [ControllerFamily.PlayStation, ControllerFamily.Xbox, ControllerFamily.NintendoSwitch]),

        new(
            Id: HidHideId,
            Name: "HidHide Anti-Double-Input Driver",
            Version: "1.5.230",
            Description: "Optional kernel filter driver that hides physical controllers from games while emulated, eliminating double-input conflicts.",
            InstallerUrl: "https://github.com/nefarius/HidHide/releases/download/v1.5.230/HidHide_1.5.230_x64.exe",
            SilentArgs: "/quiet /norestart",
            ServiceName: "HidHide",
            IsRequiredForEmulation: false,
            SupportedFamilies: [ControllerFamily.PlayStation, ControllerFamily.NintendoSwitch]),

        new(
            Id: BthPs3Id,
            Name: "BthPS3 / Legacy PlayStation Bluetooth Driver",
            Version: "2.10.270",
            Description: "Enables native wireless Bluetooth pairing and input for Sony PS3 DualShock 3 controllers on Windows 10/11.",
            InstallerUrl: "https://github.com/nefarius/BthPS3/releases/download/v2.10.270/BthPS3Setup_x64.msi",
            SilentArgs: "/qn /norestart",
            ServiceName: "BthPS3",
            IsRequiredForEmulation: false,
            SupportedFamilies: [ControllerFamily.PlayStation])
    ];

    public static DriverDescriptor? FindById(string id) =>
        AllDrivers.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
}
