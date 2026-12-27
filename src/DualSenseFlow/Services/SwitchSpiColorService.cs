using System.IO;
using System.Text.Json;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;
using HidSharp;

namespace DualSenseFlow.Services;

/// <summary>
/// Reads and writes Nintendo Switch Joy-Con &amp; Pro Controller physical shell/button/grip colors
/// directly from/to SPI Flash (0x6050), maintains a permanent per-device factory color backup
/// in %LocalAppData%\DSFlow\switch_color_backups.json, and updates Switch hardware Player 1..4 LEDs.
/// </summary>
public sealed class SwitchSpiColorService
{
    private readonly object _lock = new();
    private readonly string _backupFilePath;
    private Dictionary<string, SwitchControllerColors> _factoryBackups = new(StringComparer.OrdinalIgnoreCase);
    private int _packetCounter;

    public SwitchSpiColorService(string? dataDirectory = null)
    {
        string dir = dataDirectory ?? ProfileStorageService.DefaultDataDirectory;
        Directory.CreateDirectory(dir);
        _backupFilePath = Path.Combine(dir, "switch_color_backups.json");
        LoadBackups();
    }

    /// <summary>
    /// Reads the controller's SPI Flash colors (0x6050) on connect and caches a local factory backup
    /// if no backup exists yet for this device.
    /// </summary>
    public SwitchControllerColors ReadAndBackupFactoryColors(string devicePath, ControllerHardwareType hwType)
    {
        var fallback = SwitchControllerColors.DefaultFor(hwType);
        if (string.IsNullOrWhiteSpace(devicePath))
            return fallback;

        SwitchControllerColors detected = fallback;
        bool wasRead = false;
        try
        {
            var device = DeviceList.Local.GetHidDevices(ControllerCatalog.NintendoVendorId)
                .FirstOrDefault(d => string.Equals(d.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase));

            if (device is not null && device.TryOpen(out HidStream stream))
            {
                using (stream)
                {
                    stream.ReadTimeout = 350;
                    stream.WriteTimeout = 350;

                    byte[] req = SwitchSpiColorProtocol.BuildReadColorsPacket(NextCounter());
                    stream.Write(req);

                    byte[] buf = new byte[Math.Max(64, device.GetMaxInputReportLength())];
                    // Ordinary input reports arrive in between, so skip well past them
                    for (int attempt = 0; attempt < 40; attempt++)
                    {
                        int n = stream.Read(buf, 0, buf.Length);
                        if (n >= 32 && SwitchSpiColorProtocol.TryParseReadColorsReply(buf.AsSpan(0, n), out var parsed))
                        {
                            detected = parsed;
                            wasRead = true;
                            break;
                        }
                    }
                }
            }
        }
        catch
        {
            // Keep default colors if HID device is busy or unavailable
        }

        lock (_lock)
        {
            // Never store the guessed default colors as this controller's "factory" backup
            if (wasRead && !_factoryBackups.ContainsKey(devicePath))
            {
                _factoryBackups[devicePath] = detected;
                SaveBackupsLocked();
            }
        }

        return detected;
    }

    /// <summary>
    /// Writes custom Body, Buttons, Left Grip, and Right Grip colors to Switch SPI Flash 0x6050
    /// so they persist and display on an actual Nintendo Switch console.
    /// </summary>
    public (bool Success, string Message) ApplyColorsToSpiFlash(string devicePath, SwitchControllerColors colors)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
            return (false, "No Nintendo Switch controller connected.");

        try
        {
            var device = DeviceList.Local.GetHidDevices(ControllerCatalog.NintendoVendorId)
                .FirstOrDefault(d => string.Equals(d.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase));

            if (device is null)
                return (false, "Nintendo Switch controller not found on HID bus.");

            if (!device.TryOpen(out HidStream stream))
                return (false, "Could not open Switch controller HID stream (it may be held exclusively by another app).");

            if (!HasBackup(devicePath))
                ReadAndBackupFactoryColors(devicePath, ControllerHardwareType.SwitchProController);

            using (stream)
            {
                stream.WriteTimeout = 500;
                byte[] pkt = SwitchSpiColorProtocol.BuildWriteColorsPacket(NextCounter(), colors);
                stream.Write(pkt);
            }

            return (true, HasBackup(devicePath)
                ? "Custom colors written to SPI Flash (0x6050) — persists on Nintendo Switch!"
                : "Colors written, but the original colors could not be read, so there is no backup for this controller.");
        }
        catch (Exception ex)
        {
            return (false, $"SPI Flash write failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Restores the backed-up factory original colors to SPI Flash with one click.
    /// </summary>
    public (bool Success, SwitchControllerColors RestoredColors, string Message) ResetToFactoryColors(
        string devicePath,
        ControllerHardwareType hwType)
    {
        SwitchControllerColors factory;
        lock (_lock)
        {
            if (!_factoryBackups.TryGetValue(devicePath, out factory!))
            {
                return (false, SwitchControllerColors.DefaultFor(hwType),
                    "No backup of this controller's original colors, so nothing was written.");
            }
        }

        var (ok, msg) = ApplyColorsToSpiFlash(devicePath, factory);
        return (ok, factory, ok ? "Restored backed-up factory colors to SPI Flash." : msg);
    }

    public SwitchControllerColors GetBackedUpFactoryColors(string devicePath, ControllerHardwareType hwType)
    {
        lock (_lock)
        {
            return _factoryBackups.TryGetValue(devicePath, out var saved)
                ? saved
                : SwitchControllerColors.DefaultFor(hwType);
        }
    }

    /// <summary>
    /// Updates hardware Player 1..4 LEDs on a connected Nintendo Switch controller via subcommand 0x30.
    /// </summary>
    public void SetSwitchPlayerLeds(string devicePath, byte ledBitmask)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
            return;

        try
        {
            var device = DeviceList.Local.GetHidDevices(ControllerCatalog.NintendoVendorId)
                .FirstOrDefault(d => string.Equals(d.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase));

            if (device is not null && device.TryOpen(out HidStream stream))
            {
                using (stream)
                {
                    stream.WriteTimeout = 300;
                    stream.Write(SwitchSpiColorProtocol.BuildSetPlayerLedsPacket(NextCounter(), ledBitmask));
                }
            }
        }
        catch
        {
            // Ignore non-fatal LED update failures
        }
    }

    private bool HasBackup(string devicePath)
    {
        lock (_lock) return _factoryBackups.ContainsKey(devicePath);
    }

    private byte NextCounter() => (byte)(Interlocked.Increment(ref _packetCounter) & 0x0F);

    private void LoadBackups()
    {
        try
        {
            if (File.Exists(_backupFilePath))
            {
                string json = File.ReadAllText(_backupFilePath);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, SwitchControllerColors>>(json);
                if (loaded is not null)
                    _factoryBackups = new Dictionary<string, SwitchControllerColors>(loaded, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { /* ignore corrupt backup */ }
    }

    private void SaveBackupsLocked()
    {
        try
        {
            string json = JsonSerializer.Serialize(_factoryBackups, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_backupFilePath, json);
        }
        catch { /* ignore IO errors */ }
    }
}
