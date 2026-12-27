using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace DualSenseFlow.Services;

/// <summary>
/// Manages up to 4 independent virtual controllers via ViGEmBus (Player 1..4),
/// supporting manufacturer-grouped EmulationTargetMode targets (PlayStation, Xbox, Nintendo Switch)
/// with ultra-low-latency batched report submission and per-slot game rumble passthrough.
/// Automatically detaches virtual controllers when no physical controller is connected (zero ghosts).
/// </summary>
public sealed class ViGEmService : IDisposable
{
    public const string ViGEmBusDownloadUrl = "https://github.com/nefarius/ViGEmBus/releases";
    public const int MaxPlayerSlots = 4;

    private sealed class VirtualSlotTarget
    {
        public IXbox360Controller? Xbox360;
        public Xbox360FeedbackReceivedEventHandler? XboxFeedbackHandler;
        public IDualShock4Controller? Ds4;
        public CancellationTokenSource? Ds4FeedbackCts;
        public EmulationTargetMode DesiredTarget = EmulationTargetMode.Off;
        public EmulationTargetMode ActiveTarget = EmulationTargetMode.Off;
        public VirtualControllerMode ActiveWireMode = VirtualControllerMode.Off;
        public bool PhysicalConnected;
    }

    private readonly object _lock = new();
    private readonly VirtualSlotTarget[] _slots =
    [
        new(), new(), new(), new()
    ];

    private ViGEmClient? _client;
    private bool _disposed;

    public bool IsDriverInstalled { get; private set; }
    public string DriverStatusMessage { get; private set; } = "Checking ViGEmBus driver...";

    // Slot 1 (index 0) convenience accessors for backwards compatibility
    public VirtualControllerMode ActiveMode => _slots[0].ActiveWireMode;
    public EmulationTargetMode ActiveEmulationTarget => _slots[0].ActiveTarget;
    public VirtualControllerMode DesiredMode => ControllerCatalog.ToUnderlyingViGEmMode(_slots[0].DesiredTarget);
    public bool IsVirtualControllerConnected => _slots[0].Xbox360 is not null || _slots[0].Ds4 is not null;

    public event Action<byte, byte>? GameRumbleReceived;
    public event Action<int, byte, byte>? SlotGameRumbleReceived;
    public event Action? StatusChanged;

    public ViGEmService()
    {
        TryInitializeClient();
    }

