using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Input;

public readonly record struct GyroOutputDelta(
    bool IsActive,
    int MouseDeltaX,
    int MouseDeltaY,
    double RightStickOffsetX,
    double RightStickOffsetY);

/// <summary>
/// Converts calibrated DualSense gyroscope angular velocity (deg/s) into either
/// Windows relative mouse motion or additive right-stick aim deflection.
/// </summary>
public sealed class GyroProcessor
{
    private double _mouseAccumX;
    private double _mouseAccumY;

    public void Reset()
    {
        _mouseAccumX = 0;
        _mouseAccumY = 0;
    }

    public static bool IsActivationSatisfied(in DualSenseInputState input, GyroSettings settings) =>
        settings.ActivationMode switch
        {
            GyroActivationMode.AlwaysOn => true,
            GyroActivationMode.HoldL2 => input.L2Trigger >= settings.L2ActivationThreshold || input.L2Button,
            GyroActivationMode.HoldL1 => input.L1,
            GyroActivationMode.TouchpadTouch => input.Touch0.IsActive || input.Touch1.IsActive,
            _ => false
        };

    public GyroOutputDelta Process(in DualSenseInputState input, GyroSettings settings, double deltaSeconds)
    {
        if (settings.OutputMode == GyroOutputMode.Off || !input.IsFullReport)
        {
            Reset();
            return default;
        }

        if (!IsActivationSatisfied(input, settings))
        {
            Reset();
            return default;
        }

        double dt = Math.Clamp(deltaSeconds, 0.0005, 0.05);
        double dead = Math.Max(0.0, settings.DeadzoneDps);

        // DualSense axes: Yaw = horizontal turn (left is +, right is -), Pitch = vertical tilt (up is +, down is -)
        double yaw = ApplyDeadzone(input.GyroYawDps, dead);
        double pitch = ApplyDeadzone(input.GyroPitchDps, dead);

        // Standard natural aiming: turning controller right (-yaw) moves crosshair right (+X);
        // tilting controller up (+pitch) moves crosshair up (-Y in screen space, -Y in HID stick space).
        double aimX = -yaw * (settings.InvertX ? -1.0 : 1.0) * settings.SensitivityX;
        double aimY = -pitch * (settings.InvertY ? -1.0 : 1.0) * settings.SensitivityY;

        if (settings.OutputMode == GyroOutputMode.Mouse)
        {
            // Convert deg/sec * dt = degrees turned -> pixels (~14 px/deg at 1.0 sensitivity)
            const double pixelsPerDegree = 14.0;
            _mouseAccumX += aimX * dt * pixelsPerDegree;
            _mouseAccumY += aimY * dt * pixelsPerDegree;

            int dx = (int)Math.Truncate(_mouseAccumX);
            int dy = (int)Math.Truncate(_mouseAccumY);
            _mouseAccumX -= dx;
            _mouseAccumY -= dy;

            return new GyroOutputDelta(true, dx, dy, 0, 0);
        }

        if (settings.OutputMode == GyroOutputMode.RightStick)
        {
            // Map angular velocity directly to [-1 .. +1] stick deflection (~120 deg/s = full deflection at 1.0x)
            const double fullDeflectionDps = 120.0;
            double stickX = Math.Clamp(aimX / fullDeflectionDps, -1.0, 1.0);
            double stickY = Math.Clamp(aimY / fullDeflectionDps, -1.0, 1.0);
            return new GyroOutputDelta(true, 0, 0, stickX, stickY);
        }

        return default;
    }

    private static double ApplyDeadzone(double value, double deadzone)
    {
        double abs = Math.Abs(value);
        if (abs <= deadzone)
            return 0.0;
        return Math.CopySign(abs - deadzone, value);
    }
}
