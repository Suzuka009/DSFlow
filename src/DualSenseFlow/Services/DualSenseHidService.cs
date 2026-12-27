using System.Diagnostics;
using System.IO;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using HidSharp;

namespace DualSenseFlow.Services;

public sealed record ControllerConnectionInfo(
    bool IsConnected,
    ConnectionType ConnectionType,
    int ProductId,
    string ControllerName,
    string DevicePath,
    string MacAddress,
    int MaxInputReportLength,
    int MaxOutputReportLength)
{
    public static ControllerConnectionInfo Disconnected => new(
        false, ConnectionType.Disconnected, 0, "No Controller", string.Empty, string.Empty, 0, 0);
}

/// <summary>
/// Manages direct USB & Bluetooth HID communication with Sony DualSense (0x0CE6)
/// and DualSense Edge (0x0DF2) controllers using HidSharp.
/// Features automatic hotplug/reconnection, Bluetooth Enhanced 0x31 activation,
/// IMU calibration, and a serialized full-state-cached output report writer.
/// </summary>
public sealed class DualSenseHidService : IDisposable
{
    private readonly object _streamLock = new();
    private readonly object _outputLock = new();
    private readonly DualSenseOutputState _cachedOutput = new();
    private readonly byte[] _outputBuffer = new byte[DualSenseConstants.OutputReportSizeBt];

    private HidDevice? _activeDevice;
    private HidStream? _activeStream;
    private CancellationTokenSource? _serviceCts;
    private CancellationTokenSource? _readCts;
    private Task? _supervisorTask;
    private Task? _readTask;

    private byte _btSeq;
    private RgbColor? _lastSentLightbar;
    private (byte Left, byte Right)? _lastSentRumble;
    private int _maxOutputReportLength = DualSenseConstants.OutputReportMinSizeUsb;
    private ImuCalibration _imuCalibration = ImuCalibration.CreateDefault();

    // Gyro user zero-bias sampling state
    private volatile bool _isCalibratingGyro;
    private int _gyroCalSamplesRemaining;
    private double _gyroCalPitchSum;
    private double _gyroCalYawSum;
    private double _gyroCalRollSum;
    private int _gyroCalTotalSamples;

    // Diagnostics counters
    private long _packetsReceived;
    private long _packetsSent;
    private double _pollingRateHz;
    private long _rateWindowStartTicks;
    private int _rateWindowPackets;
    private long _lastBtUpgradeAttemptMs;

    private bool _disposed;

    public ControllerConnectionInfo ConnectionInfo { get; private set; } = ControllerConnectionInfo.Disconnected;
    public DualSenseInputState LatestInput { get; private set; } = DualSenseInputState.Neutral;
    public bool IsConnected => ConnectionInfo.IsConnected;
    public ConnectionType ConnectionType => ConnectionInfo.ConnectionType;
    public long PacketsReceived => Interlocked.Read(ref _packetsReceived);
    public long PacketsSent => Interlocked.Read(ref _packetsSent);
    public double PollingRateHz => _pollingRateHz;
    public bool IsCalibratingGyro => _isCalibratingGyro;

    public event Action<ControllerConnectionInfo>? ConnectionChanged;
    public event Action<DualSenseInputState>? InputReceived;
    public event Action? GyroCalibrationCompleted;

    private long _pendingDebounceScanAtMs;
    private int _rapidDisconnectCount;
    private long _rapidDisconnectWindowStartMs;
    private long _reconnectCooldownUntilMs;

    public void Start()
    {
        if (_serviceCts is not null)
            return;

        _serviceCts = new CancellationTokenSource();
        DeviceList.Local.Changed += OnDeviceListChanged;
        _supervisorTask = Task.Run(() => SupervisorLoopAsync(_serviceCts.Token));
    }

    public void TriggerReconnectScan()
    {
        if (_disposed || _serviceCts is null || _serviceCts.IsCancellationRequested)
            return;

        Interlocked.Exchange(ref _reconnectCooldownUntilMs, 0);
        Interlocked.Exchange(ref _pendingDebounceScanAtMs, Environment.TickCount64 + 150);
    }