    public bool RetryDriverDetection()
    {
        bool ok = TryInitializeClient();
        if (ok)
        {
            for (int slot = 1; slot <= MaxPlayerSlots; slot++)
            {
                var st = _slots[slot - 1];
                if (st.PhysicalConnected && st.DesiredTarget != EmulationTargetMode.Off)
                {
                    SetSlotEmulationTarget(slot, st.DesiredTarget);
                }
            }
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
                DriverStatusMessage = "ViGEmBus driver is not installed. Install ViGEmBus to enable virtual controller emulation.";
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

    public void SetPhysicalControllerConnected(bool connected) =>
        SetSlotPhysicalConnected(1, connected);

    public void SetSlotPhysicalConnected(int slotNumber, bool connected)
    {
        if (slotNumber is < 1 or > MaxPlayerSlots) return;
        bool changed = false;

        lock (_lock)
        {
            if (_disposed) return;

            var slot = _slots[slotNumber - 1];
            if (slot.PhysicalConnected == connected)
                return;

            slot.PhysicalConnected = connected;
            if (connected)
            {
                if (slot.DesiredTarget != EmulationTargetMode.Off)
                {
                    ConnectVirtualTargetLocked(slotNumber, slot.DesiredTarget);
                    changed = true;
                }
            }
            else
            {
                // Auto-set to Off when disconnected so zero ghost virtual controllers remain attached
                slot.DesiredTarget = EmulationTargetMode.Off;
                DisconnectVirtualTargetLocked(slot);
                ReleaseClientIfNoPhysicalDevicesLocked();
                changed = true;
            }
        }

        if (changed)
            StatusChanged?.Invoke();
    }

    public void SetEmulationMode(VirtualControllerMode mode) =>
        SetSlotEmulationTarget(1, ControllerCatalog.FromLegacyViGEmMode(mode));

    public void SetSlotEmulationTarget(int slotNumber, EmulationTargetMode target)
    {
        if (slotNumber is < 1 or > MaxPlayerSlots) return;

        lock (_lock)
        {
            if (_disposed) return;

            var slot = _slots[slotNumber - 1];
            // Strict Zero-Physical-Device Guard: never allow an active target on an empty slot
            if (!slot.PhysicalConnected)
            {
                slot.DesiredTarget = EmulationTargetMode.Off;
                DisconnectVirtualTargetLocked(slot);
                ReleaseClientIfNoPhysicalDevicesLocked();
            }
            else
            {
                slot.DesiredTarget = target;
                if (target == EmulationTargetMode.Off)
                {
                    DisconnectVirtualTargetLocked(slot);
                }
                else
                {
                    ConnectVirtualTargetLocked(slotNumber, target);
                }
            }
        }

        StatusChanged?.Invoke();
    }

    /// <summary>
    /// Immediately disconnects and disposes every virtual controller across all 4 slots and
    /// releases the ViGEmBus client handle cleanly.
    /// </summary>
    public void DisconnectAllVirtualControllers()
    {
        lock (_lock)
        {
            foreach (var slot in _slots)
            {
                slot.DesiredTarget = EmulationTargetMode.Off;
                DisconnectVirtualTargetLocked(slot);
            }
            ReleaseClientLocked();
        }
        StatusChanged?.Invoke();
    }

    public bool HasAnyActiveVirtualXbox()
    {
        lock (_lock)
        {
            return _slots.Any(s => s.Xbox360 is not null);
        }
    }

    public bool HasAnyActiveVirtualController()
    {
        lock (_lock)
        {
            return _slots.Any(s => s.Xbox360 is not null || s.Ds4 is not null);
        }
    }

    public VirtualControllerMode GetSlotActiveWireMode(int slotNumber)
    {
        if (slotNumber is < 1 or > MaxPlayerSlots) return VirtualControllerMode.Off;
        lock (_lock) return _slots[slotNumber - 1].ActiveWireMode;
    }

    public EmulationTargetMode GetSlotActiveTarget(int slotNumber)
    {
        if (slotNumber is < 1 or > MaxPlayerSlots) return EmulationTargetMode.Off;
        lock (_lock) return _slots[slotNumber - 1].ActiveTarget;
    }

    public bool IsSlotVirtualConnected(int slotNumber)
    {
        if (slotNumber is < 1 or > MaxPlayerSlots) return false;
        lock (_lock)
        {
            var s = _slots[slotNumber - 1];
            return s.Xbox360 is not null || s.Ds4 is not null;
        }
    }

    private void ReleaseClientIfNoPhysicalDevicesLocked()
    {
        if (_slots.All(s => !s.PhysicalConnected))
        {
            foreach (var slot in _slots)
            {
                slot.DesiredTarget = EmulationTargetMode.Off;
                DisconnectVirtualTargetLocked(slot);
            }
            ReleaseClientLocked();
        }
    }

    private void ReleaseClientLocked()
    {
        if (_client is not null)
        {
            try { _client.Dispose(); } catch { /* ignore */ }
            _client = null;
        }
    }

    private void ConnectVirtualTargetLocked(int slotNumber, EmulationTargetMode target)
    {
        var slot = _slots[slotNumber - 1];

        // Already running exactly this pad: keep it, so games don't see an unplug/replug
        if (slot.PhysicalConnected && !_disposed && slot.ActiveTarget == target &&
            (slot.Xbox360 is not null || slot.Ds4 is not null))
            return;

        DisconnectVirtualTargetLocked(slot);

        // Strict guard: never spawn a virtual controller when no physical controller owns this slot
        if (!slot.PhysicalConnected || _disposed)
            return;

        var wireMode = ControllerCatalog.ToUnderlyingViGEmMode(target);
        if (wireMode == VirtualControllerMode.Off)
            return;

        if (_client is null && !TryInitializeClient())
            return;

        try
        {
            if (wireMode == VirtualControllerMode.Xbox360)
            {
                var pad = _client!.CreateXbox360Controller();
                pad.AutoSubmitReport = false;
                Xbox360FeedbackReceivedEventHandler handler = (_, e) =>
                {
                    SlotGameRumbleReceived?.Invoke(slotNumber, e.LargeMotor, e.SmallMotor);
                    if (slotNumber == 1)
                        GameRumbleReceived?.Invoke(e.LargeMotor, e.SmallMotor);
                };
                pad.FeedbackReceived += handler;
                pad.Connect();
                slot.Xbox360 = pad;
                slot.XboxFeedbackHandler = handler;
                slot.ActiveTarget = target;
                slot.ActiveWireMode = VirtualControllerMode.Xbox360;
            }
            else if (wireMode == VirtualControllerMode.DualShock4)
            {
                var pad = _client!.CreateDualShock4Controller();
                pad.AutoSubmitReport = false;
                pad.Connect();
                slot.Ds4 = pad;
                slot.ActiveTarget = target;
                slot.ActiveWireMode = VirtualControllerMode.DualShock4;

                slot.Ds4FeedbackCts = new CancellationTokenSource();
                var ct = slot.Ds4FeedbackCts.Token;
                _ = Task.Run(() => Ds4FeedbackLoop(slotNumber, pad, ct), ct);
            }
        }
        catch (Exception ex)
        {
            DriverStatusMessage = $"Virtual controller connect failed: {ex.Message}";
            DisconnectVirtualTargetLocked(slot);
        }
    }

    private void Ds4FeedbackLoop(int slotNumber, IDualShock4Controller pad, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var report = pad.AwaitRawOutputReport(250, out bool timedOut)?.ToArray();
                if (timedOut || report is null || report.Length < 6)
                    continue;

                byte largeMotor;
                byte smallMotor;
                if (report[0] == 0x05 && (report[1] & 0x01) != 0)
                {
                    smallMotor = report[4];
                    largeMotor = report[5];
                }
                else if (report.Length >= 5 && report[0] != 0x05)
                {
                    largeMotor = report[4];
                    smallMotor = report[3];
                }
                else
                {
                    continue;
                }

                SlotGameRumbleReceived?.Invoke(slotNumber, largeMotor, smallMotor);
                if (slotNumber == 1)
                    GameRumbleReceived?.Invoke(largeMotor, smallMotor);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                break;
            }
        }
    }

