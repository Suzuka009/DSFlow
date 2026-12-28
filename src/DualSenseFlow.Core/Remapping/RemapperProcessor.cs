using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Remapping;

/// <summary>
/// Platform-agnostic output sink for remapped keyboard, mouse, and wheel events.
/// Implemented via Win32 SendInput in DSFlow and mocked cleanly in unit tests.
/// </summary>
public interface IRemapOutputSink
{
    void PressAction(string action);
    void ReleaseAction(string action);
    void SetKeyState(string keyName, bool isDown);
    void MoveMouse(int dx, int dy);
    void ScrollWheel(int notches, bool horizontal);
}

/// <summary>
/// Pure-logic controller remapping state machine ported from NovaDock's Engine:
/// handles per-button bindings, Turbo rapid-fire, hold-to-repeat wheel scrolling,
/// trigger press thresholds, Left/Right Stick -> Mouse/WASD/Arrows/Scroll with sub-pixel
/// accumulation, and the PS/Home + Create/Back hardware toggle combo with release-latch safety.
/// </summary>
public sealed class RemapperProcessor
{
    private readonly IRemapOutputSink _sink;
    private readonly Dictionary<string, string> _heldActions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (double NextToggleSec, bool IsDown)> _turboStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _wheelNextSec = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _leftDirKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _rightDirKeys = new(StringComparer.OrdinalIgnoreCase);

    private double _mouseAccX;
    private double _mouseAccY;
    private double _scrollAccX;
    private double _scrollAccY;

    private bool _comboDown;
    private bool _comboLatch;
    private double _lastTimestampSec = -1;

    public RemapperProcessor(IRemapOutputSink sink)
    {
        _sink = sink;
    }

    /// <summary>
    /// Processes one controller input frame. Returns true if the PS/Home + Create/Back
    /// hardware toggle combo fired on this frame (caller should flip and persist RemappingEnabled).
    /// </summary>
    public bool ProcessFrame(
        in DualSenseInputState input,
        RemapperProfileConfig? config,
        bool remappingEnabled,
        bool toggleComboEnabled,
        double triggerThreshold,
        int turboRateHz,
        double timestampSec)
    {
        double dt = _lastTimestampSec < 0
            ? 0.004
            : Math.Clamp(timestampSec - _lastTimestampSec, 0.0, 0.05);
        _lastTimestampSec = timestampSec;

        bool home = input.PsButton;
        bool back = input.Create;
        bool combo = toggleComboEnabled && home && back;
        bool toggled = false;

        if (combo && !_comboDown)
        {
            toggled = true;
            remappingEnabled = !remappingEnabled;
            ReleaseAll();
        }
        _comboDown = combo;

        // After firing Home + Back, ignore both until BOTH are released so letting go of one
        // button slightly earlier never misfires the other button's binding.
        if (combo)
        {
            _comboLatch = true;
        }
        else if (!home && !back)
        {
            _comboLatch = false;
        }

        if (!remappingEnabled || combo || config is null)
        {
            if (_heldActions.Count > 0 || _leftDirKeys.Count > 0 || _rightDirKeys.Count > 0)
                ReleaseAll();
            return toggled;
        }

        double clampedTrigger = Math.Clamp(triggerThreshold, 0.05, 0.98);
        double rate = Math.Clamp(turboRateHz, 1, 60);

        ApplyButtons(input, config, clampedTrigger, rate, timestampSec);

        double lx = StickMath.NormalizeAxis(input.LeftStickX);
        double ly = StickMath.NormalizeAxis(input.LeftStickY);
        double rx = StickMath.NormalizeAxis(input.RightStickX);
        double ry = StickMath.NormalizeAxis(input.RightStickY);

        ApplyStick(config.LeftStick, lx, ly, dt, _leftDirKeys);
        ApplyStick(config.RightStick, rx, ry, dt, _rightDirKeys);

        return toggled;
    }

    public void ReleaseAll()
    {
        foreach (var kv in _heldActions)
        {
            bool currentlyDown = !_turboStates.TryGetValue(kv.Key, out var turbo) || turbo.IsDown;
            if (currentlyDown)
                _sink.ReleaseAction(kv.Value);
        }

        _heldActions.Clear();
        _turboStates.Clear();
        _wheelNextSec.Clear();

        foreach (string key in _leftDirKeys)
            _sink.SetKeyState(key, isDown: false);
        _leftDirKeys.Clear();

        foreach (string key in _rightDirKeys)
            _sink.SetKeyState(key, isDown: false);
        _rightDirKeys.Clear();

        _mouseAccX = 0;
        _mouseAccY = 0;
        _scrollAccX = 0;
        _scrollAccY = 0;
    }

    public void Reset()
    {
        ReleaseAll();
        _comboDown = false;
        _comboLatch = false;
        _lastTimestampSec = -1;
    }

