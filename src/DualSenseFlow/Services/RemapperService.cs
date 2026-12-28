using System.Diagnostics;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Remapping;

namespace DualSenseFlow.Services;

/// <summary>
/// Thread-safe daemon service that feeds active controller frames into <see cref="RemapperProcessor"/>
/// and injects keyboard, combo, mouse, scroll, and media events via <see cref="NativeInputInjector"/>.
/// Runs with zero WPF overhead inside the background daemon.
/// </summary>
public sealed class RemapperService
{
    private sealed class Win32RemapSink : IRemapOutputSink
    {
        public void PressAction(string action) => NativeInputInjector.PressAction(action);
        public void ReleaseAction(string action) => NativeInputInjector.ReleaseAction(action);
        public void SetKeyState(string keyName, bool isDown) => NativeInputInjector.SetKeyState(keyName, isDown);
        public void MoveMouse(int dx, int dy) => NativeInputInjector.MoveMouseRelative(dx, dy);
        public void ScrollWheel(int notches, bool horizontal) => NativeInputInjector.ScrollWheelNotches(notches, horizontal);
    }

    private readonly object _lock = new();
    private readonly RemapperProcessor _processor = new(new Win32RemapSink());
    private static readonly double InvStopwatchFreq = 1.0 / Stopwatch.Frequency;

    /// <summary>
    /// Processes an input frame from the active controller. Returns true when the PS/Home + Create/Back
    /// hardware toggle combo triggered on this frame.
    /// </summary>
    public bool ProcessFrame(in DualSenseInputState input, RemapperProfileConfig? profileConfig, AppSettings settings)
    {
        double nowSec = Stopwatch.GetTimestamp() * InvStopwatchFreq;
        lock (_lock)
        {
            return _processor.ProcessFrame(
                in input,
                profileConfig,
                settings.RemappingEnabled,
                settings.ToggleRemappingComboEnabled,
                settings.RemapTriggerThreshold,
                settings.RemapTurboRateHz,
                nowSec);
        }
    }

    public void ReleaseAll()
    {
        lock (_lock)
        {
            _processor.ReleaseAll();
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _processor.Reset();
        }
    }
}
