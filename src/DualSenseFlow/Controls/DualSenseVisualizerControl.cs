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
/// High-DPI theme-aware 1:1 multi-controller vector visualizer supporting PlayStation (PS5 DualSense / Edge,
/// PS4 DS4, PS3/PS2/PS1), Xbox (Series X|S, One, 360, Original), and Nintendo Switch (Pro Controller &amp;
/// Joy-Con L/R/Dual Pair rendered in their real SPI Flash physical colors).
/// Caches static geometries, brushes, and pens to minimize per-frame GC allocations.
/// </summary>
public sealed class DualSenseVisualizerControl : FrameworkElement
{
    private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DualSenseVisualizerControl ctrl)
            ctrl.InvalidateVisual();
    }

    public static readonly DependencyProperty InputStateProperty = DependencyProperty.Register(
        nameof(InputState), typeof(DualSenseInputState), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(DualSenseInputState.Neutral, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty HardwareTypeProperty = DependencyProperty.Register(
        nameof(HardwareType), typeof(ControllerHardwareType), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(ControllerHardwareType.DualSense, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty SwitchColorsProperty = DependencyProperty.Register(
        nameof(SwitchColors), typeof(SwitchControllerColors), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty AssignedPlayerSlotProperty = DependencyProperty.Register(
        nameof(AssignedPlayerSlot), typeof(int), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty LightbarColorProperty = DependencyProperty.Register(
        nameof(LightbarColor), typeof(RgbColor), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(RgbColor.PlayStationBlue, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty LeftDeadzoneProperty = DependencyProperty.Register(
        nameof(LeftDeadzone), typeof(double), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(0.08, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty RightDeadzoneProperty = DependencyProperty.Register(
        nameof(RightDeadzone), typeof(double), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(0.08, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty PlayerLedMaskProperty = DependencyProperty.Register(
        nameof(PlayerLedMask), typeof(byte), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(DualSenseConstants.PlayerLedMask1, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

    public static readonly DependencyProperty IsControllerConnectedProperty = DependencyProperty.Register(
        nameof(IsControllerConnected), typeof(bool), typeof(DualSenseVisualizerControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnVisualPropertyChanged));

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
    public ControllerHardwareType HardwareType { get => (ControllerHardwareType)GetValue(HardwareTypeProperty); set => SetValue(HardwareTypeProperty, value); }
    public SwitchControllerColors? SwitchColors { get => (SwitchControllerColors?)GetValue(SwitchColorsProperty); set => SetValue(SwitchColorsProperty, value); }
    public int AssignedPlayerSlot { get => (int)GetValue(AssignedPlayerSlotProperty); set => SetValue(AssignedPlayerSlotProperty, value); }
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

    private static readonly Typeface UiTypeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly StreamGeometry DualSenseGeometry = BuildDualSenseBodyGeometry();
    private static readonly StreamGeometry XboxGeometry = BuildXboxBodyGeometry();
    private static readonly StreamGeometry SwitchProGeometry = BuildSwitchProBodyGeometry();
    private static readonly SolidColorBrush AmberBrush = Freeze(new SolidColorBrush(MediaColor.FromRgb(224, 164, 88)));
    private static readonly SolidColorBrush XboxGreenBrush = Freeze(new SolidColorBrush(MediaColor.FromRgb(74, 222, 128)));
    private static readonly SolidColorBrush SwitchLedGreen = Freeze(new SolidColorBrush(MediaColor.FromRgb(74, 222, 128)));
    private static readonly MediaPen WhiteThinPen = Freeze(new MediaPen(MediaBrushes.White, 1.1));

    // Cached dynamic pens to avoid per-frame allocations
    private MediaBrush? _cachedOutlineSrc;
    private MediaPen _shellPen = Freeze(new MediaPen(MediaBrushes.Gray, 1.35));
    private MediaPen _subtlePen = Freeze(new MediaPen(MediaBrushes.Gray, 0.95));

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
        if (w < 40 || h < 40) return;

        if (!ReferenceEquals(_cachedOutlineSrc, OutlineBrush) && OutlineBrush is not null)
        {
            _cachedOutlineSrc = OutlineBrush;
            _shellPen = Freeze(new MediaPen(OutlineBrush, 1.35));
            _subtlePen = Freeze(new MediaPen(OutlineBrush, 0.95));
        }

        const double designW = 560.0;
        const double designH = 300.0;
        double scale = Math.Min(w / designW, h / designH);
        double offsetX = (w - designW * scale) * 0.5;
        double offsetY = (h - designH * scale) * 0.5;

        dc.PushTransform(new TranslateTransform(offsetX, offsetY));
        dc.PushTransform(new ScaleTransform(scale, scale));

        var hw = HardwareType == ControllerHardwareType.None ? ControllerHardwareType.DualSense : HardwareType;
        var family = ControllerCatalog.GetFamily(hw);

        switch (family)
        {
            case ControllerFamily.Xbox:
                RenderXboxController(dc, hw);
                break;
            case ControllerFamily.NintendoSwitch:
                if (hw is ControllerHardwareType.SwitchJoyConLeft or ControllerHardwareType.SwitchJoyConRight or ControllerHardwareType.SwitchJoyConDual)
                    RenderJoyConController(dc, hw);
                else
                    RenderSwitchProController(dc);
                break;
            default:
                RenderPlayStationController(dc, hw);
                break;
        }

        if (!IsControllerConnected)
        {
            DrawLabel(dc, "Connect a PlayStation, Xbox, or Nintendo Switch controller to view live telemetry", 280, 274, 11, MutedTextBrush);
        }

        dc.Pop();
        dc.Pop();
    }

    private void RenderPlayStationController(DrawingContext dc, ControllerHardwareType hw)
    {
        var input = InputState;
        var rgb = LightbarColor;
        var lightbarColor = MediaColor.FromRgb(rgb.R, rgb.G, rgb.B);
        var lightbarBrush = new SolidColorBrush(lightbarColor);
        var glowBrush = new SolidColorBrush(MediaColor.FromArgb(56, rgb.R, rgb.G, rgb.B));

        var accentBrush = AccentBrush ?? lightbarBrush;
        var accentColor = (accentBrush as SolidColorBrush)?.Color ?? lightbarColor;
        var deadzoneFill = new SolidColorBrush(MediaColor.FromArgb(34, accentColor.R, accentColor.G, accentColor.B));
        var deadzonePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(135, accentColor.R, accentColor.G, accentColor.B)), 1.0);

        // Triggers & Bumpers
        DrawTriggerBar(dc, new Rect(98, 12, 86, 14), input.L2Trigger, "L2", accentBrush, _subtlePen);
        DrawTriggerBar(dc, new Rect(376, 12, 86, 14), input.R2Trigger, "R2", accentBrush, _subtlePen);
        DrawRoundedRect(dc, new Rect(104, 34, 74, 14), 6, input.L1 ? accentBrush : ButtonIdleFill, _subtlePen);
        DrawRoundedRect(dc, new Rect(382, 34, 74, 14), 6, input.R1 ? accentBrush : ButtonIdleFill, _subtlePen);
        DrawLabel(dc, "L1", 141, 35, 9.5, input.L1 ? MediaBrushes.Black : MutedTextBrush);
        DrawLabel(dc, "R1", 419, 35, 9.5, input.R1 ? MediaBrushes.Black : MutedTextBrush);

        // Shell
        dc.DrawGeometry(ShellFill, _shellPen, DualSenseGeometry);
        dc.DrawGeometry(ShellInnerFill, _subtlePen, new RectangleGeometry(new Rect(156, 142, 248, 86), 24, 24));

        bool hasTouchpad = hw is ControllerHardwareType.DualSense or ControllerHardwareType.DualSenseEdge or ControllerHardwareType.DualShock4;
        if (hasTouchpad)
        {
            var touchRect = new Rect(194, 56, 172, 74);
            var glowRect = new Rect(touchRect.X - 3.5, touchRect.Y - 2.5, touchRect.Width + 7, touchRect.Height + 5);
            dc.DrawRoundedRectangle(glowBrush, null, glowRect, 11, 11);

            dc.DrawRoundedRectangle(input.TouchpadClick ? ButtonIdleFill : TouchpadFill, new MediaPen(lightbarBrush, 2.3), touchRect, 10, 10);
            DrawTouchPoint(dc, touchRect, input.Touch0, lightbarBrush);
            DrawTouchPoint(dc, touchRect, input.Touch1, AmberBrush);
        }

        // Player LEDs
        byte ledMask = PlayerLedMask;
        for (int i = 0; i < 5; i++)
        {
            bool lit = (ledMask & (1 << i)) != 0;
            dc.DrawEllipse(lit ? MediaBrushes.White : ButtonIdleFill, lit ? null : _subtlePen, new WpfPoint(250 + i * 15, 135), 2.3, 2.3);
        }

        // DualSense Edge Fn / Back Paddle indicators
        if (hw == ControllerHardwareType.DualSenseEdge)
        {
            DrawRoundedRect(dc, new Rect(188, 232, 34, 12), 5, ButtonIdleFill, _subtlePen);
            DrawRoundedRect(dc, new Rect(338, 232, 34, 12), 5, ButtonIdleFill, _subtlePen);
            DrawLabel(dc, "LB", 205, 232, 8, MutedTextBrush);
            DrawLabel(dc, "RB", 355, 232, 8, MutedTextBrush);
        }

        // Create & Options
        DrawRoundedRect(dc, new Rect(168, 66, 14, 24), 5, input.Create ? accentBrush : ButtonIdleFill, _subtlePen);
        DrawRoundedRect(dc, new Rect(378, 66, 14, 24), 5, input.Options ? accentBrush : ButtonIdleFill, _subtlePen);

        // D-Pad & PS Face Buttons
        DrawDPad(dc, 122, 118, input, accentBrush, _subtlePen);
        DrawFaceButton(dc, 438, 92, "△", input.Triangle, MediaColor.FromRgb(92, 196, 145), _subtlePen);
        DrawFaceButton(dc, 466, 118, "○", input.Circle, MediaColor.FromRgb(234, 118, 128), _subtlePen);
        DrawFaceButton(dc, 438, 144, "✕", input.Cross, MediaColor.FromRgb(122, 168, 232), _subtlePen);
        DrawFaceButton(dc, 410, 118, "□", input.Square, MediaColor.FromRgb(218, 138, 190), _subtlePen);

        // Symmetrical Analog Sticks
        DrawAnalogStick(dc, new WpfPoint(214, 185), 32, input.LeftStickX, input.LeftStickY, input.L3, LeftDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "L");
        DrawAnalogStick(dc, new WpfPoint(346, 185), 32, input.RightStickX, input.RightStickY, input.R3, RightDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "R");

        // PS & Mute buttons
        dc.DrawEllipse(input.PsButton ? accentBrush : ButtonIdleFill, _subtlePen, new WpfPoint(280, 178), 11, 11);
        DrawLabel(dc, "PS", 280, 172, 8.5, input.PsButton ? MediaBrushes.Black : MutedTextBrush);
        DrawRoundedRect(dc, new Rect(270, 202, 20, 7), 3, input.MuteButton ? AmberBrush : ButtonIdleFill, _subtlePen);
    }

    private void RenderXboxController(DrawingContext dc, ControllerHardwareType hw)
    {
        var input = InputState;
        var accentBrush = AccentBrush ?? XboxGreenBrush;
        var accentColor = (accentBrush as SolidColorBrush)?.Color ?? MediaColor.FromRgb(74, 222, 128);
        var deadzoneFill = new SolidColorBrush(MediaColor.FromArgb(34, accentColor.R, accentColor.G, accentColor.B));
        var deadzonePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(135, accentColor.R, accentColor.G, accentColor.B)), 1.0);

        // LT / RT & LB / RB
        DrawTriggerBar(dc, new Rect(98, 12, 86, 14), input.L2Trigger, "LT", accentBrush, _subtlePen);
        DrawTriggerBar(dc, new Rect(376, 12, 86, 14), input.R2Trigger, "RT", accentBrush, _subtlePen);
        DrawRoundedRect(dc, new Rect(104, 34, 74, 14), 6, input.L1 ? accentBrush : ButtonIdleFill, _subtlePen);
        DrawRoundedRect(dc, new Rect(382, 34, 74, 14), 6, input.R1 ? accentBrush : ButtonIdleFill, _subtlePen);
        DrawLabel(dc, "LB", 141, 35, 9.5, input.L1 ? MediaBrushes.Black : MutedTextBrush);
        DrawLabel(dc, "RB", 419, 35, 9.5, input.R1 ? MediaBrushes.Black : MutedTextBrush);

        // Xbox Shell Silhouette
        dc.DrawGeometry(ShellFill, _shellPen, XboxGeometry);

        // Xbox Guide Dome (Top Center)
        dc.DrawEllipse(input.PsButton ? XboxGreenBrush : ButtonIdleFill, new MediaPen(XboxGreenBrush, 1.5), new WpfPoint(280, 82), 15, 15);
        DrawLabel(dc, "X", 280, 74, 11, input.PsButton ? MediaBrushes.Black : XboxGreenBrush);

        // View, Share (Series X|S), Menu buttons
        dc.DrawEllipse(input.Create ? accentBrush : ButtonIdleFill, _subtlePen, new WpfPoint(238, 118), 8.5, 8.5);
        dc.DrawEllipse(input.Options ? accentBrush : ButtonIdleFill, _subtlePen, new WpfPoint(322, 118), 8.5, 8.5);
        if (hw == ControllerHardwareType.XboxSeriesXS)
        {
            DrawRoundedRect(dc, new Rect(268, 122, 24, 11), 5, input.MuteButton ? accentBrush : ButtonIdleFill, _subtlePen);
        }

        // Asymmetric Xbox Layout: Left Stick Upper-Left, D-Pad Lower-Left, ABXY Upper-Right, Right Stick Lower-Right
        DrawAnalogStick(dc, new WpfPoint(144, 116), 30, input.LeftStickX, input.LeftStickY, input.L3, LeftDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "LS");
        DrawDPad(dc, 206, 184, input, accentBrush, _subtlePen);
        DrawAnalogStick(dc, new WpfPoint(350, 184), 30, input.RightStickX, input.RightStickY, input.R3, RightDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "RS");

        // Classic Xbox Colored ABXY Face Buttons
        DrawFaceButton(dc, 418, 90, "Y", input.Triangle, MediaColor.FromRgb(234, 179, 8), _subtlePen);
        DrawFaceButton(dc, 446, 116, "B", input.Circle, MediaColor.FromRgb(239, 68, 68), _subtlePen);
        DrawFaceButton(dc, 418, 142, "A", input.Cross, MediaColor.FromRgb(74, 222, 128), _subtlePen);
        DrawFaceButton(dc, 390, 116, "X", input.Square, MediaColor.FromRgb(96, 165, 250), _subtlePen);
    }

    private void RenderSwitchProController(DrawingContext dc)
    {
        var input = InputState;
        var colors = SwitchColors ?? SwitchControllerColors.DefaultProController;
        var bodyBrush = ParseBrush(colors.BodyHex, ShellFill);
        var btnBrush = ParseBrush(colors.ButtonsHex, ButtonIdleFill);
        var leftGripBrush = ParseBrush(colors.LeftGripHex, ShellInnerFill);
        var rightGripBrush = ParseBrush(colors.RightGripHex, ShellInnerFill);

        var accentBrush = AccentBrush ?? SwitchLedGreen;
        var accentColor = (accentBrush as SolidColorBrush)?.Color ?? MediaColor.FromRgb(74, 222, 128);
        var deadzoneFill = new SolidColorBrush(MediaColor.FromArgb(34, accentColor.R, accentColor.G, accentColor.B));
        var deadzonePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(135, accentColor.R, accentColor.G, accentColor.B)), 1.0);

        // ZL / ZR & L / R
        DrawTriggerBar(dc, new Rect(106, 12, 82, 14), input.L2Trigger, "ZL", accentBrush, _subtlePen);
        DrawTriggerBar(dc, new Rect(372, 12, 82, 14), input.R2Trigger, "ZR", accentBrush, _subtlePen);
        DrawRoundedRect(dc, new Rect(112, 34, 70, 14), 6, input.L1 ? accentBrush : btnBrush, _subtlePen);
        DrawRoundedRect(dc, new Rect(378, 34, 70, 14), 6, input.R1 ? accentBrush : btnBrush, _subtlePen);
        DrawLabel(dc, "L", 147, 35, 9.5, MediaBrushes.White);
        DrawLabel(dc, "R", 413, 35, 9.5, MediaBrushes.White);

        // Left & Right Grip Accents + Pro Body
        dc.DrawRoundedRectangle(leftGripBrush, _shellPen, new Rect(64, 124, 68, 138), 32, 32);
        dc.DrawRoundedRectangle(rightGripBrush, _shellPen, new Rect(428, 124, 68, 138), 32, 32);
        dc.DrawGeometry(bodyBrush, _shellPen, SwitchProGeometry);

        // -, +, Capture, Home buttons
        DrawRoundedRect(dc, new Rect(222, 86, 16, 6), 3, input.Create ? accentBrush : btnBrush, _subtlePen);
        DrawRoundedRect(dc, new Rect(322, 86, 16, 6), 3, input.Options ? accentBrush : btnBrush, _subtlePen);
        DrawRoundedRect(dc, new Rect(236, 114, 14, 14), 3, input.MuteButton ? accentBrush : btnBrush, _subtlePen);
        dc.DrawEllipse(input.PsButton ? accentBrush : btnBrush, _subtlePen, new WpfPoint(318, 121), 8.5, 8.5);

        // Asymmetric Switch Pro Layout
        DrawAnalogStick(dc, new WpfPoint(150, 114), 29, input.LeftStickX, input.LeftStickY, input.L3, LeftDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "L");
        DrawDPad(dc, 210, 182, input, accentBrush, _subtlePen);
        DrawAnalogStick(dc, new WpfPoint(348, 182), 29, input.RightStickX, input.RightStickY, input.R3, RightDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "R");

        // Nintendo ABXY Layout (X top, A right, B bottom, Y left)
        DrawFaceButton(dc, 412, 88, "X", input.Triangle, MediaColor.FromRgb(220, 225, 234), _subtlePen);
        DrawFaceButton(dc, 440, 114, "A", input.Circle, MediaColor.FromRgb(220, 225, 234), _subtlePen);
        DrawFaceButton(dc, 412, 140, "B", input.Cross, MediaColor.FromRgb(220, 225, 234), _subtlePen);
        DrawFaceButton(dc, 384, 114, "Y", input.Square, MediaColor.FromRgb(220, 225, 234), _subtlePen);

        // 4 Bottom Green Switch Player LEDs
        int slot = Math.Clamp(AssignedPlayerSlot, 1, 4);
        for (int i = 0; i < 4; i++)
        {
            bool lit = i < slot;
            dc.DrawRoundedRectangle(lit ? SwitchLedGreen : ButtonIdleFill, _subtlePen, new Rect(250 + i * 17, 224, 10, 4), 2, 2);
        }
    }

    private void RenderJoyConController(DrawingContext dc, ControllerHardwareType hw)
    {
        var input = InputState;
        var colors = SwitchColors ?? SwitchControllerColors.DefaultFor(hw);
        var leftBody = ParseBrush(colors.LeftGripHex, ParseBrush(colors.BodyHex, ShellFill));
        var rightBody = ParseBrush(colors.RightGripHex, ParseBrush(colors.BodyHex, ShellFill));
        var btnBrush = ParseBrush(colors.ButtonsHex, ButtonIdleFill);
        var accentBrush = AccentBrush ?? SwitchLedGreen;
        var accentColor = (accentBrush as SolidColorBrush)?.Color ?? MediaColor.FromRgb(74, 222, 128);
        var deadzoneFill = new SolidColorBrush(MediaColor.FromArgb(34, accentColor.R, accentColor.G, accentColor.B));
        var deadzonePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(135, accentColor.R, accentColor.G, accentColor.B)), 1.0);

        bool showLeft = hw is ControllerHardwareType.SwitchJoyConLeft or ControllerHardwareType.SwitchJoyConDual;
        bool showRight = hw is ControllerHardwareType.SwitchJoyConRight or ControllerHardwareType.SwitchJoyConDual;

        if (showLeft)
        {
            double lx = showRight ? 120 : 226;
            // Live ZL / L shoulder indicators
            DrawTriggerBar(dc, new Rect(lx + 10, 6, 88, 12), input.L2Trigger, "ZL", accentBrush, _subtlePen);
            DrawRoundedRect(dc, new Rect(lx + 16, 22, 76, 12), 5, input.L1 ? accentBrush : btnBrush, _subtlePen);
            DrawLabel(dc, "L", lx + 54, 22, 8.5, input.L1 ? MediaBrushes.Black : MediaBrushes.White);

            dc.DrawRoundedRectangle(leftBody, _shellPen, new Rect(lx, 38, 108, 224), 44, 44);
            // Rail edge
            dc.DrawRectangle(ShellInnerFill, null, new Rect(lx + 96, 50, 12, 200));
            DrawRoundedRect(dc, new Rect(lx + 72, 56, 16, 5), 2, input.Create ? accentBrush : btnBrush, _subtlePen);
            DrawAnalogStick(dc, new WpfPoint(lx + 52, 108), 24, input.LeftStickX, input.LeftStickY, input.L3, LeftDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "L");
            DrawDPad(dc, lx + 52, 184, input, accentBrush, _subtlePen);
            DrawRoundedRect(dc, new Rect(lx + 68, 228, 14, 14), 3, input.MuteButton ? accentBrush : btnBrush, _subtlePen);
            DrawLabel(dc, "Joy-Con (L)", lx + 54, 267, 9.5, MutedTextBrush);
        }

        if (showRight)
        {
            double rx = showLeft ? 332 : 226;
            // Live ZR / R shoulder indicators
            DrawTriggerBar(dc, new Rect(rx + 10, 6, 88, 12), input.R2Trigger, "ZR", accentBrush, _subtlePen);
            DrawRoundedRect(dc, new Rect(rx + 16, 22, 76, 12), 5, input.R1 ? accentBrush : btnBrush, _subtlePen);
            DrawLabel(dc, "R", rx + 54, 22, 8.5, input.R1 ? MediaBrushes.Black : MediaBrushes.White);

            dc.DrawRoundedRectangle(rightBody, _shellPen, new Rect(rx, 38, 108, 224), 44, 44);
            dc.DrawRectangle(ShellInnerFill, null, new Rect(rx, 50, 12, 200));
            DrawRoundedRect(dc, new Rect(rx + 20, 56, 16, 5), 2, input.Options ? accentBrush : btnBrush, _subtlePen);
            DrawFaceButton(dc, rx + 56, 88, "X", input.Triangle, MediaColor.FromRgb(220, 225, 234), _subtlePen);
            DrawFaceButton(dc, rx + 80, 112, "A", input.Circle, MediaColor.FromRgb(220, 225, 234), _subtlePen);
            DrawFaceButton(dc, rx + 56, 136, "B", input.Cross, MediaColor.FromRgb(220, 225, 234), _subtlePen);
            DrawFaceButton(dc, rx + 32, 112, "Y", input.Square, MediaColor.FromRgb(220, 225, 234), _subtlePen);
            DrawAnalogStick(dc, new WpfPoint(rx + 56, 188), 24, input.RightStickX, input.RightStickY, input.R3, RightDeadzone, accentBrush, deadzoneFill, deadzonePen, _subtlePen, "R");
            dc.DrawEllipse(input.PsButton ? accentBrush : btnBrush, _subtlePen, new WpfPoint(rx + 32, 234), 8, 8);
            DrawLabel(dc, "Joy-Con (R)", rx + 54, 267, 9.5, MutedTextBrush);
        }

        if (showLeft && showRight)
        {
            // Center grip bridge with 4 Player LEDs
            dc.DrawRoundedRectangle(ShellInnerFill, _subtlePen, new Rect(236, 62, 88, 174), 14, 14);
            int slot = Math.Clamp(AssignedPlayerSlot, 1, 4);
            for (int i = 0; i < 4; i++)
            {
                bool lit = i < slot;
                dc.DrawEllipse(lit ? SwitchLedGreen : ButtonIdleFill, _subtlePen, new WpfPoint(252 + i * 18, 150), 3.5, 3.5);
            }
            DrawLabel(dc, $"P{slot} Pair", 280, 166, 9, MutedTextBrush);
        }
    }

    private static MediaBrush ParseBrush(string? hex, MediaBrush fallback)
    {
        if (SwitchSpiColorProtocol.TryParseHexRgb(hex, out byte r, out byte g, out byte b))
            return new SolidColorBrush(MediaColor.FromRgb(r, g, b));
        return fallback;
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

    private static StreamGeometry BuildXboxBodyGeometry()
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new WpfPoint(140, 50), isFilled: true, isClosed: true);
        ctx.BezierTo(new WpfPoint(220, 44), new WpfPoint(340, 44), new WpfPoint(420, 50), true, false);
        ctx.BezierTo(new WpfPoint(486, 58), new WpfPoint(516, 128), new WpfPoint(498, 212), true, false);
        ctx.BezierTo(new WpfPoint(486, 268), new WpfPoint(454, 284), new WpfPoint(424, 272), true, false);
        ctx.BezierTo(new WpfPoint(396, 260), new WpfPoint(378, 234), new WpfPoint(360, 222), true, false);
        ctx.LineTo(new WpfPoint(200, 222), true, false);
        ctx.BezierTo(new WpfPoint(182, 234), new WpfPoint(164, 260), new WpfPoint(136, 272), true, false);
        ctx.BezierTo(new WpfPoint(106, 284), new WpfPoint(74, 268), new WpfPoint(62, 212), true, false);
        ctx.BezierTo(new WpfPoint(44, 128), new WpfPoint(74, 58), new WpfPoint(140, 50), true, false);
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildSwitchProBodyGeometry()
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new WpfPoint(142, 54), isFilled: true, isClosed: true);
        ctx.LineTo(new WpfPoint(418, 54), true, false);
        ctx.BezierTo(new WpfPoint(476, 62), new WpfPoint(488, 140), new WpfPoint(464, 216), true, false);
        ctx.BezierTo(new WpfPoint(450, 246), new WpfPoint(416, 246), new WpfPoint(388, 220), true, false);
        ctx.LineTo(new WpfPoint(172, 220), true, false);
        ctx.BezierTo(new WpfPoint(144, 246), new WpfPoint(110, 246), new WpfPoint(96, 216), true, false);
        ctx.BezierTo(new WpfPoint(72, 140), new WpfPoint(84, 62), new WpfPoint(142, 54), true, false);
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
        dc.DrawEllipse(brush, WhiteThinPen, new WpfPoint(px, py), 5.2, 5.2);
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
        var stroke = pressed ? WhiteThinPen : pen;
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
            FlowDirection.LeftToRight,
            UiTypeface,
            fontSize,
            brush,
            1.0);
        dc.DrawText(ft, new WpfPoint(centerX - ft.Width * 0.5, topY));
    }
}
