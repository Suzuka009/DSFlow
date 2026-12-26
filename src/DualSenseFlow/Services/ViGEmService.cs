using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace DualSenseFlow.Services;

/// <summary>
/// Manages virtual Xbox 360 and DualShock 4 controller emulation via ViGEmBus,
/// including driver detection, ultra-low-latency batched report submission,
/// and game-to-DualSense rumble feedback passthrough.
/// </summary>
public sealed class ViGEmService : IDisposable
{
    public const string ViGEmBusDownloadUrl = "https://github.com/nefarius/ViGEmBus/releases";

    private readonly object _lock = new();
    private ViGEmClient? _client;
    private IXbox360Controller? _xbox360;
    private IDualShock4Controller? _ds4;
    private CancellationTokenSource? _ds4FeedbackCts;
    private VirtualControllerMode _desiredMode = VirtualControllerMode.Xbox360;
    private bool _physicalConnected;
    private bool _disposed;

    public bool IsDriverInstalled { get; private set; }
    public string DriverStatusMessage { get; private set; } = "Checking ViGEmBus driver...";
    public VirtualControllerMode ActiveMode { get; private set; } = VirtualControllerMode.Off;
    public VirtualControllerMode DesiredMode => _desiredMode;
    public bool IsVirtualControllerConnected => _xbox360 is not null || _ds4 is not null;

    public event Action<byte, byte>? GameRumbleReceived;
    public event Action? StatusChanged;

    public ViGEmService()
    {
        TryInitializeClient();
    }

    public bool RetryDriverDetection()
    {
        bool ok = TryInitializeClient();
        if (ok && _physicalConnected && _desiredMode != VirtualControllerMode.Off)
        {
            SetEmulationMode(_desiredMode);
        }
        StatusChanged?.Invoke();
        return ok;
    }

    private bool TryInitializeClient()
    {
        lock (_lock)
        {
            if (_client is not null)
            {
                IsDriverInstalled = true;
                DriverStatusMessage = "ViGEmBus driver detected and ready.";
                return true;
            }

            try
            {
                _client = new ViGEmClient();
                IsDriverInstalled = true;
                DriverStatusMessage = "ViGEmBus driver detected and ready.";
                return true;
            }
            catch (VigemBusNotFoundException)
            {
                IsDriverInstalled = false;
                DriverStatusMessage = "ViGEmBus driver is not installed. Install ViGEmBus to enable Xbox 360 / DualShock 4 emulation.";
                return false;
            }
            catch (Exception ex)
            {
                IsDriverInstalled = false;
                DriverStatusMessage = $"ViGEmBus unavailable: {ex.Message}";
                return false;
            }
        }
    }

    public void SetPhysicalControllerConnected(bool connected)
    {
        bool changed = false;
        lock (_lock)
        {
            if (_physicalConnected == connected)
                return;
            _physicalConnected = connected;

            if (connected)
            {
                if (_desiredMode != VirtualControllerMode.Off)
                {
                    ConnectVirtualTargetLocked(_desiredMode);
                    changed = true;
                }
            }
            else
            {
                DisconnectVirtualTargetLocked();
                changed = true;
            }
        }

        if (changed)
            StatusChanged?.Invoke();
    }

    public void SetEmulationMode(VirtualControllerMode mode)
    {
        lock (_lock)
        {
            _desiredMode = mode;

            if (!_physicalConnected || mode == VirtualControllerMode.Off)
            {
                DisconnectVirtualTargetLocked();
            }
            else
            {
                ConnectVirtualTargetLocked(mode);
            }
        }

        StatusChanged?.Invoke();
    }

    private void ConnectVirtualTargetLocked(VirtualControllerMode mode)
    {
        DisconnectVirtualTargetLocked();

        if (_client is null && !TryInitializeClient())
            return;

        try
        {
            if (mode == VirtualControllerMode.Xbox360)
            {
                var pad = _client!.CreateXbox360Controller();
                pad.AutoSubmitReport = false;
                pad.FeedbackReceived += OnXboxFeedbackReceived;
                pad.Connect();
                _xbox360 = pad;
                ActiveMode = VirtualControllerMode.Xbox360;
            }
            else if (mode == VirtualControllerMode.DualShock4)
            {
                var pad = _client!.CreateDualShock4Controller();
                pad.AutoSubmitReport = false;
                pad.Connect();
                _ds4 = pad;
                ActiveMode = VirtualControllerMode.DualShock4;

                _ds4FeedbackCts = new CancellationTokenSource();
                var ct = _ds4FeedbackCts.Token;
                _ = Task.Run(() => Ds4FeedbackLoop(pad, ct), ct);
            }
        }
        catch (Exception ex)
        {
            DriverStatusMessage = $"Virtual controller connect failed: {ex.Message}";
            DisconnectVirtualTargetLocked();
        }
    }

