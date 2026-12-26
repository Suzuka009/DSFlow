namespace DualSenseFlow.Core.Models;

public enum ControllerFamily
{
    Unknown = 0,
    PlayStation = 1,
    Xbox = 2,
    NintendoSwitch = 3
}

public enum ControllerHardwareType
{
    None = 0,

    // PlayStation
    DualSense = 1,
    DualSenseEdge = 2,
    DualShock4 = 3,
    DualShock3 = 4,
    DualShock2 = 5,
    PlayStation1 = 6,

    // Xbox
    XboxSeriesXS = 10,
    XboxOne = 11,
    Xbox360 = 12,
    XboxOriginal = 13,

    // Nintendo Switch
    SwitchProController = 20,
    SwitchJoyConLeft = 21,
    SwitchJoyConRight = 22,
    SwitchJoyConDual = 23
}

/// <summary>
/// Expanded manufacturer-grouped emulation target modes.
/// </summary>
public enum EmulationTargetMode
{
    Off = 0,

    // PlayStation
    Ps5DualSense = 1,
    Ps4DualShock4 = 2,
    Ps3 = 3,
    Ps2 = 4,
    Ps1 = 5,

    // Xbox
    XboxSeriesXS = 10,
    XboxOne = 11,
    Xbox360 = 12,
    XboxOriginal = 13,

    // Nintendo Switch
    SwitchJoyConLeft = 20,
    SwitchJoyConRight = 21,
    SwitchJoyConDual = 22,
    SwitchProController = 23
}

public sealed record ControllerCapabilities(
    bool HasLightbar,
    bool HasAdaptiveTriggers,
    bool HasTouchpad,
    bool HasGyro,
    bool HasPlayerLeds,
    bool HasBackButtons,
    bool HasSwitchSpiColors,
    bool HasHdRumble,
    bool HasImpulseTriggers,
    bool HasRumble)
{
    public static ControllerCapabilities None => new(
        false, false, false, false, false, false, false, false, false, false);

    public static ControllerCapabilities ForHardware(ControllerHardwareType type) => type switch
    {
        ControllerHardwareType.DualSense => new(
            HasLightbar: true, HasAdaptiveTriggers: true, HasTouchpad: true, HasGyro: true,
            HasPlayerLeds: true, HasBackButtons: false, HasSwitchSpiColors: false,
            HasHdRumble: false, HasImpulseTriggers: false, HasRumble: true),

        ControllerHardwareType.DualSenseEdge => new(
            HasLightbar: true, HasAdaptiveTriggers: true, HasTouchpad: true, HasGyro: true,
            HasPlayerLeds: true, HasBackButtons: true, HasSwitchSpiColors: false,
            HasHdRumble: false, HasImpulseTriggers: false, HasRumble: true),

        ControllerHardwareType.DualShock4 => new(
            HasLightbar: true, HasAdaptiveTriggers: false, HasTouchpad: true, HasGyro: true,
            HasPlayerLeds: false, HasBackButtons: false, HasSwitchSpiColors: false,
            HasHdRumble: false, HasImpulseTriggers: false, HasRumble: true),

        ControllerHardwareType.DualShock3 or ControllerHardwareType.DualShock2 or ControllerHardwareType.PlayStation1 => new(
            HasLightbar: false, HasAdaptiveTriggers: false, HasTouchpad: false, HasGyro: type == ControllerHardwareType.DualShock3,
            HasPlayerLeds: type == ControllerHardwareType.DualShock3, HasBackButtons: false, HasSwitchSpiColors: false,
            HasHdRumble: false, HasImpulseTriggers: false, HasRumble: type != ControllerHardwareType.PlayStation1),

        ControllerHardwareType.XboxSeriesXS or ControllerHardwareType.XboxOne => new(
            HasLightbar: false, HasAdaptiveTriggers: false, HasTouchpad: false, HasGyro: false,
            HasPlayerLeds: false, HasBackButtons: false, HasSwitchSpiColors: false,
            HasHdRumble: false, HasImpulseTriggers: true, HasRumble: true),

        ControllerHardwareType.Xbox360 or ControllerHardwareType.XboxOriginal => new(
            HasLightbar: false, HasAdaptiveTriggers: false, HasTouchpad: false, HasGyro: false,
            HasPlayerLeds: type == ControllerHardwareType.Xbox360, HasBackButtons: false, HasSwitchSpiColors: false,
            HasHdRumble: false, HasImpulseTriggers: false, HasRumble: true),

        ControllerHardwareType.SwitchProController or
        ControllerHardwareType.SwitchJoyConLeft or
        ControllerHardwareType.SwitchJoyConRight or
        ControllerHardwareType.SwitchJoyConDual => new(
            HasLightbar: false, HasAdaptiveTriggers: false, HasTouchpad: false, HasGyro: true,
            HasPlayerLeds: true, HasBackButtons: false, HasSwitchSpiColors: true,
            HasHdRumble: true, HasImpulseTriggers: false, HasRumble: true),

        _ => None
    };
}

