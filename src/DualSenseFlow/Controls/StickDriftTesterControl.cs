using System.Windows;
using System.Windows.Media;
using DualSenseFlow.Core.Input;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace DualSenseFlow.Controls;

/// <summary>
/// Enlarged precision Analog Stick &amp; Drift Tester visualizer with X/Y crosshairs,
/// center dot, visual deadzone ring, live position dot, and optional 360° circularity sweep overlay.
/// </summary>
public sealed class StickDriftTesterControl : FrameworkElement
{
    public static readonly DependencyProperty NormalizedXProperty = DependencyProperty.Register(
        nameof(NormalizedX), typeof(double), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NormalizedYProperty = DependencyProperty.Register(
        nameof(NormalizedY), typeof(double), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DeadzoneProperty = DependencyProperty.Register(
        nameof(Deadzone), typeof(double), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(0.08, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowCircularityProperty = DependencyProperty.Register(
        nameof(ShowCircularity), typeof(bool), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CircularitySectorsProperty = DependencyProperty.Register(
        nameof(CircularitySectors), typeof(double[]), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CircularityTickProperty = DependencyProperty.Register(
        nameof(CircularityTick), typeof(int), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(MediaBrush), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        nameof(SurfaceBrush), typeof(MediaBrush), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush), typeof(MediaBrush), typeof(StickDriftTesterControl),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public double NormalizedX { get => (double)GetValue(NormalizedXProperty); set => SetValue(NormalizedXProperty, value); }
    public double NormalizedY { get => (double)GetValue(NormalizedYProperty); set => SetValue(NormalizedYProperty, value); }
    public double Deadzone { get => (double)GetValue(DeadzoneProperty); set => SetValue(DeadzoneProperty, value); }
    public bool ShowCircularity { get => (bool)GetValue(ShowCircularityProperty); set => SetValue(ShowCircularityProperty, value); }
    public double[]? CircularitySectors { get => (double[]?)GetValue(CircularitySectorsProperty); set => SetValue(CircularitySectorsProperty, value); }
    public int CircularityTick { get => (int)GetValue(CircularityTickProperty); set => SetValue(CircularityTickProperty, value); }
    public MediaBrush AccentBrush { get => (MediaBrush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public MediaBrush SurfaceBrush { get => (MediaBrush)GetValue(SurfaceBrushProperty); set => SetValue(SurfaceBrushProperty, value); }
    public MediaBrush BorderBrush { get => (MediaBrush)GetValue(BorderBrushProperty); set => SetValue(BorderBrushProperty, value); }

    protected override WpfSize MeasureOverride(WpfSize availableSize)
    {
        double side = Math.Min(
            double.IsInfinity(availableSize.Width) ? 168 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 168 : availableSize.Height);
        side = Math.Clamp(side, 120, 210);
        return new WpfSize(side, side);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side < 40) return;

        double cx = ActualWidth * 0.5;
        double cy = ActualHeight * 0.5;
        double radius = side * 0.44;
        var center = new WpfPoint(cx, cy);

        var accent = AccentBrush ?? Brushes.White;
        var accentColor = (accent as SolidColorBrush)?.Color ?? MediaColor.FromRgb(122, 168, 232);
        var borderPen = new MediaPen(BorderBrush ?? Brushes.Gray, 1.25);
        var guidePen = new MediaPen(BorderBrush ?? Brushes.Gray, 0.8) { DashStyle = DashStyles.Dot };
        var deadFill = new SolidColorBrush(MediaColor.FromArgb(36, accentColor.R, accentColor.G, accentColor.B));
        var deadPen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(150, accentColor.R, accentColor.G, accentColor.B)), 1.0);

        // Outer unit circle
        dc.DrawEllipse(SurfaceBrush, borderPen, center, radius, radius);
        // 50% ring guide
        dc.DrawEllipse(null, guidePen, center, radius * 0.5, radius * 0.5);
        // Crosshairs
        dc.DrawLine(guidePen, new WpfPoint(cx - radius, cy), new WpfPoint(cx + radius, cy));
        dc.DrawLine(guidePen, new WpfPoint(cx, cy - radius), new WpfPoint(cx, cy + radius));

        // Circularity recorded trace polygon
        if (ShowCircularity && CircularitySectors is { Length: > 3 } sectors)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                bool started = false;
                double stepRad = (2.0 * Math.PI) / sectors.Length;
                for (int i = 0; i < sectors.Length; i++)
                {
                    double r = sectors[i];
                    if (r < 0.05) continue;
                    double ang = i * stepRad;
                    double px = cx + Math.Cos(ang) * Math.Min(r, 1.08) * radius;
                    double py = cy + Math.Sin(ang) * Math.Min(r, 1.08) * radius;
                    if (!started)
                    {
                        ctx.BeginFigure(new WpfPoint(px, py), isFilled: true, isClosed: true);
                        started = true;
                    }
                    else
                    {
                        ctx.LineTo(new WpfPoint(px, py), true, true);
                    }
                }
            }
            var circFill = new SolidColorBrush(MediaColor.FromArgb(46, 74, 222, 128));
            var circPen = new MediaPen(new SolidColorBrush(MediaColor.FromRgb(74, 222, 128)), 1.4);
            dc.DrawGeometry(circFill, circPen, geo);
        }

        // Visual Deadzone Ring
        double dzR = Math.Clamp(Deadzone, 0, 0.5) * radius;
        if (dzR > 1.5)
        {
            dc.DrawEllipse(deadFill, deadPen, center, dzR, dzR);
        }

        // Center resting reference dot
        dc.DrawEllipse(BorderBrush, null, center, 2.2, 2.2);

        // Live stick position line + dot
        double nx = Math.Clamp(NormalizedX, -1.0, 1.0);
        double ny = Math.Clamp(NormalizedY, -1.0, 1.0);
        double mag = Math.Sqrt(nx * nx + ny * ny);
        if (mag > 1.0) { nx /= mag; ny /= mag; }

        var dot = new WpfPoint(cx + nx * (radius - 5), cy + ny * (radius - 5));
        dc.DrawLine(new MediaPen(accent, 1.3), center, dot);
        dc.DrawEllipse(accent, new MediaPen(SurfaceBrush, 1.5), dot, 6.5, 6.5);
    }
}