    private void OnDeviceListChanged(object? sender, DeviceListChangedEventArgs e)
    {
        if (_disposed || _serviceCts is null || _serviceCts.IsCancellationRequested)
            return;

        if (!IsConnected)
        {
            // Debounce WM_DEVICECHANGE bursts by 350ms to avoid connect/disconnect storms
            Interlocked.Exchange(ref _pendingDebounceScanAtMs, Environment.TickCount64 + 350);
        }
    }

    private async Task SupervisorLoopAsync(CancellationToken ct)
    {
        // Initial scan immediately on boot
        TryConnectIfDisconnected();

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        long lastPeriodicMs = Environment.TickCount64;
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                long now = Environment.TickCount64;
                long pending = Interlocked.Read(ref _pendingDebounceScanAtMs);

                if (pending > 0 && now >= pending)
                {
                    Interlocked.Exchange(ref _pendingDebounceScanAtMs, 0);
                    lastPeriodicMs = now;
                    if (!IsConnected)
                        TryConnectIfDisconnected();
                }
                else if (now - lastPeriodicMs >= 1600)
                {
                    lastPeriodicMs = now;
                    if (!IsConnected)
                        TryConnectIfDisconnected();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private void TryConnectIfDisconnected()
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _reconnectCooldownUntilMs))
            return;

        lock (_streamLock)
        {
            if (_disposed || _activeStream is not null)
                return;

            HidDevice? candidate = FindBestDualSenseDevice();
            if (candidate is null)
                return;

            if (!candidate.TryOpen(out HidStream? stream) || stream is null)
                return;

            try
            {
                stream.ReadTimeout = 400;
                stream.WriteTimeout = 400;

                int maxIn = candidate.GetMaxInputReportLength();
                int maxOut = candidate.GetMaxOutputReportLength();
                bool isBt = maxIn >= DualSenseConstants.InputReportSizeBt ||
                            maxOut >= DualSenseConstants.OutputReportSizeBt;
                var connType = isBt ? ConnectionType.Bluetooth : ConnectionType.Usb;

                // Read Feature Report 0x05 to load IMU calibration AND activate BT Enhanced 0x31 reports
                _imuCalibration = TryReadCalibration(stream);
                string mac = TryReadMacAddress(stream, candidate);

                _activeDevice = candidate;
                _activeStream = stream;
                _maxOutputReportLength = isBt
                    ? DualSenseConstants.OutputReportSizeBt
                    : Math.Max(DualSenseConstants.OutputReportMinSizeUsb, maxOut);
                _btSeq = 0;
                _lastSentLightbar = null;
                _lastSentRumble = null;
                _rateWindowStartTicks = Stopwatch.GetTimestamp();
                _rateWindowPackets = 0;
                _pollingRateHz = 0;

                ConnectionInfo = new ControllerConnectionInfo(
                    true,
                    connType,
                    candidate.ProductID,
                    DualSenseConstants.GetControllerName(candidate.ProductID),
                    candidate.DevicePath,
                    mac,
                    maxIn,
                    maxOut);

                _readCts = new CancellationTokenSource();
                var readToken = _readCts.Token;
                _readTask = Task.Run(() => ReadLoop(stream, connType, maxIn, readToken), readToken);
            }
            catch
            {
                try { stream.Dispose(); } catch { /* ignore */ }
                _activeDevice = null;
                _activeStream = null;
                ConnectionInfo = ControllerConnectionInfo.Disconnected;
                return;
            }
        }

        // Cancel default PS5 Bluetooth startup fade pulse cleanly once on connect.
        // Done outside _streamLock: writers take _outputLock first, then _streamLock.
        SendInitializationLightbarSetup();

