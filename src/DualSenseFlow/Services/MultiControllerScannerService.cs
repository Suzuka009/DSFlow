using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.MultiPlayer;
using HidSharp;

namespace DualSenseFlow.Services;

/// <summary>
/// Multi-brand physical controller scanner and real-time input reader for:
/// - Nintendo Switch Pro Controller &amp; Joy-Con (L / R / Combined Pair) via HidSharp (Full 0x30 + IMU)
/// - Sony PlayStation DualShock 4 (USB 0x01 / BT 0x11) via HidSharp
/// - Microsoft Xbox (Series X|S, One, 360, Original) via XInputGetState (zero virtual self-echo)
/// Enforces strict ViGEmBus / Nefarius virtual device exclusion, 350ms WM_DEVICECHANGE debounce,
/// and per-device disconnect circuit breaker to guarantee zero connect/disconnect storms.
/// </summary>
public sealed class MultiControllerScannerService : IDisposable
{
    private const uint ErrorSuccess = 0;
    private const int DebounceMs = 350;
    private const int CircuitBreakerMaxTrips = 4;
    private const long CircuitBreakerWindowMs = 10_000;
    private const long CircuitBreakerCooldownMs = 8_000;

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort WButtons;
        public byte BLeftTrigger;
        public byte BRightTrigger;
        public short SThumbLX;
        public short SThumbLY;
        public short SThumbRX;
        public short SThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint DwPacketNumber;
        public XInputGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState14(uint dwUserIndex, out XInputState pState);

    private sealed class ActiveHidReader : IDisposable
    {
        public string DevicePath { get; init; } = string.Empty;
        public ControllerHardwareType HardwareType { get; init; }
        public ConnectionType ConnectionType { get; init; }
        public CancellationTokenSource Cts { get; } = new();
        public HidStream? Stream { get; set; }
        public Task? ReadTask { get; set; }
        public long PacketsReceived;
        public double PollingRateHz;

        public void Dispose()
        {
            try { Cts.Cancel(); } catch { /* ignore */ }
            try { Stream?.Dispose(); } catch { /* ignore */ }
            try { Cts.Dispose(); } catch { /* ignore */ }
        }
    }

    private sealed class CircuitBreakerEntry
    {
        public int TripCount;
        public long WindowStartMs;
        public long CooldownUntilMs;
    }

    private readonly PlayerSlotManager _slotManager;
    private readonly SwitchSpiColorService _switchSpi;
    private readonly Func<bool> _hasActiveVirtualXbox;
    private readonly object _scanLock = new();
    private readonly Dictionary<string, ActiveHidReader> _readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CircuitBreakerEntry> _circuitBreakers = new(StringComparer.OrdinalIgnoreCase);

    private CancellationTokenSource? _cts;
    private Task? _scanTask;
    private Task? _xinputTask;
    private long _pendingDebounceScanAtMs;
    private int _switchCmdCounter;
    private bool _disposed;

    public event Action<PlayerSlotState>? SecondaryControllerConnected;
    public event Action<int>? SecondaryControllerDisconnected;
    public event Action<int, DualSenseInputState>? SecondaryInputReceived;