    private static void DisconnectVirtualTargetLocked(VirtualSlotTarget slot)
    {
        if (slot.Ds4FeedbackCts is not null)
        {
            try { slot.Ds4FeedbackCts.Cancel(); } catch { /* ignore */ }
            try { slot.Ds4FeedbackCts.Dispose(); } catch { /* ignore */ }
            slot.Ds4FeedbackCts = null;
        }

        if (slot.Xbox360 is not null)
        {
            try
            {
                if (slot.XboxFeedbackHandler is not null)
                    slot.Xbox360.FeedbackReceived -= slot.XboxFeedbackHandler;
                slot.Xbox360.Disconnect();
            }
            catch { /* ignore */ }
            slot.XboxFeedbackHandler = null;
            slot.Xbox360 = null;
        }

        if (slot.Ds4 is not null)
        {
            try { slot.Ds4.Disconnect(); } catch { /* ignore */ }
            slot.Ds4 = null;
        }

        slot.ActiveTarget = EmulationTargetMode.Off;
        slot.ActiveWireMode = VirtualControllerMode.Off;
    }

    public void SubmitInput(
        in DualSenseInputState input,
        StickDeadzoneSettings sticks,
        double gyroRightStickX,
        double gyroRightStickY,
        bool suppressTouchpadButton,
        int slotNumber = 1)
    {
        if (slotNumber is < 1 or > MaxPlayerSlots) return;

        lock (_lock)
        {
            var slot = _slots[slotNumber - 1];
            if (slot.Xbox360 is null && slot.Ds4 is null)
                return;

            var (lx, ly) = StickMath.ApplyRadialDeadzone(
                input.LeftStickX, input.LeftStickY, sticks.LeftDeadzone, sticks.LeftOuterThreshold);
            var (rx, ry) = StickMath.ApplyRadialDeadzone(
                input.RightStickX, input.RightStickY, sticks.RightDeadzone, sticks.RightOuterThreshold);

            rx = Math.Clamp(rx + gyroRightStickX, -1.0, 1.0);
            ry = Math.Clamp(ry + gyroRightStickY, -1.0, 1.0);

            bool nintendoSwap = ControllerCatalog.IsNintendoSwapFaceLayout(slot.ActiveTarget);

            if (slot.Xbox360 is not null)
            {
                SubmitXbox360(slot.Xbox360, input, lx, ly, rx, ry, nintendoSwap);
            }
            else if (slot.Ds4 is not null)
            {
                SubmitDualShock4(slot.Ds4, input, lx, ly, rx, ry, suppressTouchpadButton);
            }
        }
    }

    private static void SubmitXbox360(
        IXbox360Controller pad,
        in DualSenseInputState input,
        double lx,
        double ly,
        double rx,
        double ry,
        bool nintendoSwap)
    {
        if (nintendoSwap)
        {
            // Nintendo A/B and X/Y positional layout
            pad.SetButtonState(Xbox360Button.B, input.Cross);
            pad.SetButtonState(Xbox360Button.A, input.Circle);
            pad.SetButtonState(Xbox360Button.Y, input.Square);
            pad.SetButtonState(Xbox360Button.X, input.Triangle);
        }
        else
        {
            pad.SetButtonState(Xbox360Button.A, input.Cross);
            pad.SetButtonState(Xbox360Button.B, input.Circle);
            pad.SetButtonState(Xbox360Button.X, input.Square);
            pad.SetButtonState(Xbox360Button.Y, input.Triangle);
        }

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
            foreach (var slot in _slots)
            {
                DisconnectVirtualTargetLocked(slot);
            }
            try { _client?.Dispose(); } catch { /* ignore */ }
            _client = null;
        }
    }
}