public sealed record EmulationTargetDescriptor(
    EmulationTargetMode Mode,
    ControllerFamily Group,
    string DisplayName,
    string ShortBadge,
    string Description,
    VirtualControllerMode UnderlyingViGEmTarget)
{
    public override string ToString() => DisplayName;
}

public sealed record SwitchControllerColors(
    string BodyHex,
    string ButtonsHex,
    string LeftGripHex,
    string RightGripHex)
{
    public static SwitchControllerColors DefaultProController => new("#2D2D30", "#E6E6EA", "#232326", "#232326");
    public static SwitchControllerColors DefaultJoyConLeft => new("#0AB9E6", "#1E1E22", "#0AB9E6", "#0AB9E6");
    public static SwitchControllerColors DefaultJoyConRight => new("#FF3C28", "#1E1E22", "#FF3C28", "#FF3C28");
    public static SwitchControllerColors DefaultJoyConDual => new("#0AB9E6", "#1E1E22", "#0AB9E6", "#FF3C28");

    public static SwitchControllerColors DefaultFor(ControllerHardwareType hw) => hw switch
    {
        ControllerHardwareType.SwitchJoyConLeft => DefaultJoyConLeft,
        ControllerHardwareType.SwitchJoyConRight => DefaultJoyConRight,
        ControllerHardwareType.SwitchJoyConDual => DefaultJoyConDual,
        _ => DefaultProController
    };
}

/// <summary>
/// Central hardware identification, family/capability lookup, and grouped emulation target catalog.
/// </summary>
public static class ControllerCatalog
{
    public const int SonyVendorId = 0x054C;
    public const int MicrosoftVendorId = 0x045E;
    public const int NintendoVendorId = 0x057E;

    public static IReadOnlyList<EmulationTargetDescriptor> AllEmulationTargets { get; } =
    [
        new(EmulationTargetMode.Off, ControllerFamily.Unknown, "Off (Native Only)", "OFF", "No virtual gamepad attached in Windows.", VirtualControllerMode.Off),

        // PlayStation
        new(EmulationTargetMode.Ps5DualSense, ControllerFamily.PlayStation, "PS5 — DualSense / Edge", "PS5", "PlayStation 5 layout via DualShock 4 / PlayStation bridge.", VirtualControllerMode.DualShock4),
        new(EmulationTargetMode.Ps4DualShock4, ControllerFamily.PlayStation, "PS4 — DualShock 4", "PS4", "Native ViGEm DualShock 4 with PlayStation prompts & touchpad.", VirtualControllerMode.DualShock4),
        new(EmulationTargetMode.Ps3, ControllerFamily.PlayStation, "PS3 — DualShock 3", "PS3", "PlayStation 3 compatibility mapping via PlayStation virtual bus.", VirtualControllerMode.DualShock4),
        new(EmulationTargetMode.Ps2, ControllerFamily.PlayStation, "PS2 — DualShock 2", "PS2", "Classic PlayStation 2 dual-analog mapping for emulators.", VirtualControllerMode.DualShock4),
        new(EmulationTargetMode.Ps1, ControllerFamily.PlayStation, "PS1 — PlayStation Classic", "PS1", "Classic PlayStation 1 digital/analog mapping.", VirtualControllerMode.DualShock4),

        // Xbox
        new(EmulationTargetMode.XboxSeriesXS, ControllerFamily.Xbox, "Xbox Series X|S", "XSX", "Modern XInput mapping tuned for Xbox Series X|S titles.", VirtualControllerMode.Xbox360),
        new(EmulationTargetMode.XboxOne, ControllerFamily.Xbox, "Xbox One", "XONE", "Standard XInput mapping for Xbox One / PC Game Pass games.", VirtualControllerMode.Xbox360),
        new(EmulationTargetMode.Xbox360, ControllerFamily.Xbox, "Xbox 360 (XInput)", "X360", "Universal PC XInput virtual gamepad over USB & Bluetooth.", VirtualControllerMode.Xbox360),
        new(EmulationTargetMode.XboxOriginal, ControllerFamily.Xbox, "Original Xbox (Duke / S)", "XBOX", "Classic Xbox mapping for retro PC ports and emulators.", VirtualControllerMode.Xbox360),

        // Nintendo Switch
        new(EmulationTargetMode.SwitchProController, ControllerFamily.NintendoSwitch, "Switch Pro Controller", "PRO", "Nintendo Switch Pro mapping (A/B & X/Y layout) via virtual bridge.", VirtualControllerMode.Xbox360),
        new(EmulationTargetMode.SwitchJoyConDual, ControllerFamily.NintendoSwitch, "Joy-Con (Dual Pair)", "JC-LR", "Combined Left + Right Joy-Con dual-stick mapping.", VirtualControllerMode.Xbox360),
        new(EmulationTargetMode.SwitchJoyConLeft, ControllerFamily.NintendoSwitch, "Joy-Con (Left)", "JC-L", "Single Left Joy-Con sideways or split mapping.", VirtualControllerMode.Xbox360),
        new(EmulationTargetMode.SwitchJoyConRight, ControllerFamily.NintendoSwitch, "Joy-Con (Right)", "JC-R", "Single Right Joy-Con sideways or split mapping.", VirtualControllerMode.Xbox360)
    ];

