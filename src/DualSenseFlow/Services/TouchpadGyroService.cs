using System.Diagnostics;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Services;

/// <summary>
/// Processes incoming DualSense touchpad and gyroscope data to drive Windows mouse input
/// and/or additive right-stick aim deflection for virtual controllers.
/// </summary>
public sealed class TouchpadGyroService
{
    private readonly TouchpadProcessor _touchpad = new();
    private readonly GyroProcessor _gyro = new();
    private long _lastGyroTicks;

    public bool IsGyroAimActive { get; private set; }

    public void Reset()
    {
        var release = _touchpad.ReleaseAndReset();
        if (release.LeftUp) NativeInputInjector.LeftUp();
        if (release.RightUp) NativeInputInjector.RightUp();
        _gyro.Reset();
        _lastGyroTicks = 0;
        IsGyroAimActive = false;
    }

    public (double RightStickOffsetX, double RightStickOffsetY) ProcessFrame(
        in DualSenseInputState input,
        TouchpadSettings touchpadSettings,
        GyroSettings gyroSettings)
    {
        long nowMs = Environment.TickCount64;
        var touchDelta = _touchpad.Process(input, touchpadSettings, nowMs);

        long nowTicks = input.ReceivedTimestampTicks != 0
            ? input.ReceivedTimestampTicks
            : Stopwatch.GetTimestamp();

        double dt = _lastGyroTicks > 0
            ? (nowTicks - _lastGyroTicks) / (double)Stopwatch.Frequency
            : 0.004;
        _lastGyroTicks = nowTicks;

        var gyroDelta = _gyro.Process(input, gyroSettings, dt);
        IsGyroAimActive = gyroDelta.IsActive;

        int totalMoveX = touchDelta.MoveX + gyroDelta.MouseDeltaX;
        int totalMoveY = touchDelta.MoveY + gyroDelta.MouseDeltaY;

        if (totalMoveX != 0 || totalMoveY != 0)
        {
            NativeInputInjector.MoveMouseRelative(totalMoveX, totalMoveY);
        }

        if (touchDelta.LeftDown) NativeInputInjector.LeftDown();
        if (touchDelta.LeftUp) NativeInputInjector.LeftUp();
        if (touchDelta.RightDown) NativeInputInjector.RightDown();
        if (touchDelta.RightUp) NativeInputInjector.RightUp();
        if (touchDelta.TapLeftClick) NativeInputInjector.LeftClick();
        if (touchDelta.TapRightClick) NativeInputInjector.RightClick();

        if (touchDelta.ScrollVertical != 0)
            NativeInputInjector.ScrollVertical(touchDelta.ScrollVertical);
        if (touchDelta.ScrollHorizontal != 0)
            NativeInputInjector.ScrollHorizontal(touchDelta.ScrollHorizontal);

        return (gyroDelta.RightStickOffsetX, gyroDelta.RightStickOffsetY);
    }
}