    private void ApplyButtons(
        in DualSenseInputState input,
        RemapperProfileConfig config,
        double triggerThreshold,
        double turboRateHz,
        double nowSec)
    {
        var binds = config.Buttons;
        var turbo = config.Turbo;

        foreach (string controlId in RemapControlIds.AllButtonIds)
        {
            binds.TryGetValue(controlId, out string? action);
            bool down = IsControlPressed(input, controlId, triggerThreshold);

            if (_comboLatch && (controlId == RemapControlIds.Ps || controlId == RemapControlIds.Create))
                down = false;

            if (_heldActions.TryGetValue(controlId, out string? heldAction) &&
                (!down || !string.Equals(heldAction, action, StringComparison.OrdinalIgnoreCase)))
            {
                bool isDownNow = !_turboStates.TryGetValue(controlId, out var tState) || tState.IsDown;
                if (isDownNow)
                    _sink.ReleaseAction(heldAction);

                _heldActions.Remove(controlId);
                _turboStates.Remove(controlId);
                _wheelNextSec.Remove(controlId);
                heldAction = null;
            }

            if (string.IsNullOrWhiteSpace(action) || !down)
                continue;

            if (heldAction is null)
            {
                _sink.PressAction(action);
                _heldActions[controlId] = action;

                if (turbo is not null && turbo.TryGetValue(controlId, out bool turboOn) && turboOn)
                {
                    _turboStates[controlId] = (nowSec + 0.5 / turboRateHz, true);
                }

                if (RemapActionCatalog.HasWheel(action))
                {
                    _wheelNextSec[controlId] = nowSec + 0.25;
                }
                continue;
            }

            if (_turboStates.TryGetValue(controlId, out var turboEntry))
            {
                if (nowSec >= turboEntry.NextToggleSec)
                {
                    if (turboEntry.IsDown)
                        _sink.ReleaseAction(action);
                    else
                        _sink.PressAction(action);

                    _turboStates[controlId] = (nowSec + 0.5 / turboRateHz, !turboEntry.IsDown);
                }
            }
            else if (_wheelNextSec.TryGetValue(controlId, out double nextWheel) && nowSec >= nextWheel)
            {
                _sink.PressAction(action);
                _sink.ReleaseAction(action);
                _wheelNextSec[controlId] = nowSec + 0.08;
            }
        }
    }

    private void ApplyStick(StickRemapConfig? cfg, double x, double y, double dt, HashSet<string> currentKeys)
    {
        var mode = cfg?.Mode ?? StickRemapMode.Off;
        double dz = Math.Clamp(cfg?.Deadzone ?? 0.10, 0.0, 0.45);
        double speed = Math.Clamp(cfg?.Speed ?? 5.0, 0.5, 20.0);

        var (ux, uy, mag) = ComputeStickVector(x, y, dz);
        var wantedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (mode == StickRemapMode.Mouse && mag > 0)
        {
            double vel = Math.Pow(mag, 1.6) * speed * 260.0 * dt;
            _mouseAccX += ux * vel;
            _mouseAccY += uy * vel;
            int ix = (int)_mouseAccX;
            int iy = (int)_mouseAccY;
            _mouseAccX -= ix;
            _mouseAccY -= iy;
            if (ix != 0 || iy != 0)
                _sink.MoveMouse(ix, iy);
        }
        else if (mode == StickRemapMode.Scroll && mag > 0)
        {
            double rate = speed * 4.0 * mag * dt;
            _scrollAccY += -uy * rate;
            _scrollAccX += ux * rate;
            int ny = (int)_scrollAccY;
            int nx = (int)_scrollAccX;
            _scrollAccY -= ny;
            _scrollAccX -= nx;
            if (ny != 0) _sink.ScrollWheel(ny, horizontal: false);
            if (nx != 0) _sink.ScrollWheel(nx, horizontal: true);
        }
        else if (mode is StickRemapMode.Wasd or StickRemapMode.Arrows && mag > 0)
        {
            string up = mode == StickRemapMode.Wasd ? "W" : "Up";
            string left = mode == StickRemapMode.Wasd ? "A" : "Left";
            string down = mode == StickRemapMode.Wasd ? "S" : "Down";
            string right = mode == StickRemapMode.Wasd ? "D" : "Right";

            double px = ux * mag;
            double py = uy * mag;
            if (py < -0.4) wantedKeys.Add(up);
            if (px < -0.4) wantedKeys.Add(left);
            if (py > 0.4) wantedKeys.Add(down);
            if (px > 0.4) wantedKeys.Add(right);
        }

        foreach (string released in currentKeys)
        {
            if (!wantedKeys.Contains(released))
                _sink.SetKeyState(released, isDown: false);
        }

        foreach (string pressed in wantedKeys)
        {
            if (!currentKeys.Contains(pressed))
                _sink.SetKeyState(pressed, isDown: true);
        }

        currentKeys.Clear();
        foreach (string k in wantedKeys)
            currentKeys.Add(k);
    }

    public static (double Ux, double Uy, double Magnitude) ComputeStickVector(double x, double y, double deadzone)
    {
        double m = Math.Sqrt(x * x + y * y);
        if (m <= deadzone || m <= 1e-9)
            return (0.0, 0.0, 0.0);

        double rescaled = Math.Min(1.0, (m - deadzone) / Math.Max(1e-6, 1.0 - deadzone));
        return (x / m, y / m, rescaled);
    }

    public static bool IsControlPressed(in DualSenseInputState input, string controlId, double triggerThreshold = 0.5) => controlId switch
    {
        RemapControlIds.Cross => input.Cross,
        RemapControlIds.Circle => input.Circle,
        RemapControlIds.Square => input.Square,
        RemapControlIds.Triangle => input.Triangle,
        RemapControlIds.L1 => input.L1,
        RemapControlIds.R1 => input.R1,
        RemapControlIds.L2 => input.L2Trigger >= (int)Math.Round(triggerThreshold * 255.0),
        RemapControlIds.R2 => input.R2Trigger >= (int)Math.Round(triggerThreshold * 255.0),
        RemapControlIds.Create => input.Create,
        RemapControlIds.Options => input.Options,
        RemapControlIds.Ps => input.PsButton,
        RemapControlIds.DPadUp => input.DPadUp,
        RemapControlIds.DPadDown => input.DPadDown,
        RemapControlIds.DPadLeft => input.DPadLeft,
        RemapControlIds.DPadRight => input.DPadRight,
        RemapControlIds.L3 => input.L3,
        RemapControlIds.R3 => input.R3,
        RemapControlIds.Touchpad => input.TouchpadClick,
        RemapControlIds.Mute => input.MuteButton,
        _ => false
    };
}