        ConnectionChanged?.Invoke(ConnectionInfo);
    }

    private static HidDevice? FindBestDualSenseDevice()
    {
        try
        {
            var devices = DeviceList.Local.GetHidDevices(DualSenseConstants.VendorId)
                .Where(d => DualSenseConstants.IsSupportedProductId(d.ProductID))
                .Where(d => !WindowsPnpDeviceInspector.IsVirtualHidDevice(d))
                .Where(d =>
                {
                    try
                    {
                        return d.GetMaxInputReportLength() >= 10 && d.GetMaxOutputReportLength() >= 48;
                    }
                    catch
                    {
                        return false;
                    }
                })
                .ToList();

            if (devices.Count == 0)
                return null;

            // Prefer USB if both USB and BT entries are momentarily visible, otherwise first valid interface
            return devices
                .OrderByDescending(d => d.GetMaxInputReportLength() == DualSenseConstants.InputReportSizeUsb ? 2 : 1)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static ImuCalibration TryReadCalibration(HidStream stream)
    {
        try
        {
            var buf = new byte[DualSenseConstants.FeatureReportCalibrationSize];
            buf[0] = DualSenseConstants.FeatureReportCalibration;
            stream.GetFeature(buf);
            return ImuCalibration.ParseFeatureReport05(buf);
        }
        catch
        {
            return ImuCalibration.CreateDefault();
        }
    }

    private static string TryReadMacAddress(HidStream stream, HidDevice device)
    {
        try
        {
            var buf = new byte[DualSenseConstants.FeatureReportPairingInfoSize];
            buf[0] = DualSenseConstants.FeatureReportPairingInfo;
            stream.GetFeature(buf);
            // Pairing feature report stores 6-byte controller MAC reversed at bytes 1..6
            if (buf[1] != 0 || buf[2] != 0 || buf[3] != 0)
            {
                return $"{buf[6]:X2}:{buf[5]:X2}:{buf[4]:X2}:{buf[3]:X2}:{buf[2]:X2}:{buf[1]:X2}";
            }
        }
        catch
        {
            // Fallback to HID serial number if available
        }

        try
        {
            string? serial = device.GetSerialNumber();
            if (!string.IsNullOrWhiteSpace(serial))
                return serial.ToUpperInvariant();
        }
        catch
        {
            // Ignore
        }

        return "Unavailable";
    }

    private void ReadLoop(HidStream stream, ConnectionType connType, int maxInLen, CancellationToken ct)
    {
        int bufLen = Math.Max(maxInLen, connType == ConnectionType.Bluetooth
            ? DualSenseConstants.InputReportSizeBt
            : DualSenseConstants.InputReportSizeUsb);
        var buffer = new byte[bufLen];

        while (!ct.IsCancellationRequested)
        {
            int bytesRead;
            try
            {
                bytesRead = stream.Read(buffer, 0, buffer.Length);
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
                break;
            }
            catch (Exception)
            {
                break;
            }

            if (bytesRead <= 0)
                continue;

            long nowTicks = Stopwatch.GetTimestamp();

            // If Bluetooth is still delivering short 0x01 reports, re-request Feature Report 0x05 every 2s
            if (connType == ConnectionType.Bluetooth && buffer[0] == DualSenseConstants.InputReportIdBtShort)
            {
                long nowMs = Environment.TickCount64;
                if (nowMs - _lastBtUpgradeAttemptMs > 2000)
                {
                    _lastBtUpgradeAttemptMs = nowMs;
                    _imuCalibration = TryReadCalibration(stream);
                }
            }

            if (!DualSenseInputParser.TryParse(buffer.AsSpan(0, bytesRead), connType, _imuCalibration, nowTicks, out var input))
                continue;

            // Update polling rate metric once per ~500ms
            Interlocked.Increment(ref _packetsReceived);
            _rateWindowPackets++;
            double elapsedSec = (nowTicks - _rateWindowStartTicks) / (double)Stopwatch.Frequency;
            if (elapsedSec >= 0.5)
            {
                _pollingRateHz = Math.Round(_rateWindowPackets / elapsedSec, 1);
                _rateWindowStartTicks = nowTicks;
                _rateWindowPackets = 0;
            }

            if (_isCalibratingGyro && input.IsFullReport)
            {
                ProcessGyroCalibrationSample(input);
            }

            LatestInput = input;
            InputReceived?.Invoke(input);
        }

        HandleDisconnect(stream);
    }

    private void HandleDisconnect(HidStream failedStream)
    {
        bool changed = false;
        lock (_streamLock)
        {
            if (ReferenceEquals(_activeStream, failedStream))
            {
                CleanupActiveStreamUnsafe();
                changed = true;

                long now = Environment.TickCount64;
                if (now - _rapidDisconnectWindowStartMs > 10_000)
                {
                    _rapidDisconnectWindowStartMs = now;
                    _rapidDisconnectCount = 1;
                }
                else
                {
                    _rapidDisconnectCount++;
                    if (_rapidDisconnectCount >= 4)
                    {
                        Interlocked.Exchange(ref _reconnectCooldownUntilMs, now + 8_000);
                        _rapidDisconnectCount = 0;
                    }
                }
            }
        }

        if (changed)
        {
            LatestInput = DualSenseInputState.Neutral;
            _pollingRateHz = 0;
            ConnectionChanged?.Invoke(ConnectionInfo);
        }
    }

    private void CleanupActiveStreamUnsafe()
    {
        try { _readCts?.Cancel(); } catch { /* ignore */ }
        try { _activeStream?.Dispose(); } catch { /* ignore */ }
        try { _readCts?.Dispose(); } catch { /* ignore */ }

        _activeStream = null;
        _activeDevice = null;
        _readCts = null;
        ConnectionInfo = ControllerConnectionInfo.Disconnected;
    }

    public void BeginGyroZeroCalibration(int sampleCount = 120)
    {
        if (!IsConnected)
            return;

        _imuCalibration.ResetUserGyroOffset();
        _gyroCalPitchSum = 0;
        _gyroCalYawSum = 0;
        _gyroCalRollSum = 0;
        _gyroCalTotalSamples = Math.Max(20, sampleCount);
        _gyroCalSamplesRemaining = _gyroCalTotalSamples;
        _isCalibratingGyro = true;
    }

    private void ProcessGyroCalibrationSample(in DualSenseInputState input)
    {
        _gyroCalPitchSum += input.GyroPitchDps;
        _gyroCalYawSum += input.GyroYawDps;
        _gyroCalRollSum += input.GyroRollDps;
        _gyroCalSamplesRemaining--;

        if (_gyroCalSamplesRemaining <= 0)
        {
            _isCalibratingGyro = false;
            float avgPitch = (float)(_gyroCalPitchSum / _gyroCalTotalSamples);
            float avgYaw = (float)(_gyroCalYawSum / _gyroCalTotalSamples);
            float avgRoll = (float)(_gyroCalRollSum / _gyroCalTotalSamples);
            _imuCalibration.SetUserGyroZeroOffset(avgPitch, avgYaw, avgRoll);
            GyroCalibrationCompleted?.Invoke();
        }
    }

    private void SendInitializationLightbarSetup()
    {
        lock (_outputLock)
        {
            _cachedOutput.LightbarSetup = DualSenseConstants.LightbarSetupLightOut;
            WriteReportLocked(OutputDirtyFlags.LightbarSetup);
        }
    }

    /// <summary>
    /// Updates ONLY the RGB Lightbar color using flag-isolated OutputDirtyFlags.Lightbar.
    /// Never sets trigger or rumble valid flags, preventing clicks, drops, or resets.
    /// </summary>
    public bool UpdateLightbarRgb(RgbColor color, bool force = false)
    {
        if (!IsConnected)
            return false;

        lock (_outputLock)
        {
            if (!force && _lastSentLightbar.HasValue && _lastSentLightbar.Value == color)
                return true;

            _cachedOutput.LightbarRed = color.R;
            _cachedOutput.LightbarGreen = color.G;
            _cachedOutput.LightbarBlue = color.B;

            if (WriteReportLocked(OutputDirtyFlags.Lightbar))
            {
                _lastSentLightbar = color;
                return true;
            }
            return false;
        }
    }

    public bool SetLeftTrigger(TriggerConfig config)
    {
        var encoded = TriggerEffectEncoder.Encode(config);
        lock (_outputLock)
        {
            _cachedOutput.SetLeftTrigger(encoded);
            return WriteReportLocked(OutputDirtyFlags.LeftTrigger);
        }
    }

    public bool SetRightTrigger(TriggerConfig config)
    {
        var encoded = TriggerEffectEncoder.Encode(config);
        lock (_outputLock)
        {
            _cachedOutput.SetRightTrigger(encoded);
            return WriteReportLocked(OutputDirtyFlags.RightTrigger);
        }
    }

    public bool SetTriggers(TriggerConfig left, TriggerConfig right)
    {
        var leftBytes = TriggerEffectEncoder.Encode(left);
        var rightBytes = TriggerEffectEncoder.Encode(right);
        lock (_outputLock)
        {
            _cachedOutput.SetLeftTrigger(leftBytes);
            _cachedOutput.SetRightTrigger(rightBytes);
            return WriteReportLocked(OutputDirtyFlags.Triggers);
        }
    }

    public bool SetRumble(byte leftHeavy, byte rightLight, bool useImprovedRumble = true, bool force = false)
    {
        lock (_outputLock)
        {
            if (!force && _lastSentRumble.HasValue &&
                _lastSentRumble.Value.Left == leftHeavy &&
                _lastSentRumble.Value.Right == rightLight &&
                _cachedOutput.UseImprovedRumble == useImprovedRumble)
            {
                return true;
            }

            _cachedOutput.MotorLeft = leftHeavy;
            _cachedOutput.MotorRight = rightLight;
            _cachedOutput.UseImprovedRumble = useImprovedRumble;

            if (WriteReportLocked(OutputDirtyFlags.Rumble))
            {
                _lastSentRumble = (leftHeavy, rightLight);
                return true;
            }
            return false;
        }
    }

    public bool SetPlayerLeds(byte mask, LedBrightnessLevel brightness, bool instant)
    {
        lock (_outputLock)
        {
            _cachedOutput.PlayerLedsMask = (byte)(mask & 0x1F);
            _cachedOutput.LedBrightness = brightness;
            _cachedOutput.PlayerLedsInstant = instant;
            return WriteReportLocked(OutputDirtyFlags.PlayerLeds | OutputDirtyFlags.LedBrightness);
        }
    }

    public bool SetMuteLed(MuteLedMode mode)
    {
        lock (_outputLock)
        {
            _cachedOutput.MuteLed = mode;
            return WriteReportLocked(OutputDirtyFlags.MuteLed);
        }
    }

    public bool SetAttenuation(int rumbleAttenuation, int triggerAttenuation)
    {
        lock (_outputLock)
        {
            _cachedOutput.RumbleAttenuation = (byte)Math.Clamp(rumbleAttenuation, 0, 7);
            _cachedOutput.TriggerAttenuation = (byte)Math.Clamp(triggerAttenuation, 0, 7);
            return WriteReportLocked(OutputDirtyFlags.Attenuation);
        }
    }

    /// <summary>
    /// Atomically applies an entire profile's hardware outputs (LEDs, Triggers, Attenuation, Rumble=0).
    /// </summary>
    public bool ApplyProfileHardwareState(ControllerProfile profile, RgbColor initialLightbarColor)
    {
        var leftBytes = TriggerEffectEncoder.Encode(profile.LeftTrigger);
        var rightBytes = TriggerEffectEncoder.Encode(profile.RightTrigger);

        lock (_outputLock)
        {
            _cachedOutput.MotorLeft = 0;
            _cachedOutput.MotorRight = 0;
            _cachedOutput.UseImprovedRumble = profile.Haptics.UseImprovedRumble;
            _cachedOutput.RumbleAttenuation = (byte)Math.Clamp(profile.Haptics.RumbleAttenuation, 0, 7);
            _cachedOutput.TriggerAttenuation = (byte)Math.Clamp(profile.Haptics.TriggerAttenuation, 0, 7);

            _cachedOutput.SetLeftTrigger(leftBytes);
            _cachedOutput.SetRightTrigger(rightBytes);

            _cachedOutput.LightbarRed = initialLightbarColor.R;
            _cachedOutput.LightbarGreen = initialLightbarColor.G;
            _cachedOutput.LightbarBlue = initialLightbarColor.B;

            _cachedOutput.PlayerLedsMask = profile.Lighting.ResolvePlayerLedMask();
            _cachedOutput.PlayerLedsInstant = profile.Lighting.PlayerLedsInstant;
            _cachedOutput.LedBrightness = profile.Lighting.PlayerLedBrightness;
            _cachedOutput.MuteLed = profile.Lighting.MuteLedMode;

            bool ok = WriteReportLocked(OutputDirtyFlags.AllProfileFeatures);
            if (ok)
            {
                _lastSentLightbar = initialLightbarColor;
                _lastSentRumble = (0, 0);
            }
            return ok;
        }
    }

    /// <summary>
    /// Cleanly resets motors, adaptive triggers, and LEDs before disconnecting or exiting the app.
    /// </summary>
    public void ResetControllerCleanly()
    {
        if (!IsConnected)
            return;

        var offTrigger = TriggerEffectEncoder.Encode(new TriggerConfig { Mode = AdaptiveTriggerMode.Off });
        lock (_outputLock)
        {
            _cachedOutput.MotorLeft = 0;
            _cachedOutput.MotorRight = 0;
            _cachedOutput.SetLeftTrigger(offTrigger);
            _cachedOutput.SetRightTrigger(offTrigger);
            _cachedOutput.MuteLed = MuteLedMode.Off;
            _cachedOutput.PlayerLedsMask = DualSenseConstants.PlayerLedMaskOff;
            _cachedOutput.LightbarRed = 0;
            _cachedOutput.LightbarGreen = 0;
            _cachedOutput.LightbarBlue = 0;

            WriteReportLocked(
                OutputDirtyFlags.Rumble |
                OutputDirtyFlags.Triggers |
                OutputDirtyFlags.MuteLed |
                OutputDirtyFlags.PlayerLeds |
                OutputDirtyFlags.ReleaseLeds);
        }
    }

    private bool WriteReportLocked(OutputDirtyFlags dirtyFlags)
    {
        HidStream? stream;
        ConnectionType connType;
        int usbLen;

        lock (_streamLock)
        {
            stream = _activeStream;
            connType = ConnectionInfo.ConnectionType;
            usbLen = _maxOutputReportLength;
        }

        if (stream is null || connType == ConnectionType.Disconnected)
            return false;

        try
        {
            _cachedOutput.HostTimestamp = unchecked((uint)Environment.TickCount64);
            byte[] buf = usbLen > _outputBuffer.Length ? new byte[usbLen] : _outputBuffer;
            int length = DualSenseReportBuilder.WriteOutputReport(
                buf,
                connType,
                _cachedOutput,
                dirtyFlags,
                ref _btSeq,
                usbLen);

            stream.Write(buf, 0, length);
            Interlocked.Increment(ref _packetsSent);
            return true;
        }
        catch (IOException)
        {
            // We hold _outputLock here; disconnect handlers must not run under it
            _ = Task.Run(() => HandleDisconnect(stream));
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        DeviceList.Local.Changed -= OnDeviceListChanged;

        try { _serviceCts?.Cancel(); } catch { /* ignore */ }
        lock (_streamLock)
        {
            CleanupActiveStreamUnsafe();
        }
        try { _serviceCts?.Dispose(); } catch { /* ignore */ }
    }
}