    public static IReadOnlyList<EmulationTargetDescriptor> PlayStationTargets =>
        AllEmulationTargets.Where(t => t.Group == ControllerFamily.PlayStation).ToList();

    public static IReadOnlyList<EmulationTargetDescriptor> XboxTargets =>
        AllEmulationTargets.Where(t => t.Group == ControllerFamily.Xbox).ToList();

    public static IReadOnlyList<EmulationTargetDescriptor> NintendoSwitchTargets =>
        AllEmulationTargets.Where(t => t.Group == ControllerFamily.NintendoSwitch).ToList();

    public static EmulationTargetDescriptor GetDescriptor(EmulationTargetMode mode) =>
        AllEmulationTargets.FirstOrDefault(t => t.Mode == mode) ?? AllEmulationTargets[0];

    public static ControllerCapabilities ForHardware(ControllerHardwareType type) =>
        ControllerCapabilities.ForHardware(type);

    public static ControllerHardwareType IdentifyHardware(int vendorId, int productId)
    {
        if (vendorId == SonyVendorId)
        {
            return productId switch
            {
                0x0CE6 => ControllerHardwareType.DualSense,
                0x0DF2 => ControllerHardwareType.DualSenseEdge,
                0x05C4 or 0x09CC or 0x0BA0 => ControllerHardwareType.DualShock4,
                0x0268 => ControllerHardwareType.DualShock3,
                0x0003 or 0x0004 => ControllerHardwareType.DualShock2,
                _ => ControllerHardwareType.None
            };
        }

        if (vendorId == MicrosoftVendorId)
        {
            return productId switch
            {
                0x0B12 or 0x0B13 or 0x0B20 or 0x0B22 => ControllerHardwareType.XboxSeriesXS,
                0x02D1 or 0x02DD or 0x02E3 or 0x02EA or 0x02FD or 0x0B00 or 0x0B05 => ControllerHardwareType.XboxOne,
                0x028E or 0x028F or 0x0291 or 0x0719 => ControllerHardwareType.Xbox360,
                0x0202 or 0x0285 or 0x0287 or 0x0289 => ControllerHardwareType.XboxOriginal,
                _ => ControllerHardwareType.None
            };
        }

        if (vendorId == NintendoVendorId)
        {
            return productId switch
            {
                0x2009 => ControllerHardwareType.SwitchProController,
                0x2006 => ControllerHardwareType.SwitchJoyConLeft,
                0x2007 => ControllerHardwareType.SwitchJoyConRight,
                0x200E => ControllerHardwareType.SwitchJoyConDual,
                _ => ControllerHardwareType.None
            };
        }

        return ControllerHardwareType.None;
    }