    public MultiControllerScannerService(
        PlayerSlotManager slotManager,
        SwitchSpiColorService switchSpi,
        Func<bool>? hasActiveVirtualXbox = null)
    {
        _slotManager = slotManager;
        _switchSpi = switchSpi;
        _hasActiveVirtualXbox = hasActiveVirtualXbox ?? (() => false);
    }

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        DeviceList.Local.Changed += OnDeviceListChanged;
        _scanTask = Task.Run(() => ScanLoopAsync(_cts.Token));
        if (OperatingSystem.IsWindows())
        {
            _xinputTask = Task.Run(() => XInputPollLoopAsync(_cts.Token));
        }
    }

    public void TriggerScan()
    {
        if (_disposed || _cts is null || _cts.IsCancellationRequested) return;
        // Coalesce bursty device-change notifications with 350ms debounce
        Interlocked.Exchange(ref _pendingDebounceScanAtMs, Environment.TickCount64 + DebounceMs);
    }

    private void OnDeviceListChanged(object? sender, DeviceListChangedEventArgs e)
    {
        TriggerScan();
    }

    private async Task ScanLoopAsync(CancellationToken ct)
    {
        ScanNow();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        long lastPeriodicScanMs = Environment.TickCount64;

        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                long now = Environment.TickCount64;
                long pending = Interlocked.Read(ref _pendingDebounceScanAtMs);

                if (pending > 0 && now >= pending)
                {
                    Interlocked.Exchange(ref _pendingDebounceScanAtMs, 0);
                    lastPeriodicScanMs = now;
                    ScanNow();
                }
                else if (now - lastPeriodicScanMs >= 2500)
                {
                    lastPeriodicScanMs = now;
                    ScanNow();
                }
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
                long nowMs = Environment.TickCount64;
                var foundPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allHid = DeviceList.Local.GetHidDevices();

                foreach (var dev in allHid)
                {
                    var hw = ControllerCatalog.IdentifyHardware(dev.VendorID, dev.ProductID);
                    if (hw is ControllerHardwareType.None
                        or ControllerHardwareType.DualSense
                        or ControllerHardwareType.DualSenseEdge)
                    {
                        // DualSense & Edge are managed by DualSenseHidService
                        continue;
                    }

                    // CRITICAL: Strictly exclude ALL ViGEmBus / Nefarius / virtual controllers!
                    if (WindowsPnpDeviceInspector.IsVirtualHidDevice(dev))
                        continue;

                    int maxIn;
                    try { maxIn = dev.GetMaxInputReportLength(); } catch { continue; }
                    if (maxIn < 10) continue;

                    string path = dev.DevicePath;
                    foundPaths.Add(path);

                    if (_readers.ContainsKey(path))
                        continue;

                    if (IsCircuitBreakerOpen(path, nowMs))
                        continue;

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

                    if (assigned is null)
                        continue;

                    var reader = new ActiveHidReader
                    {
                        DevicePath = path,
                        HardwareType = hw,
                        ConnectionType = connType
                    };
                    _readers[path] = reader;

                    // Read Switch SPI colors BEFORE starting continuous HID read loop (prevents stream conflict)
                    if (ControllerCatalog.ForHardware(hw).HasSwitchSpiColors)
                    {
                        var colors = _switchSpi.ReadAndBackupFactoryColors(path, hw);
                        _slotManager.UpdateSwitchHalfColor(path, colors);
                        _switchSpi.SetSwitchPlayerLeds(path, PlayerSlotManager.GetSwitchPlayerLedBitmask(assigned.SlotNumber));
                    }

                    // Start live input reader for Switch & DualShock 4 (Xbox uses XInput loop below)
                    if (ControllerCatalog.GetFamily(hw) is ControllerFamily.NintendoSwitch or ControllerFamily.PlayStation)
                    {
                        StartHidReaderThread(dev, reader);
                    }

                    SecondaryControllerConnected?.Invoke(assigned);
                }

                // Cleanly disconnect any removed physical HID controllers
                var removedPaths = _readers.Keys.Where(p => !foundPaths.Contains(p)).ToList();
                foreach (string gonePath in removedPaths)
                {
                    RemoveReaderLocked(gonePath, tripBreaker: false);
                }
            }
            catch
            {
                // Never crash scanner on transient HID enumeration errors
            }
        }
    }

    private void StartHidReaderThread(HidDevice dev, ActiveHidReader reader)
    {
        if (!dev.TryOpen(out HidStream? stream) || stream is null)
            return;

        reader.Stream = stream;
        stream.ReadTimeout = 300;
        stream.WriteTimeout = 300;

        // Switch controllers default to low-rate 0x3F mode; immediately enable Full 60Hz Standard (0x30) + IMU
        if (ControllerCatalog.GetFamily(reader.HardwareType) == ControllerFamily.NintendoSwitch)
        {
            try
            {
                stream.Write(UniversalHidInputParser.BuildSwitchSetFullReportModePacket(NextSwitchCounter()));
                stream.Write(UniversalHidInputParser.BuildSwitchEnableImuPacket(NextSwitchCounter(), true));
            }
            catch { /* continue with fallback 0x3F parsing */ }
        }

        int maxIn = Math.Max(64, dev.GetMaxInputReportLength());
        var ct = reader.Cts.Token;

        reader.ReadTask = Task.Run(() =>
        {
            var buf = new byte[maxIn];
            long windowStart = Stopwatch.GetTimestamp();
            int windowCount = 0;

            while (!ct.IsCancellationRequested && !_disposed)
            {
                int n;
                try
                {
                    n = stream.Read(buf, 0, buf.Length);
                }
                catch (TimeoutException)
                {
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (IOException)
                {
                    OnReaderStreamFailed(reader.DevicePath);
                    break;
                }
                catch
                {
                    OnReaderStreamFailed(reader.DevicePath);
                    break;
                }

                if (n <= 0) continue;

                long nowTicks = Stopwatch.GetTimestamp();
                bool parsed;
                DualSenseInputState input;

                if (ControllerCatalog.GetFamily(reader.HardwareType) == ControllerFamily.NintendoSwitch)
                {
                    parsed = UniversalHidInputParser.TryParseNintendoSwitch(buf.AsSpan(0, n), reader.HardwareType, nowTicks, out input);
                }
                else
                {
                    parsed = UniversalHidInputParser.TryParseDualShock4(buf.AsSpan(0, n), reader.ConnectionType, nowTicks, out input);
                }

                if (!parsed) continue;

                long totalPkts = Interlocked.Increment(ref reader.PacketsReceived);
                windowCount++;
                double elapsedSec = (nowTicks - windowStart) / (double)Stopwatch.Frequency;
                if (elapsedSec >= 0.5)
                {
                    reader.PollingRateHz = Math.Round(windowCount / elapsedSec, 1);
                    windowStart = nowTicks;
                    windowCount = 0;
                }

                _slotManager.UpdateDeviceInput(reader.DevicePath, input, totalPkts, reader.PollingRateHz);

                int slotNum = _slotManager.FindSlotNumberByDeviceId(reader.DevicePath);
                if (slotNum > 0)
                {
                    var slot = _slotManager.GetSlot(slotNum);
                    if (slot is not null)
                    {
                        SecondaryInputReceived?.Invoke(slotNum, slot.LatestInput);
                    }
                }
            }
        }, ct);
    }

    private void OnReaderStreamFailed(string devicePath)
    {
        lock (_scanLock)
        {
            RemoveReaderLocked(devicePath, tripBreaker: true);
        }
    }

    private void RemoveReaderLocked(string devicePath, bool tripBreaker)
    {
        if (_readers.TryGetValue(devicePath, out var reader))
        {
            _readers.Remove(devicePath);
            reader.Dispose();
        }

        if (tripBreaker)
        {
            RecordCircuitBreakerTrip(devicePath);
        }

        int removedSlot = _slotManager.UnregisterConnection(devicePath);
        if (removedSlot > 0)
        {
            SecondaryControllerDisconnected?.Invoke(removedSlot);
        }
    }

    /// <summary>
    /// Polls physical Xbox controllers via XInputGetState (125Hz) so Xbox Series X|S, Xbox One,
    /// and Xbox 360 controllers animate the Live Visualizer and Stick Drift Tester cleanly.
    /// Strictly skips polling when DSFlow has an active ViGEm virtual Xbox 360 target to avoid self-echo.
    /// </summary>
    private async Task XInputPollLoopAsync(CancellationToken ct)
    {
        var packets = new long[4];
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(8));

        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (_hasActiveVirtualXbox())
                    continue;

                var slots = _slotManager.GetAllSlotsSnapshot();
                uint xIndex = 0;
                foreach (var s in slots)
                {
                    if (!s.IsConnected || s.Family != ControllerFamily.Xbox)
                        continue;

                    if (xIndex >= 4) break;
                    try
                    {
                        if (XInputGetState14(xIndex, out var xState) == ErrorSuccess)
                        {
                            long nowTicks = Stopwatch.GetTimestamp();
                            var gp = xState.Gamepad;
                            ushort btn = gp.WButtons;

                            var input = new DualSenseInputState
                            {
                                LeftStickX = ScaleXboxAxis(gp.SThumbLX, invert: false),
                                LeftStickY = ScaleXboxAxis(gp.SThumbLY, invert: true),
                                RightStickX = ScaleXboxAxis(gp.SThumbRX, invert: false),
                                RightStickY = ScaleXboxAxis(gp.SThumbRY, invert: true),
                                L2Trigger = gp.BLeftTrigger,
                                R2Trigger = gp.BRightTrigger,
                                DPad = UniversalHidInputParser.ResolveDPad(
                                    (btn & 0x0001) != 0, (btn & 0x0002) != 0, (btn & 0x0004) != 0, (btn & 0x0008) != 0),
                                Options = (btn & 0x0010) != 0, // Start / Menu
                                Create = (btn & 0x0020) != 0,  // Back / View
                                L3 = (btn & 0x0040) != 0,
                                R3 = (btn & 0x0080) != 0,
                                L1 = (btn & 0x0100) != 0,
                                R1 = (btn & 0x0200) != 0,
                                Cross = (btn & 0x1000) != 0,    // A
                                Circle = (btn & 0x2000) != 0,   // B
                                Square = (btn & 0x4000) != 0,   // X
                                Triangle = (btn & 0x8000) != 0, // Y
                                L2Button = gp.BLeftTrigger > 20,
                                R2Button = gp.BRightTrigger > 20,
                                BatteryPercent = 100,
                                ChargingState = BatteryChargingState.Unknown,
                                IsFullReport = true,
                                ReceivedTimestampTicks = nowTicks
                            };

                            packets[xIndex]++;
                            _slotManager.UpdateDeviceInput(s.DeviceId, input, packets[xIndex], 125.0);
                            SecondaryInputReceived?.Invoke(s.SlotNumber, input);
                        }
                    }
                    catch { /* xinput dll unavailable or port inactive */ }

                    xIndex++;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private static byte ScaleXboxAxis(short raw, bool invert)
    {
        double norm = Math.Clamp(raw / 32767.0, -1.0, 1.0);
        if (invert) norm = -norm;
        return (byte)Math.Clamp((int)Math.Round((norm + 1.0) * 127.5), 0, 255);
    }

    private bool IsCircuitBreakerOpen(string path, long nowMs) =>
        _circuitBreakers.TryGetValue(path, out var entry) && nowMs < entry.CooldownUntilMs;

    private void RecordCircuitBreakerTrip(string path)
    {
        long nowMs = Environment.TickCount64;
        var entry = _circuitBreakers.GetOrAdd(path, _ => new CircuitBreakerEntry { WindowStartMs = nowMs });
        if (nowMs - entry.WindowStartMs > CircuitBreakerWindowMs)
        {
            entry.WindowStartMs = nowMs;
            entry.TripCount = 1;
        }
        else
        {
            entry.TripCount++;
            if (entry.TripCount >= CircuitBreakerMaxTrips)
            {
                entry.CooldownUntilMs = nowMs + CircuitBreakerCooldownMs;
                entry.TripCount = 0;
            }
        }
    }

    private byte NextSwitchCounter() => (byte)(Interlocked.Increment(ref _switchCmdCounter) & 0x0F);

    /// <summary>
    /// Re-sends the Switch Player LED subcommand (0x30) to all active Nintendo Switch HID readers
    /// after slot reordering or Joy-Con Pair split/combine.
    /// </summary>
    public void RefreshAllSwitchPlayerLeds()
    {
        List<ActiveHidReader> snapshot;
        lock (_scanLock)
        {
            snapshot = _readers.Values.ToList();
        }

        foreach (var reader in snapshot)
        {
            if (ControllerCatalog.GetFamily(reader.HardwareType) != ControllerFamily.NintendoSwitch)
                continue;

            int slotNum = _slotManager.FindSlotNumberByDeviceId(reader.DevicePath);
            if (slotNum is < 1 or > PlayerSlotManager.MaxSlots)
                continue;

            try
            {
                if (reader.Stream is not null)
                {
                    var ledCmd = SwitchSpiColorProtocol.BuildSetPlayerLedsPacket(
                        NextSwitchCounter(), PlayerSlotManager.GetSwitchPlayerLedBitmask(slotNum));
                    reader.Stream.Write(ledCmd, 0, ledCmd.Length);
                }
            }
            catch { /* ignore transient disconnect */ }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        DeviceList.Local.Changed -= OnDeviceListChanged;
        try { _cts?.Cancel(); } catch { /* ignore */ }

        lock (_scanLock)
        {
            foreach (var reader in _readers.Values)
            {
                reader.Dispose();
            }
            _readers.Clear();
        }

        try { _cts?.Dispose(); } catch { /* ignore */ }
    }
}
