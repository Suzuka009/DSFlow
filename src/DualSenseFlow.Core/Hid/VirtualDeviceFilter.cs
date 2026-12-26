namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Strict multi-layer virtual gamepad exclusion filter.
/// Prevents DSFlow from EVER detecting ViGEmBus / Nefarius / ScpVBus / vJoy virtual controllers
/// as physical hardware (even though Virtual DS4 shares Sony VID 0x054C and Virtual Xbox 360 shares Microsoft VID 0x045E),
/// eliminating self-discovery feedback loops and Steam connect/disconnect storms.
/// </summary>
public static class VirtualDeviceFilter
{
    private static readonly string[] BlockedPathTokens =
    [
        "vigem",
        "nefarius",
        "scpvbus",
        "vjoy",
        "vmulti",
        "xvdd",
        "root\\system",
        "root#system",
        "root\\vigem",
        "root#vigem",
        "swd\\hid",
        "swd#hid",
        "virtualgamepad",
        "virtual_gamepad",
        "ds4virtual"
    ];

    private static readonly string[] BlockedTextTokens =
    [
        "vigem",
        "nefarius",
        "scpvbus",
        "vjoy",
        "virtual",
        "emulated"
    ];

    /// <summary>
    /// Returns true when ANY of the device path, PnP parent ID, hardware IDs, manufacturer,
    /// or product name indicates a virtual/emulated controller bus (such as ViGEmBus).
    /// </summary>
    public static bool IsVirtualController(
        string? devicePath,
        string? manufacturer = null,
        string? productName = null,
        string? pnpParentId = null,
        string? hardwareIds = null)
    {
        if (ContainsAnyToken(devicePath, BlockedPathTokens))
            return true;

        if (ContainsAnyToken(pnpParentId, BlockedPathTokens) || ContainsAnyToken(pnpParentId, BlockedTextTokens))
            return true;

        if (ContainsAnyToken(hardwareIds, BlockedPathTokens) || ContainsAnyToken(hardwareIds, BlockedTextTokens))
            return true;

        if (ContainsAnyToken(manufacturer, BlockedTextTokens))
            return true;

        if (ContainsAnyToken(productName, BlockedTextTokens))
            return true;

        return false;
    }

    private static bool ContainsAnyToken(string? input, string[] tokens)
    {
        if (string.IsNullOrWhiteSpace(input))
            return false;

        foreach (string token in tokens)
        {
            if (input.Contains(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
