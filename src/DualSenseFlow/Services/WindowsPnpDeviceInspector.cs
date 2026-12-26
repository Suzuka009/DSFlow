using System.Runtime.InteropServices;
using DualSenseFlow.Core.Hid;
using HidSharp;

namespace DualSenseFlow.Services;

/// <summary>
/// Inspects Windows PnP Device Nodes (via cfgmgr32.dll) along with HID DevicePath, Manufacturer,
/// and ProductName to strictly identify and exclude ViGEmBus / Nefarius / virtual gamepads.
/// Never relies solely on VID/PID (since Virtual DS4 shares Sony VID 0x054C).
/// </summary>
public static class WindowsPnpDeviceInspector
{
    private const uint CrSuccess = 0x00000000;
    private const uint CmLocateDevNodeNormal = 0x00000000;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_IDW(uint dnDevInst, char[] buffer, int bufferLen, uint ulFlags);

    /// <summary>
    /// Returns true if the HID device is a virtual/emulated controller (e.g., ViGEmBus DS4 or Xbox 360)
    /// and MUST be completely ignored by DSFlow's physical controller scanners.
    /// </summary>
    public static bool IsVirtualHidDevice(HidDevice device)
    {
        if (device is null) return true;

        string path = device.DevicePath ?? string.Empty;
        string? manufacturer = null;
        string? product = null;
        try { manufacturer = device.GetManufacturer(); } catch { /* ignore */ }
        try { product = device.GetProductName(); } catch { /* ignore */ }

        if (VirtualDeviceFilter.IsVirtualController(path, manufacturer, product))
            return true;

        if (!OperatingSystem.IsWindows())
            return false;

        // Walk up the Windows PnP Device Tree (up to 4 parent levels) to catch ViGEmBus / ROOT\SYSTEM parents
        string? instanceId = ExtractPnpInstanceIdFromDevicePath(path);
        if (!string.IsNullOrWhiteSpace(instanceId))
        {
            string? ancestorIds = CollectPnpAncestorChain(instanceId);
            if (VirtualDeviceFilter.IsVirtualController(path, manufacturer, product, pnpParentId: ancestorIds, hardwareIds: instanceId))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Extracts the Windows PnP Device Instance ID from a Win32 HID symbolic link path
    /// (e.g. \\?\hid#vid_054c&pid_05c4#7&123456&0&0000#{4d1e55b2-...} -> HID\VID_054C&PID_05C4\7&123456&0&0000).
    /// </summary>
    public static string? ExtractPnpInstanceIdFromDevicePath(string? devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
            return null;

        string s = devicePath;
        if (s.StartsWith(@"\\?\", StringComparison.Ordinal))
            s = s[4..];

        int guidIdx = s.IndexOf("#{", StringComparison.Ordinal);
        if (guidIdx > 0)
            s = s[..guidIdx];

        return s.Replace('#', '\\');
    }

    private static string? CollectPnpAncestorChain(string instanceId)
    {
        try
        {
            if (CM_Locate_DevNodeW(out uint devInst, instanceId, CmLocateDevNodeNormal) != CrSuccess)
                return null;

            var parts = new List<string>(5) { instanceId };
            char[] buf = new char[512];
            uint current = devInst;

            for (int depth = 0; depth < 4; depth++)
            {
                if (CM_Get_Parent(out uint parent, current, 0) != CrSuccess || parent == 0)
                    break;

                if (CM_Get_Device_IDW(parent, buf, buf.Length, 0) == CrSuccess)
                {
                    int nul = Array.IndexOf(buf, '\0');
                    string id = nul >= 0 ? new string(buf, 0, nul) : new string(buf);
                    if (!string.IsNullOrWhiteSpace(id))
                        parts.Add(id);
                }
                current = parent;
            }

            return string.Join(" | ", parts);
        }
        catch
        {
            return null;
        }
    }
}
