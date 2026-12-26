using System.Diagnostics;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Services;

/// <summary>
/// Lightweight background RGB lightbar animation engine.
/// Throttled to ~30 Hz over USB (33 ms) and ~18 Hz over Bluetooth (55 ms) to guarantee
/// silky-smooth 0..360° HSV color cycling with negligible CPU usage and zero HID packet drops.
/// Never touches adaptive trigger or rumble output flags.
/// </summary>
public sealed class RgbAnimationService : IDisposable
{
    private readonly DualSenseHidService _hidService;
    private readonly RgbEngine _engine = new();
    private readonly object _settingsLock = new();

    private LightingSettings _settings = new(); // Defaults to LedMode.RainbowCycle
    private int _batteryPercent = 100;
    private BatteryChargingState _chargingState = BatteryChargingState.Unknown;

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private volatile bool _forceImmediateSend = true;
    private bool _disposed;

    public RgbColor CurrentColor => _engine.LastComputedColor;
    public double CurrentHue => _engine.CurrentHue;

    public bool IsPaused
    {
        get => _engine.IsPaused;
        set
        {
            if (_engine.IsPaused == value)
                return;
            _engine.IsPaused = value;
            _forceImmediateSend = true;
            PausedStateChanged?.Invoke(value);
        }
    }

    public event Action<RgbColor>? ColorUpdated;
    public event Action<bool>? PausedStateChanged;

    public RgbAnimationService(DualSenseHidService hidService)
    {
        _hidService = hidService;
        _hidService.ConnectionChanged += OnConnectionChanged;
    }

    public void Start()
    {
        if (_cts is not null)
            return;

        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => AnimationLoopAsync(_cts.Token));
    }

    public void ApplySettings(LightingSettings settings, bool forceImmediate = true)
    {
        lock (_settingsLock)
        {
            _settings = settings.Clone();
        }
        if (forceImmediate)
        {
            _forceImmediateSend = true;
            // Immediately compute & push so UI slider/color changes feel instantaneous
            var immediate = ComputeImmediateColor();
            if (_hidService.IsConnected)
            {
                _hidService.UpdateLightbarRgb(immediate, force: true);
            }
            ColorUpdated?.Invoke(immediate);
        }
    }

    public void UpdateBatteryInfo(int batteryPercent, BatteryChargingState chargingState)
    {
        bool changed = _batteryPercent != batteryPercent || _chargingState != chargingState;
        _batteryPercent = batteryPercent;
        _chargingState = chargingState;
        if (changed && GetSettingsSnapshot().Mode == LedMode.BatteryIndicator)
        {
            _forceImmediateSend = true;
        }
    }

    public bool TogglePause()
    {
        IsPaused = !IsPaused;
        return IsPaused;
    }

    public RgbColor ComputeImmediateColor()
    {
        var snapshot = GetSettingsSnapshot();
        return _engine.Step(snapshot, 0.0, _batteryPercent, _chargingState);
    }

    private LightingSettings GetSettingsSnapshot()
    {
        lock (_settingsLock)
        {
            return _settings.Clone();
        }
    }

    private void OnConnectionChanged(ControllerConnectionInfo info)
    {
        if (info.IsConnected)
        {
            // Force immediate push on connect/reconnect so Rainbow Cycle lights up instantly
            _forceImmediateSend = true;
        }
    }

    private async Task AnimationLoopAsync(CancellationToken ct)
    {
        long lastTick = Stopwatch.GetTimestamp();
        int currentIntervalMs = DualSenseConstants.UsbRgbIntervalMs;
        var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(currentIntervalMs));

        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                long now = Stopwatch.GetTimestamp();
                double dt = (now - lastTick) / (double)Stopwatch.Frequency;
                lastTick = now;

                // Dynamically throttle cadence based on USB (~30 Hz) vs Bluetooth (~18 Hz)
                int desiredIntervalMs = _hidService.ConnectionType == ConnectionType.Bluetooth
                    ? DualSenseConstants.BluetoothRgbIntervalMs
                    : DualSenseConstants.UsbRgbIntervalMs;

                if (desiredIntervalMs != currentIntervalMs)
                {
                    currentIntervalMs = desiredIntervalMs;
                    timer.Dispose();
                    timer = new PeriodicTimer(TimeSpan.FromMilliseconds(currentIntervalMs));
                }

                var settings = GetSettingsSnapshot();
                bool animate = _engine.RequiresContinuousAnimation(settings, _chargingState);
                bool force = _forceImmediateSend;

                if (!animate && !force)
                {
                    continue;
                }

                _forceImmediateSend = false;
                var color = _engine.Step(settings, animate ? dt : 0.0, _batteryPercent, _chargingState);

                if (_hidService.IsConnected)
                {
                    // Flag-isolated Lightbar-only update (never resets triggers or rumble!)
                    _hidService.UpdateLightbarRgb(color, force);
                }

                ColorUpdated?.Invoke(color);
            }
        }
        catch (OperationCanceledException)
        {
            // Clean shutdown
        }
        finally
        {
            timer.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _hidService.ConnectionChanged -= OnConnectionChanged;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        try { _cts?.Dispose(); } catch { /* ignore */ }
    }
}