    public static ControllerFamily GetFamily(ControllerHardwareType type) => type switch
    {
        ControllerHardwareType.DualSense or
        ControllerHardwareType.DualSenseEdge or
        ControllerHardwareType.DualShock4 or
        ControllerHardwareType.DualShock3 or
        ControllerHardwareType.DualShock2 or
        ControllerHardwareType.PlayStation1 => ControllerFamily.PlayStation,

        ControllerHardwareType.XboxSeriesXS or
        ControllerHardwareType.XboxOne or
        ControllerHardwareType.Xbox360 or
        ControllerHardwareType.XboxOriginal => ControllerFamily.Xbox,

        ControllerHardwareType.SwitchProController or
        ControllerHardwareType.SwitchJoyConLeft or
        ControllerHardwareType.SwitchJoyConRight or
        ControllerHardwareType.SwitchJoyConDual => ControllerFamily.NintendoSwitch,

        _ => ControllerFamily.Unknown
    };

    public static string GetDisplayName(ControllerHardwareType type) => type switch
    {
        ControllerHardwareType.DualSense => "PS5 DualSense",
        ControllerHardwareType.DualSenseEdge => "PS5 DualSense Edge",
        ControllerHardwareType.DualShock4 => "PS4 DualShock 4",
        ControllerHardwareType.DualShock3 => "PS3 DualShock 3",
        ControllerHardwareType.DualShock2 => "PS2 DualShock 2",
        ControllerHardwareType.PlayStation1 => "PlayStation 1 Controller",
        ControllerHardwareType.XboxSeriesXS => "Xbox Series X|S",
        ControllerHardwareType.XboxOne => "Xbox One Controller",
        ControllerHardwareType.Xbox360 => "Xbox 360 Controller",
        ControllerHardwareType.XboxOriginal => "Original Xbox Controller",
        ControllerHardwareType.SwitchProController => "Switch Pro Controller",
        ControllerHardwareType.SwitchJoyConLeft => "Nintendo Joy-Con (L)",
        ControllerHardwareType.SwitchJoyConRight => "Nintendo Joy-Con (R)",
        ControllerHardwareType.SwitchJoyConDual => "Nintendo Joy-Con Pair",
        _ => "No Controller"
    };

    public static EmulationTargetMode GetDefaultEmulationTarget(ControllerHardwareType type) => type switch
    {
        ControllerHardwareType.None => EmulationTargetMode.Off,
        ControllerHardwareType.DualSense or ControllerHardwareType.DualSenseEdge => EmulationTargetMode.Ps5DualSense,
        ControllerHardwareType.DualShock4 => EmulationTargetMode.Ps4DualShock4,
        ControllerHardwareType.DualShock3 => EmulationTargetMode.Ps3,
        ControllerHardwareType.DualShock2 => EmulationTargetMode.Ps2,
        ControllerHardwareType.PlayStation1 => EmulationTargetMode.Ps1,
        ControllerHardwareType.XboxSeriesXS => EmulationTargetMode.XboxSeriesXS,
        ControllerHardwareType.XboxOne => EmulationTargetMode.XboxOne,
        ControllerHardwareType.Xbox360 => EmulationTargetMode.Xbox360,
        ControllerHardwareType.XboxOriginal => EmulationTargetMode.XboxOriginal,
        ControllerHardwareType.SwitchProController => EmulationTargetMode.SwitchProController,
        ControllerHardwareType.SwitchJoyConLeft => EmulationTargetMode.SwitchJoyConLeft,
        ControllerHardwareType.SwitchJoyConRight => EmulationTargetMode.SwitchJoyConRight,
        ControllerHardwareType.SwitchJoyConDual => EmulationTargetMode.SwitchJoyConDual,
        _ => EmulationTargetMode.Off
    };

    public static VirtualControllerMode ToUnderlyingViGEmMode(EmulationTargetMode mode) =>
        GetDescriptor(mode).UnderlyingViGEmTarget;

    public static EmulationTargetMode FromLegacyViGEmMode(VirtualControllerMode mode) => mode switch
    {
        VirtualControllerMode.Xbox360 => EmulationTargetMode.Xbox360,
        VirtualControllerMode.DualShock4 => EmulationTargetMode.Ps4DualShock4,
        _ => EmulationTargetMode.Off
    };

    public static string GetPackIdForFamily(ControllerFamily family) => family switch
    {
        ControllerFamily.PlayStation => "playstation-pack",
        ControllerFamily.Xbox => "xbox-pack",
        ControllerFamily.NintendoSwitch => "nintendo-switch-pack",
        _ => "playstation-pack"
    };

    public static bool IsNintendoSwapFaceLayout(EmulationTargetMode target) =>
        target is EmulationTargetMode.SwitchProController
            or EmulationTargetMode.SwitchJoyConDual
            or EmulationTargetMode.SwitchJoyConLeft
            or EmulationTargetMode.SwitchJoyConRight;
}