    private void Ds4FeedbackLoop(IDualShock4Controller pad, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var report = pad.AwaitRawOutputReport(250, out bool timedOut)?.ToArray();
                if (timedOut || report is null || report.Length < 6)
                    continue;

                // DS4 USB output report 0x05: byte[1] bit 0 = rumble valid, byte[4] = small motor, byte[5] = large motor
                if (report[0] == 0x05 && (report[1] & 0x01) != 0)
                {
                    byte smallMotor = report[4];
                    byte largeMotor = report[5];
                    GameRumbleReceived?.Invoke(largeMotor, smallMotor);
                }
                else if (report.Length >= 5 && report[0] != 0x05)
                {
                    // Fallback stripped buffer format
                    GameRumbleReceived?.Invoke(report[4], report[3]);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Older ViGEmBus driver versions may not support raw output await; stop loop gracefully
                break;
            }
        }
    }

    private void DisconnectVirtualTargetLocked()
    {
        if (_ds4FeedbackCts is not null)
        {
            try { _ds4FeedbackCts.Cancel(); } catch { /* ignore */ }
            try { _ds4FeedbackCts.Dispose(); } catch { /* ignore */ }
            _ds4FeedbackCts = null;
        }

        if (_xbox360 is not null)
        {
            try
            {
                _xbox360.FeedbackReceived -= OnXboxFeedbackReceived;
                _xbox360.Disconnect();
            }
            catch { /* ignore */ }
            _xbox360 = null;
        }

        if (_ds4 is not null)
        {
            try
            {
                _ds4.Disconnect();
            }
            catch { /* ignore */ }
            _ds4 = null;
        }

        ActiveMode = VirtualControllerMode.Off;
    }

    private void OnXboxFeedbackReceived(object sender, Xbox360FeedbackReceivedEventArgs e)
    {
        GameRumbleReceived?.Invoke(e.LargeMotor, e.SmallMotor);
    }

    /// <summary>
    /// Feeds a DualSense input frame into the active virtual controller (Xbox 360 or DS4),
    /// applying configured stick deadzones and optional additive gyro right-stick deflection.
    /// </summary>
    public void SubmitInput(
        in DualSenseInputState input,
        StickDeadzoneSettings sticks,
        double gyroRightStickX,
        double gyroRightStickY,
        bool suppressTouchpadButton)
    {
        lock (_lock)
        {
            if (_xbox360 is null && _ds4 is null)
                return;

            var (lx, ly) = StickMath.ApplyRadialDeadzone(
                input.LeftStickX, input.LeftStickY, sticks.LeftDeadzone, sticks.LeftOuterThreshold);
            var (rx, ry) = StickMath.ApplyRadialDeadzone(
                input.RightStickX, input.RightStickY, sticks.RightDeadzone, sticks.RightOuterThreshold);

            rx = Math.Clamp(rx + gyroRightStickX, -1.0, 1.0);
            ry = Math.Clamp(ry + gyroRightStickY, -1.0, 1.0);

            if (_xbox360 is not null)
            {
                SubmitXbox360(_xbox360, input, lx, ly, rx, ry);
            }
            else if (_ds4 is not null)
            {
                SubmitDualShock4(_ds4, input, lx, ly, rx, ry, suppressTouchpadButton);
            }
        }
    }

    private static void SubmitXbox360(
        IXbox360Controller pad,
        in DualSenseInputState input,
        double lx,
        double ly,
        double rx,
        double ry)
    {
        // PlayStation -> Xbox face button standard mapping
        pad.SetButtonState(Xbox360Button.A, input.Cross);
        pad.SetButtonState(Xbox360Button.B, input.Circle);
        pad.SetButtonState(Xbox360Button.X, input.Square);
        pad.SetButtonState(Xbox360Button.Y, input.Triangle);

        pad.SetButtonState(Xbox360Button.LeftShoulder, input.L1);
        pad.SetButtonState(Xbox360Button.RightShoulder, input.R1);
        pad.SetButtonState(Xbox360Button.Back, input.Create);
        pad.SetButtonState(Xbox360Button.Start, input.Options);
        pad.SetButtonState(Xbox360Button.LeftThumb, input.L3);
        pad.SetButtonState(Xbox360Button.RightThumb, input.R3);
        pad.SetButtonState(Xbox360Button.Guide, input.PsButton);

        pad.SetButtonState(Xbox360Button.Up, input.DPadUp);
        pad.SetButtonState(Xbox360Button.Down, input.DPadDown);
        pad.SetButtonState(Xbox360Button.Left, input.DPadLeft);
        pad.SetButtonState(Xbox360Button.Right, input.DPadRight);

        pad.SetSliderValue(Xbox360Slider.LeftTrigger, input.L2Trigger);
        pad.SetSliderValue(Xbox360Slider.RightTrigger, input.R2Trigger);

        // Xbox 360 Y-axis is inverted (+32767 = Up, -32768 = Down)
        pad.SetAxisValue(Xbox360Axis.LeftThumbX, StickMath.ToXboxAxis(lx));
        pad.SetAxisValue(Xbox360Axis.LeftThumbY, StickMath.ToXboxAxis(ly, invert: true));
        pad.SetAxisValue(Xbox360Axis.RightThumbX, StickMath.ToXboxAxis(rx));
        pad.SetAxisValue(Xbox360Axis.RightThumbY, StickMath.ToXboxAxis(ry, invert: true));

        pad.SubmitReport();
    }

    private static void SubmitDualShock4(
        IDualShock4Controller pad,
        in DualSenseInputState input,
        double lx,
        double ly,
        double rx,
        double ry,
        bool suppressTouchpadButton)
    {
        pad.SetButtonState(DualShock4Button.Cross, input.Cross);
        pad.SetButtonState(DualShock4Button.Circle, input.Circle);
        pad.SetButtonState(DualShock4Button.Square, input.Square);
        pad.SetButtonState(DualShock4Button.Triangle, input.Triangle);

        pad.SetButtonState(DualShock4Button.ShoulderLeft, input.L1);
        pad.SetButtonState(DualShock4Button.ShoulderRight, input.R1);
        pad.SetButtonState(DualShock4Button.TriggerLeft, input.L2Button || input.L2Trigger > 12);
        pad.SetButtonState(DualShock4Button.TriggerRight, input.R2Button || input.R2Trigger > 12);
        pad.SetButtonState(DualShock4Button.Share, input.Create);
        pad.SetButtonState(DualShock4Button.Options, input.Options);
        pad.SetButtonState(DualShock4Button.ThumbLeft, input.L3);
        pad.SetButtonState(DualShock4Button.ThumbRight, input.R3);

        pad.SetButtonState(DualShock4SpecialButton.Ps, input.PsButton);
        pad.SetButtonState(DualShock4SpecialButton.Touchpad, !suppressTouchpadButton && input.TouchpadClick);

        pad.SetDPadDirection(input.DPad switch
        {
            DPadDirection.North => DualShock4DPadDirection.North,
            DPadDirection.NorthEast => DualShock4DPadDirection.Northeast,
            DPadDirection.East => DualShock4DPadDirection.East,
            DPadDirection.SouthEast => DualShock4DPadDirection.Southeast,
            DPadDirection.South => DualShock4DPadDirection.South,
            DPadDirection.SouthWest => DualShock4DPadDirection.Southwest,
            DPadDirection.West => DualShock4DPadDirection.West,
            DPadDirection.NorthWest => DualShock4DPadDirection.Northwest,
            _ => DualShock4DPadDirection.None
        });

        pad.SetSliderValue(DualShock4Slider.LeftTrigger, input.L2Trigger);
        pad.SetSliderValue(DualShock4Slider.RightTrigger, input.R2Trigger);

        pad.SetAxisValue(DualShock4Axis.LeftThumbX, StickMath.ToByteAxis(lx));
        pad.SetAxisValue(DualShock4Axis.LeftThumbY, StickMath.ToByteAxis(ly));
        pad.SetAxisValue(DualShock4Axis.RightThumbX, StickMath.ToByteAxis(rx));
        pad.SetAxisValue(DualShock4Axis.RightThumbY, StickMath.ToByteAxis(ry));

        pad.SubmitReport();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        lock (_lock)
        {
            DisconnectVirtualTargetLocked();
            try { _client?.Dispose(); } catch { /* ignore */ }
            _client = null;
        }
    }
}
