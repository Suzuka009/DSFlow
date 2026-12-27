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

    // Pre-computed studio DualSense layout constants & frozen geometries (zero per-frame geometry allocation)
    private const double DualSenseArtHeight = 254.0;
    private const double DualSenseArtWidth = DualSenseArtHeight * (900.0 / 598.0);
    private const double DualSenseArtX = (560.0 - DualSenseArtWidth) * 0.5;
    private const double DualSenseArtY = 26.0;

    private static readonly StreamGeometry DualSenseLeftSlitGeometry = BuildFrozenLightbarSlit(
        ArtPt(0.300, 0.068), ArtPt(0.337, 0.303), ArtPt(0.343, 0.328), ArtPt(0.365, 0.336));
    private static readonly StreamGeometry DualSenseRightSlitGeometry = BuildFrozenLightbarSlit(
        ArtPt(0.700, 0.068), ArtPt(0.663, 0.303), ArtPt(0.657, 0.328), ArtPt(0.635, 0.336));
    private static readonly StreamGeometry DualSenseTouchpadTrapezoidGeometry = BuildFrozenTouchpadTrapezoid();

    private static System.Windows.Media.Imaging.BitmapImage? _dualSenseArtBitmap;
    private static bool _dualSenseArtLoadAttempted;

    // Cached dynamic pens to avoid per-frame allocations
    private MediaBrush? _cachedOutlineSrc;
    private MediaPen _shellPen = Freeze(new MediaPen(MediaBrushes.Gray, 1.35));
    private MediaPen _subtlePen = Freeze(new MediaPen(MediaBrushes.Gray, 0.95));

    public DualSenseVisualizerControl()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    private static WpfPoint ArtPt(double nx, double ny) =>
        new(DualSenseArtX + nx * DualSenseArtWidth, DualSenseArtY + ny * DualSenseArtHeight);

    private static StreamGeometry BuildFrozenLightbarSlit(WpfPoint top, WpfPoint bendStart, WpfPoint bendCtrl, WpfPoint bendEnd)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(top, isFilled: false, isClosed: false);
            ctx.LineTo(bendStart, isStroked: true, isSmoothJoin: true);
            ctx.QuadraticBezierTo(bendCtrl, bendEnd, isStroked: true, isSmoothJoin: true);
        }
        g.Freeze();
        return g;
    }

    private static StreamGeometry BuildFrozenTouchpadTrapezoid()
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(ArtPt(0.308, 0.052), isFilled: true, isClosed: true);
            ctx.LineTo(ArtPt(0.692, 0.052), false, false);
            ctx.LineTo(ArtPt(0.654, 0.326), false, false);
            ctx.LineTo(ArtPt(0.346, 0.326), false, false);
        }
        g.Freeze();
        return g;
    }

    private static System.Windows.Media.Imaging.BitmapImage? GetDualSenseArtBitmap()
    {
        if (_dualSenseArtLoadAttempted)
            return _dualSenseArtBitmap;

        _dualSenseArtLoadAttempted = true;
        try
        {
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri("pack://application:,,,/Assets/dualsense_art.png", UriKind.Absolute);
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.EndInit();
            if (bmp.CanFreeze) bmp.Freeze();
            _dualSenseArtBitmap = bmp;
        }
        catch
        {
            _dualSenseArtBitmap = null;
        }

        return _dualSenseArtBitmap;
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }

    protected override WpfSize MeasureOverride(WpfSize availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 540 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? 295 : Math.Min(availableSize.Height, w * 0.56);
        return new WpfSize(w, Math.Max(230, h));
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
            DrawLabel(dc, "Connect a PlayStation, Xbox, or Nintendo Switch controller to view live telemetry", 280, 283, 10.5, MutedTextBrush);
        }

        dc.Pop();
        dc.Pop();
    }

    private void RenderPlayStationController(DrawingContext dc, ControllerHardwareType hw)
    {
        var studioArt = hw is ControllerHardwareType.DualSense or ControllerHardwareType.DualSenseEdge
            ? GetDualSenseArtBitmap()
            : null;

        if (studioArt is not null)
        {
            RenderOriginalDualSenseArt(dc, hw, studioArt);
            return;
        }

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

    /// <summary>
    /// Renders the official PS5 DualSense studio artwork with pixel-calibrated live overlays:
    /// glowing angled RGB lightbar slits, 5 white Player LEDs, multi-touch touchpad dots,
    /// analog stick deadzones &amp; travel indicators, L2/R2 trigger meters, and live pressed button glows.
    /// </summary>
    private void RenderOriginalDualSenseArt(DrawingContext dc, ControllerHardwareType hw, ImageSource art)
    {
        var input = InputState;
        var rgb = LightbarColor;
        var lightbarColor = MediaColor.FromRgb(rgb.R, rgb.G, rgb.B);
        var lightbarBrush = new SolidColorBrush(lightbarColor);

        var accentBrush = AccentBrush ?? lightbarBrush;
        var accentColor = (accentBrush as SolidColorBrush)?.Color ?? lightbarColor;

        const double artW = DualSenseArtWidth;
        const double artH = DualSenseArtHeight;
        const double artX = DualSenseArtX;
        const double artY = DualSenseArtY;
        var artRect = new Rect(artX, artY, artW, artH);

        // 1. Live L2 & R2 analog trigger bars positioned cleanly above the left and right shoulders
        double lShoulderCenterX = artX + 0.193 * artW;
        double rShoulderCenterX = artX + 0.807 * artW;
        DrawTriggerBar(dc, new Rect(lShoulderCenterX - 42, 4, 84, 14), input.L2Trigger, "L2", accentBrush, _subtlePen);
        DrawTriggerBar(dc, new Rect(rShoulderCenterX - 42, 4, 84, 14), input.R2Trigger, "R2", accentBrush, _subtlePen);

        // 2. Original Sony PS5 DualSense studio artwork
        dc.DrawImage(art, artRect);

        // 3. Glowing RGB Lightbar slits along both angled edges of the DualSense touchpad
        bool hasLightbarGlow = rgb.R > 4 || rgb.G > 4 || rgb.B > 4;
        if (hasLightbarGlow)
        {
            var outerGlowPen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(48, rgb.R, rgb.G, rgb.B)), 7.2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            var midGlowPen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(128, rgb.R, rgb.G, rgb.B)), 3.8)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            var corePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(245, rgb.R, rgb.G, rgb.B)), 1.9)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            var hotCoreColor = MediaColor.FromArgb(
                200,
                (byte)Math.Min(255, rgb.R + (255 - rgb.R) * 0.65),
                (byte)Math.Min(255, rgb.G + (255 - rgb.G) * 0.65),
                (byte)Math.Min(255, rgb.B + (255 - rgb.B) * 0.65));
            var hotCorePen = new MediaPen(new SolidColorBrush(hotCoreColor), 0.8)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };

            dc.DrawGeometry(null, outerGlowPen, DualSenseLeftSlitGeometry);
            dc.DrawGeometry(null, outerGlowPen, DualSenseRightSlitGeometry);
            dc.DrawGeometry(null, midGlowPen, DualSenseLeftSlitGeometry);
            dc.DrawGeometry(null, midGlowPen, DualSenseRightSlitGeometry);
            dc.DrawGeometry(null, corePen, DualSenseLeftSlitGeometry);
            dc.DrawGeometry(null, corePen, DualSenseRightSlitGeometry);
            dc.DrawGeometry(null, hotCorePen, DualSenseLeftSlitGeometry);
            dc.DrawGeometry(null, hotCorePen, DualSenseRightSlitGeometry);
        }

        // 4. Touchpad press tint & live 2-finger capacitive touch dots inside trapezoid bounds
        if (input.TouchpadClick)
        {
            dc.DrawGeometry(
                new SolidColorBrush(MediaColor.FromArgb(62, lightbarColor.R, lightbarColor.G, lightbarColor.B)),
                null,
                DualSenseTouchpadTrapezoidGeometry);
        }

        DrawTrapezoidTouchPoint(dc, artRect, input.Touch0, lightbarBrush);
        DrawTrapezoidTouchPoint(dc, artRect, input.Touch1, AmberBrush);

        // 5. 5 White Player Indicator LEDs right beneath the touchpad bottom bezel
        byte ledMask = PlayerLedMask;
        var ledGlowBrush = new SolidColorBrush(MediaColor.FromArgb(115, 255, 255, 255));
        var ledOffBrush = new SolidColorBrush(MediaColor.FromArgb(70, 20, 24, 32));
        for (int i = 0; i < 5; i++)
        {
            bool lit = (ledMask & (1 << i)) != 0;
            var ledCenter = ArtPt(0.452 + i * 0.024, 0.349);
            if (lit)
            {
                dc.DrawEllipse(ledGlowBrush, null, ledCenter, 3.8, 3.2);
                dc.DrawEllipse(MediaBrushes.White, null, ledCenter, 1.85, 1.85);
            }
            else
            {
                dc.DrawEllipse(ledOffBrush, null, ledCenter, 1.35, 1.35);
            }
        }

        // 6. Active Button Press Overlays (clean studio look when idle; vibrant glow on press)
        var activeOverlayFill = new SolidColorBrush(MediaColor.FromArgb(145, accentColor.R, accentColor.G, accentColor.B));
        var activeOverlayPen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(245, accentColor.R, accentColor.G, accentColor.B)), 1.5);

        // L1 & R1 shoulders
        if (input.L1)
            DrawRotatedButtonGlow(dc, ArtPt(0.193, 0.041), 0.112 * artW, 0.036 * artH, -6.5, activeOverlayFill, activeOverlayPen);
        if (input.R1)
            DrawRotatedButtonGlow(dc, ArtPt(0.807, 0.041), 0.112 * artW, 0.036 * artH, 6.5, activeOverlayFill, activeOverlayPen);

        // Create & Options slim pill buttons
        if (input.Create)
            DrawRotatedButtonGlow(dc, ArtPt(0.268, 0.132), 0.024 * artW, 0.068 * artH, -7.0, activeOverlayFill, activeOverlayPen);
        if (input.Options)
            DrawRotatedButtonGlow(dc, ArtPt(0.732, 0.132), 0.024 * artW, 0.068 * artH, 7.0, activeOverlayFill, activeOverlayPen);

        // D-Pad active highlights
        double dpadR = 0.0255 * artW;
        if (input.DPadUp) dc.DrawEllipse(activeOverlayFill, activeOverlayPen, ArtPt(0.193, 0.213), dpadR, dpadR);
        if (input.DPadDown) dc.DrawEllipse(activeOverlayFill, activeOverlayPen, ArtPt(0.193, 0.365), dpadR, dpadR);
        if (input.DPadLeft) dc.DrawEllipse(activeOverlayFill, activeOverlayPen, ArtPt(0.141, 0.289), dpadR, dpadR);
        if (input.DPadRight) dc.DrawEllipse(activeOverlayFill, activeOverlayPen, ArtPt(0.245, 0.289), dpadR, dpadR);

        // PlayStation Face Buttons (△ ○ ✕ □) — light up in classic PlayStation colors when pressed
        double faceR = 0.0315 * artW;
        if (input.Triangle) DrawArtFacePress(dc, ArtPt(0.808, 0.183), faceR, MediaColor.FromRgb(92, 196, 145));
        if (input.Circle) DrawArtFacePress(dc, ArtPt(0.878, 0.289), faceR, MediaColor.FromRgb(234, 118, 128));
        if (input.Cross) DrawArtFacePress(dc, ArtPt(0.808, 0.393), faceR, MediaColor.FromRgb(122, 168, 232));
        if (input.Square) DrawArtFacePress(dc, ArtPt(0.737, 0.289), faceR, MediaColor.FromRgb(218, 138, 190));

        // PS Logo & Mic Mute button
        if (input.PsButton)
        {
            dc.DrawEllipse(activeOverlayFill, activeOverlayPen, ArtPt(0.500, 0.488), 0.029 * artW, 0.029 * artW);
        }
        if (input.MuteButton)
        {
            var muteCenter = ArtPt(0.500, 0.569);
            double mw = 0.044 * artW;
            double mh = 0.020 * artH;
            dc.DrawRoundedRectangle(
                new SolidColorBrush(MediaColor.FromArgb(225, 235, 165, 65)),
                new MediaPen(new SolidColorBrush(MediaColor.FromArgb(245, 255, 224, 155)), 1.0),
                new Rect(muteCenter.X - mw * 0.5, muteCenter.Y - mh * 0.5, mw, mh),
                2.5,
                2.5);
        }

        // 7. Live Analog Stick overlays (deadzone ring, deflected stick indicator, L3/R3 press ring)
        double stickR = 0.059 * artW;
        DrawArtAnalogStick(dc, ArtPt(0.342, 0.493), stickR, input.LeftStickX, input.LeftStickY, input.L3, LeftDeadzone, accentColor);
        DrawArtAnalogStick(dc, ArtPt(0.658, 0.493), stickR, input.RightStickX, input.RightStickY, input.R3, RightDeadzone, accentColor);

        // DualSense Edge subtle Fn / Back Paddle badges when an Edge is connected
        if (hw == ControllerHardwareType.DualSenseEdge)
        {
            var edgeL = ArtPt(0.342, 0.628);
            var edgeR = ArtPt(0.658, 0.628);
            DrawRoundedRect(dc, new Rect(edgeL.X - 16, edgeL.Y - 6, 32, 12), 5, ButtonIdleFill, _subtlePen);
            DrawRoundedRect(dc, new Rect(edgeR.X - 16, edgeR.Y - 6, 32, 12), 5, ButtonIdleFill, _subtlePen);
            DrawLabel(dc, "Fn L", edgeL.X, edgeL.Y - 6, 7.5, MutedTextBrush);
            DrawLabel(dc, "Fn R", edgeR.X, edgeR.Y - 6, 7.5, MutedTextBrush);
        }
    }

    private static void DrawRotatedButtonGlow(
        DrawingContext dc,
        WpfPoint center,
        double width,
        double height,
        double angleDeg,
        MediaBrush fill,
        MediaPen pen)
    {
        dc.PushTransform(new RotateTransform(angleDeg, center.X, center.Y));
        double radius = Math.Min(width, height) * 0.45;
        dc.DrawRoundedRectangle(fill, pen, new Rect(center.X - width * 0.5, center.Y - height * 0.5, width, height), radius, radius);
        dc.Pop();
    }

    private static void DrawArtFacePress(DrawingContext dc, WpfPoint center, double radius, MediaColor color)
    {
        var glow = new SolidColorBrush(MediaColor.FromArgb(65, color.R, color.G, color.B));
        var fill = new SolidColorBrush(MediaColor.FromArgb(160, color.R, color.G, color.B));
        var pen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(245, color.R, color.G, color.B)), 1.5);
        dc.DrawEllipse(glow, null, center, radius + 2.8, radius + 2.8);
        dc.DrawEllipse(fill, pen, center, radius, radius);
    }

    private static void DrawTrapezoidTouchPoint(DrawingContext dc, Rect artRect, TouchPointState pt, MediaBrush brush)
    {
        if (!pt.IsActive) return;

        double nx = Math.Clamp((double)pt.X / DualSenseConstants.TouchpadMaxX, 0, 1);
        double ny = Math.Clamp((double)pt.Y / DualSenseConstants.TouchpadMaxY, 0, 1);

        // Interpolate trapezoid edges so touch dots stay strictly inside the real touchpad shape
        double leftEdge = 0.318 + 0.040 * ny;
        double rightEdge = 0.682 - 0.040 * ny;
        double topEdge = 0.064;
        double botEdge = 0.318;

        double px = artRect.X + (leftEdge + nx * (rightEdge - leftEdge)) * artRect.Width;
        double py = artRect.Y + (topEdge + ny * (botEdge - topEdge)) * artRect.Height;
        dc.DrawEllipse(brush, WhiteThinPen, new WpfPoint(px, py), 4.8, 4.8);
    }

    private static void DrawArtAnalogStick(
        DrawingContext dc,
        WpfPoint center,
        double radius,
        byte rawX,
        byte rawY,
        bool pressed,
        double deadzone,
        MediaColor accentColor)
    {
        double nx = StickMath.NormalizeAxis(rawX);
        double ny = StickMath.NormalizeAxis(rawY);
        double mag = Math.Sqrt(nx * nx + ny * ny);
        if (mag > 1.0) { nx /= mag; ny /= mag; }

        bool isDeflected = mag > Math.Max(0.03, deadzone * 0.5);

        // Subtle rim highlight (brightens on L3/R3 click or active deflection)
        if (pressed)
        {
            dc.DrawEllipse(
                new SolidColorBrush(MediaColor.FromArgb(72, accentColor.R, accentColor.G, accentColor.B)),
                new MediaPen(new SolidColorBrush(MediaColor.FromArgb(240, accentColor.R, accentColor.G, accentColor.B)), 2.0),
                center,
                radius,
                radius);
        }
        else if (isDeflected)
        {
            dc.DrawEllipse(
                null,
                new MediaPen(new SolidColorBrush(MediaColor.FromArgb(145, accentColor.R, accentColor.G, accentColor.B)), 1.3),
                center,
                radius,
                radius);
        }

        // Translucent radial inner deadzone ring
        double deadRadius = Math.Clamp(deadzone, 0.0, 0.6) * (radius - 3.5);
        if (deadRadius > 1.5)
        {
            dc.DrawEllipse(
                new SolidColorBrush(MediaColor.FromArgb(28, accentColor.R, accentColor.G, accentColor.B)),
                new MediaPen(new SolidColorBrush(MediaColor.FromArgb(125, accentColor.R, accentColor.G, accentColor.B)), 0.95),
                center,
                deadRadius,
                deadRadius);
        }

        // Live stick position dot
        double maxTravel = radius - 4.5;
        var dotCenter = new WpfPoint(center.X + nx * maxTravel, center.Y + ny * maxTravel);
        byte dotAlpha = (isDeflected || pressed) ? (byte)245 : (byte)180;
        dc.DrawEllipse(
            new SolidColorBrush(MediaColor.FromArgb(dotAlpha, accentColor.R, accentColor.G, accentColor.B)),
            WhiteThinPen,
            dotCenter,
            isDeflected || pressed ? 4.6 : 3.6,
            isDeflected || pressed ? 4.6 : 3.6);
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
