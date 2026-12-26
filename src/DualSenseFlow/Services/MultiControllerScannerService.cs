using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.MultiPlayer;
using HidSharp;

namespace DualSenseFlow.Services;

/// <summary>
/// Scans HID bus for multi-brand controllers (PlayStation DS4/DS3, Xbox Series/One/360/Original,
/// Nintendo Switch Pro/Joy-Con) in parallel with DualSenseHidService so all connected controllers
/// are auto-detected and assigned strict connection-order Player 1..4 slots.
/// </summary>
public sealed class MultiControllerScannerService : IDisposable
{
    private readonly PlayerSlotManager _slotManager;
    private readonly SwitchSpiColorService _switchSpi;
    private readonly object _scanLock = new();
    private readonly HashSet<string> _trackedNonDualSensePaths = new(StringComparer.OrdinalIgnoreCase);

    private CancellationTokenSource? _cts;
    private Task? _scanTask;
    private bool _disposed;

    public event Action<PlayerSlotState>? SecondaryControllerConnected;
    public event Action<int>? SecondaryControllerDisconnected;

    public MultiControllerScannerService(PlayerSlotManager slotManager, SwitchSpiColorService switchSpi)
    {
        _slotManager = slotManager;
        _switchSpi = switchSpi;
    }

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        DeviceList.Local.Changed += OnDeviceListChanged;
        _scanTask = Task.Run(() => ScanLoopAsync(_cts.Token));
    }

    public void TriggerScan()
    {
        if (_disposed || _cts is null || _cts.IsCancellationRequested) return;
        _ = Task.Run(ScanNow);
    }

    private void OnDeviceListChanged(object? sender, DeviceListChangedEventArgs e)
    {
        TriggerScan();
    }

    private async Task ScanLoopAsync(CancellationToken ct)
    {
        ScanNow();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(2000));
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                ScanNow();
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private void ScanNow()
    {
        if (_disposed) return;

        lock (_scanLock)
        {
            try
            {
                var foundPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allHid = DeviceList.Local.GetHidDevices();

                foreach (var dev in allHid)
                {
                    var hw = ControllerCatalog.IdentifyHardware(dev.VendorID, dev.ProductID);
                    if (hw is ControllerHardwareType.None
                        or ControllerHardwareType.DualSense
                        or ControllerHardwareType.DualSenseEdge)
                    {
                        // DualSense & Edge are handled directly by the high-speed DualSenseHidService
                        continue;
                    }

                    // Deduplicate multi-collection HID interfaces by taking the first gamepad-sized interface per product path prefix
                    int maxIn = 0;
                    try { maxIn = dev.GetMaxInputReportLength(); } catch { continue; }
                    if (maxIn < 8) continue;

                    string path = dev.DevicePath;
                    foundPaths.Add(path);

                    if (!_trackedNonDualSensePaths.Contains(path))
                    {
                        var connType = path.Contains("bth", StringComparison.OrdinalIgnoreCase) ||
                                       path.Contains("bluetooth", StringComparison.OrdinalIgnoreCase)
                            ? ConnectionType.Bluetooth
                            : ConnectionType.Usb;

                        var assigned = _slotManager.RegisterConnection(
                            deviceId: path,
                            hardwareType: hw,
                            vendorId: dev.VendorID,
                            productId: dev.ProductID,
                            connectionType: connType,
                            customName: ControllerCatalog.GetDisplayName(hw));

                        if (assigned is not null)
                        {
                            _trackedNonDualSensePaths.Add(path);

                            if (assigned.Capabilities.HasSwitchSpiColors)
                            {
                                var colors = _switchSpi.ReadAndBackupFactoryColors(path, hw);
                                _slotManager.UpdateSwitchColors(assigned.SlotNumber, colors);
                                _switchSpi.SetSwitchPlayerLeds(path, PlayerSlotManager.GetSwitchPlayerLedBitmask(assigned.SlotNumber));
                            }

                            SecondaryControllerConnected?.Invoke(assigned);
                        }
                    }
                }

                // Unregister any disconnected secondary controllers
                var removed = _trackedNonDualSensePaths.Where(p => !foundPaths.Contains(p)).ToList();
                foreach (string gonePath in removed)
                {
                    _trackedNonDualSensePaths.Remove(gonePath);
                    int slotNum = _slotManager.UnregisterConnection(gonePath);
                    if (slotNum > 0)
                    {
                        SecondaryControllerDisconnected?.Invoke(slotNum);
                    }
                }
            }
            catch
            {
                // Never crash background scanner on transient HID enumeration errors
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        DeviceList.Local.Changed -= OnDeviceListChanged;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        try { _cts?.Dispose(); } catch { /* ignore */ }
    }
}
