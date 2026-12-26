using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace DualSenseFlow.Controls;

/// <summary>
/// High-DPI theme-aware custom WPF vector visualizer rendering a minimalist DualSense controller
/// with live analog sticks + radial deadzone rings, L2/R2 trigger bars, face buttons, D-pad,
/// bumpers, touchpad dual-finger contacts, player LEDs, and glowing live RGB lightbar.
/// </summary>
public sealed class DualSenseVisualizerControl : FrameworkElement
{
    public static readonly DependencyProperty InputStateProperty = DependencyProperty.Register(
        nameof(InputState), typeof(DualSenseInputState), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(DualSenseInputState.Neutral, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LightbarColorProperty = DependencyProperty.Register(
        nameof(LightbarColor), typeof(RgbColor), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(RgbColor.PlayStationBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LeftDeadzoneProperty = DependencyProperty.Register(
        nameof(LeftDeadzone), typeof(double), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(0.08, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RightDeadzoneProperty = DependencyProperty.Register(
        nameof(RightDeadzone), typeof(double), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(0.08, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlayerLedMaskProperty = DependencyProperty.Register(
        nameof(PlayerLedMask), typeof(byte), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(DualSenseConstants.PlayerLedMask1, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsControllerConnectedProperty = DependencyProperty.Register(
        nameof(IsControllerConnected), typeof(bool), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    // Theme-bound visual brushes (adapt instantaneously across all 4 themes & accents)
    public static readonly DependencyProperty ShellFillProperty = DependencyProperty.Register(
        nameof(ShellFill), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(27, 30, 40))), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShellInnerFillProperty = DependencyProperty.Register(
        nameof(ShellInnerFill), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(18, 20, 27))), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TouchpadFillProperty = DependencyProperty.Register(
        nameof(TouchpadFill), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(12, 14, 19))), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ButtonIdleFillProperty = DependencyProperty.Register(
        nameof(ButtonIdleFill), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(40, 44, 58))), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OutlineBrushProperty = DependencyProperty.Register(
        nameof(OutlineBrush), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(57, 64, 84))), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MutedTextBrushProperty = DependencyProperty.Register(
        nameof(MutedTextBrush), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(142, 150, 168))), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(MediaBrush), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(MediaColor.FromRgb(220, 225, 234))), FrameworkPropertyMetadataOptions.AffectsRender));

    public DualSenseInputState InputState { get => (DualSenseInputState)GetValue(InputStateProperty); set => SetValue(InputStateProperty, value); }
    public RgbColor LightbarColor { get => (RgbColor)GetValue(LightbarColorProperty); set => SetValue(LightbarColorProperty, value); }
    public double LeftDeadzone { get => (double)GetValue(LeftDeadzoneProperty); set => SetValue(LeftDeadzoneProperty, value); }
    public double RightDeadzone { get => (double)GetValue(RightDeadzoneProperty); set => SetValue(RightDeadzoneProperty, value); }
    public byte PlayerLedMask { get => (byte)GetValue(PlayerLedMaskProperty); set => SetValue(PlayerLedMaskProperty, value); }
    public bool IsControllerConnected { get => (bool)GetValue(IsControllerConnectedProperty); set => SetValue(IsControllerConnectedProperty, value); }

    public MediaBrush ShellFill { get => (MediaBrush)GetValue(ShellFillProperty); set => SetValue(ShellFillProperty, value); }
    public MediaBrush ShellInnerFill { get => (MediaBrush)GetValue(ShellInnerFillProperty); set => SetValue(ShellInnerFillProperty, value); }
    public MediaBrush TouchpadFill { get => (MediaBrush)GetValue(TouchpadFillProperty); set => SetValue(TouchpadFillProperty, value); }
    public MediaBrush ButtonIdleFill { get => (MediaBrush)GetValue(ButtonIdleFillProperty); set => SetValue(ButtonIdleFillProperty, value); }
    public MediaBrush OutlineBrush { get => (MediaBrush)GetValue(OutlineBrushProperty); set => SetValue(OutlineBrushProperty, value); }
    public MediaBrush MutedTextBrush { get => (MediaBrush)GetValue(MutedTextBrushProperty); set => SetValue(MutedTextBrushProperty, value); }
    public MediaBrush AccentBrush { get => (MediaBrush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }

    private static readonly Typeface UiTypeface = new(new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly StreamGeometry CachedShellGeometry = BuildDualSenseBodyGeometry();

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }

    protected override WpfSize MeasureOverride(WpfSize availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 540 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? 285 : Math.Min(availableSize.Height, w * 0.54);
        return new WpfSize(w, Math.Max(220, h));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 40 || h < 40)
            return;

        const double designW = 560.0;
        const double designH = 300.0;
        double scale = Math.Min(w / designW, h / designH);
        double offsetX = (w - designW * scale) * 0.5;
        double offsetY = (h - designH * scale) * 0.5;

        dc.PushTransform(new TranslateTransform(offsetX, offsetY));
        dc.PushTransform(new ScaleTransform(scale, scale));

        var input = InputState;
        var rgb = LightbarColor;
        var lightbarColor = MediaColor.FromRgb(rgb.R, rgb.G, rgb.B);
        var lightbarBrush = new SolidColorBrush(lightbarColor);
        var glowBrush = new SolidColorBrush(MediaColor.FromArgb(56, rgb.R, rgb.G, rgb.B));

        var shellPen = new MediaPen(OutlineBrush, 1.35);
        var subtlePen = new MediaPen(OutlineBrush, 0.95);
        var accentBrush = AccentBrush ?? lightbarBrush;
        var accentColor = (accentBrush as SolidColorBrush)?.Color ?? lightbarColor;
        var deadzoneFill = new SolidColorBrush(MediaColor.FromArgb(34, accentColor.R, accentColor.G, accentColor.B));
        var deadzonePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(135, accentColor.R, accentColor.G, accentColor.B)), 1.0);

        // 1. L2 / R2 Analog Trigger Pressure Bars
        DrawTriggerBar(dc, new Rect(98, 12, 86, 14), input.L2Trigger, "L2", accentBrush, subtlePen);
        DrawTriggerBar(dc, new Rect(376, 12, 86, 14), input.R2Trigger, "R2", accentBrush, subtlePen);

        // 2. L1 / R1 Shoulder Bumpers
        DrawRoundedRect(dc, new Rect(104, 34, 74, 14), 6, input.L1 ? accentBrush : ButtonIdleFill, subtlePen);
        DrawRoundedRect(dc, new Rect(382, 34, 74, 14), 6, input.R1 ? accentBrush : ButtonIdleFill, subtlePen);
        DrawLabel(dc, "L1", 141, 35, 9.5, input.L1 ? MediaBrushes.Black : MutedTextBrush);
        DrawLabel(dc, "R1", 419, 35, 9.5, input.R1 ? MediaBrushes.Black : MutedTextBrush);

        // 3. DualSense Ergonomic Shell Silhouette
        dc.DrawGeometry(ShellFill, shellPen, CachedShellGeometry);

        // Inner recessed faceplate around sticks
        var innerGeo = new RectangleGeometry(new Rect(156, 142, 248, 86), 24, 24);
        dc.DrawGeometry(ShellInnerFill, subtlePen, innerGeo);

        // 4. Touchpad + Live Glowing RGB Lightbar Strip
        var touchRect = new Rect(194, 56, 172, 74);
        var glowRect = new Rect(touchRect.X - 3.5, touchRect.Y - 2.5, touchRect.Width + 7, touchRect.Height + 5);
        dc.DrawRoundedRectangle(glowBrush, null, glowRect, 11, 11);

        var lightbarPen = new MediaPen(lightbarBrush, 2.3);
        dc.DrawRoundedRectangle(
            input.TouchpadClick ? ButtonIdleFill : TouchpadFill,
            lightbarPen,
            touchRect,
            10,
            10);

        // Live Touchpad finger dots
        DrawTouchPoint(dc, touchRect, input.Touch0, lightbarBrush);
        DrawTouchPoint(dc, touchRect, input.Touch1, new SolidColorBrush(MediaColor.FromRgb(224, 164, 88)));

        // 5 White Player Indicator LEDs below touchpad
        byte ledMask = PlayerLedMask;
        for (int i = 0; i < 5; i++)
        {
            bool lit = (ledMask & (1 << i)) != 0;
            double lx = 250 + i * 15;
            double ly = 135;
            dc.DrawEllipse(
                lit ? MediaBrushes.White : ButtonIdleFill,
                lit ? null : subtlePen,
                new WpfPoint(lx, ly),
                2.3,
                2.3);
        }

        // 5. Create & Options pill buttons
        DrawRoundedRect(dc, new Rect(168, 66, 14, 24), 5, input.Create ? accentBrush : ButtonIdleFill, subtlePen);
        DrawRoundedRect(dc, new Rect(378, 66, 14, 24), 5, input.Options ? accentBrush : ButtonIdleFill, subtlePen);

        // 6. D-Pad
        DrawDPad(dc, 122, 118, input, accentBrush, subtlePen);

        // 7. Face Buttons (Muted luxury hues when idle, vibrant on press)
        DrawFaceButton(dc, 438, 92, "△", input.Triangle, MediaColor.FromRgb(92, 196, 145), subtlePen);
        DrawFaceButton(dc, 466, 118, "○", input.Circle, MediaColor.FromRgb(234, 118, 128), subtlePen);
        DrawFaceButton(dc, 438, 144, "✕", input.Cross, MediaColor.FromRgb(122, 168, 232), subtlePen);
        DrawFaceButton(dc, 410, 118, "□", input.Square, MediaColor.FromRgb(218, 138, 190), subtlePen);

        // 8. Analog Sticks with Live Deadzone Rings
        DrawAnalogStick(dc, new WpfPoint(214, 185), 32, input.LeftStickX, input.LeftStickY, input.L3, LeftDeadzone, accentBrush, deadzoneFill, deadzonePen, subtlePen, "L");
        DrawAnalogStick(dc, new WpfPoint(346, 185), 32, input.RightStickX, input.RightStickY, input.R3, RightDeadzone, accentBrush, deadzoneFill, deadzonePen, subtlePen, "R");

        // 9. PS Home & Mic Mute center buttons
        dc.DrawEllipse(input.PsButton ? accentBrush : ButtonIdleFill, subtlePen, new WpfPoint(280, 178), 11, 11);
        DrawLabel(dc, "PS", 280, 172, 8.5, input.PsButton ? MediaBrushes.Black : MutedTextBrush);

        DrawRoundedRect(
            dc,
            new Rect(270, 202, 20, 7),
            3,
            input.MuteButton ? new SolidColorBrush(MediaColor.FromRgb(224, 164, 88)) : ButtonIdleFill,
            subtlePen);

        // 10. Disconnected subtle hint
        if (!IsControllerConnected)
        {
            DrawLabel(dc, "Connect a DualSense via USB-C or Bluetooth to view live telemetry", 280, 266, 11.5, MutedTextBrush);
        }

        dc.Pop();
        dc.Pop();
    }

    private static StreamGeometry BuildDualSenseBodyGeometry()
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new WpfPoint(126, 52), isFilled: true, isClosed: true);
        ctx.LineTo(new WpfPoint(434, 52), true, false);
        ctx.BezierTo(new WpfPoint(494, 54), new WpfPoint(518, 112), new WpfPoint(508, 190), true, false);
        ctx.BezierTo(new WpfPoint(502, 245), new WpfPoint(476, 282), new WpfPoint(444, 278), true, false);
        ctx.BezierTo(new WpfPoint(416, 274), new WpfPoint(394, 242), new WpfPoint(378, 224), true, false);
        ctx.LineTo(new WpfPoint(182, 224), true, false);
        ctx.BezierTo(new WpfPoint(166, 242), new WpfPoint(144, 274), new WpfPoint(116, 278), true, false);
        ctx.BezierTo(new WpfPoint(84, 282), new WpfPoint(58, 245), new WpfPoint(52, 190), true, false);
        ctx.BezierTo(new WpfPoint(42, 112), new WpfPoint(66, 54), new WpfPoint(126, 52), true, false);
        g.Freeze();
        return g;
    }

    private void DrawTriggerBar(DrawingContext dc, Rect rect, byte value, string label, MediaBrush fillBrush, MediaPen pen)
    {
        dc.DrawRoundedRectangle(ShellInnerFill, pen, rect, 5, 5);
        double pct = value / 255.0;
        if (pct > 0.01)
        {
            var fillRect = new Rect(rect.X + 1, rect.Y + 1, (rect.Width - 2) * pct, rect.Height - 2);
            dc.DrawRoundedRectangle(fillBrush, null, fillRect, 4, 4);
        }
        DrawLabel(dc, $"{label} {Math.Round(pct * 100):0}%", rect.X + rect.Width * 0.5, rect.Y + 1, 9, MutedTextBrush);
    }

    private static void DrawTouchPoint(DrawingContext dc, Rect touchRect, TouchPointState pt, MediaBrush brush)
    {
        if (!pt.IsActive) return;

        double nx = Math.Clamp((double)pt.X / DualSenseConstants.TouchpadMaxX, 0, 1);
        double ny = Math.Clamp((double)pt.Y / DualSenseConstants.TouchpadMaxY, 0, 1);
        double px = touchRect.X + 6 + nx * (touchRect.Width - 12);
        double py = touchRect.Y + 6 + ny * (touchRect.Height - 12);
        dc.DrawEllipse(brush, new MediaPen(MediaBrushes.White, 1.1), new WpfPoint(px, py), 5.2, 5.2);
    }

    private void DrawDPad(DrawingContext dc, double cx, double cy, in DualSenseInputState input, MediaBrush activeBrush, MediaPen pen)
    {
        DrawRoundedRect(dc, new Rect(cx - 10, cy - 32, 20, 22), 4, input.DPadUp ? activeBrush : ButtonIdleFill, pen);
        DrawRoundedRect(dc, new Rect(cx - 10, cy + 10, 20, 22), 4, input.DPadDown ? activeBrush : ButtonIdleFill, pen);
        DrawRoundedRect(dc, new Rect(cx - 32, cy - 10, 22, 20), 4, input.DPadLeft ? activeBrush : ButtonIdleFill, pen);
        DrawRoundedRect(dc, new Rect(cx + 10, cy - 10, 22, 20), 4, input.DPadRight ? activeBrush : ButtonIdleFill, pen);
        dc.DrawEllipse(ShellInnerFill, null, new WpfPoint(cx, cy), 5.5, 5.5);
    }

    private void DrawFaceButton(DrawingContext dc, double cx, double cy, string symbol, bool pressed, MediaColor activeColor, MediaPen pen)
    {
        var fill = pressed ? new SolidColorBrush(activeColor) : ButtonIdleFill;
        var stroke = pressed ? new MediaPen(MediaBrushes.White, 1.2) : pen;
        dc.DrawEllipse(fill, stroke, new WpfPoint(cx, cy), 12.2, 12.2);
        DrawLabel(dc, symbol, cx, cy - 7, 10.5, pressed ? MediaBrushes.White : new SolidColorBrush(activeColor));
    }

    private void DrawAnalogStick(
        DrawingContext dc,
        WpfPoint center,
        double radius,
        byte rawX,
        byte rawY,
        bool pressed,
        double deadzone,
        MediaBrush accentBrush,
        MediaBrush deadzoneFill,
        MediaPen deadzonePen,
        MediaPen subtlePen,
        string tag)
    {
        dc.DrawEllipse(
            pressed ? ButtonIdleFill : TouchpadFill,
            pressed ? new MediaPen(accentBrush, 1.8) : subtlePen,
            center,
            radius,
            radius);

        dc.DrawLine(subtlePen, new WpfPoint(center.X - radius + 4, center.Y), new WpfPoint(center.X + radius - 4, center.Y));
        dc.DrawLine(subtlePen, new WpfPoint(center.X, center.Y - radius + 4), new WpfPoint(center.X, center.Y + radius - 4));

        double deadRadius = Math.Clamp(deadzone, 0.0, 0.6) * (radius - 4);
        if (deadRadius > 1.5)
        {
            dc.DrawEllipse(deadzoneFill, deadzonePen, center, deadRadius, deadRadius);
        }

        double nx = StickMath.NormalizeAxis(rawX);
        double ny = StickMath.NormalizeAxis(rawY);
        double mag = Math.Sqrt(nx * nx + ny * ny);
        if (mag > 1.0) { nx /= mag; ny /= mag; }

        double maxTravel = radius - 6;
        var dotCenter = new WpfPoint(center.X + nx * maxTravel, center.Y + ny * maxTravel);
        dc.DrawEllipse(accentBrush, new MediaPen(ShellFill, 1.2), dotCenter, 6.2, 6.2);

        DrawLabel(dc, tag, center.X, center.Y + radius + 3, 9, MutedTextBrush);
    }

    private static void DrawRoundedRect(DrawingContext dc, Rect rect, double radius, MediaBrush fill, MediaPen pen) =>
        dc.DrawRoundedRectangle(fill, pen, rect, radius, radius);

    private static void DrawLabel(DrawingContext dc, string text, double centerX, double topY, double fontSize, MediaBrush brush)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            UiTypeface,
            fontSize,
            brush,
            1.0);
        dc.DrawText(ft, new WpfPoint(centerX - ft.Width * 0.5, topY));
    }
}
