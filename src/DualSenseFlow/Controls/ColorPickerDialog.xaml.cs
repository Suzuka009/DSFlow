using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;

namespace DualSenseFlow.Controls;

public partial class ColorPickerDialog : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointStruct lpPoint);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDc);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(nint hdc, int x, int y);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private double _hue = 214;
    private double _sat = 1.0;
    private double _val = 1.0;
    private bool _suppressUpdates;
    private bool _draggingSv;
    private bool _draggingHue;

    public string SelectedHex { get; private set; } = "#0070FF";
    public string SwatchName => string.IsNullOrWhiteSpace(SwatchNameInput.Text) ? SelectedHex : SwatchNameInput.Text.Trim();

    public ColorPickerDialog(string initialHex, string title = "Custom Color Picker", bool showNameInput = false, string? initialName = null)
    {
        InitializeComponent();
        DialogTitleText.Text = title;

        if (showNameInput)
        {
            SwatchNamePanel.Visibility = Visibility.Visible;
            SwatchNameInput.Text = initialName ?? "Custom Swatch";
        }

        if (SwitchSpiColorProtocol.TryParseHexRgb(initialHex, out byte r, out byte g, out byte b))
        {
            SetFromRgb(r, g, b);
        }
        else
        {
            SetFromRgb(0, 112, 255);
        }

        Loaded += (_, _) => UpdateThumbPositions();
    }

    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void OnSvMouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        SvCanvas.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void OnSvMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSv) UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void OnSvMouseUp(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = false;
        SvCanvas.ReleaseMouseCapture();
    }

    private void UpdateSvFromPoint(Point p)
    {
        if (SvCanvas.ActualWidth <= 1 || SvCanvas.ActualHeight <= 1) return;
        _sat = Math.Clamp(p.X / SvCanvas.ActualWidth, 0, 1);
        _val = Math.Clamp(1.0 - (p.Y / SvCanvas.ActualHeight), 0, 1);
        SyncFromHsv();
    }

    private void OnHueMouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        HueStrip.CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueStrip));
    }

    private void OnHueMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue) UpdateHueFromPoint(e.GetPosition(HueStrip));
    }

    private void OnHueMouseUp(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = false;
        HueStrip.ReleaseMouseCapture();
    }

    private void UpdateHueFromPoint(Point p)
    {
        if (HueStrip.ActualHeight <= 1) return;
        _hue = Math.Clamp((p.Y / HueStrip.ActualHeight) * 360.0, 0, 359.9);
        SyncFromHsv();
    }

    private void OnRgbSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUpdates) return;
        SetFromRgb((byte)Math.Round(RedSlider.Value), (byte)Math.Round(GreenSlider.Value), (byte)Math.Round(BlueSlider.Value));
    }

    private void OnHexTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressUpdates) return;
        if (SwitchSpiColorProtocol.TryParseHexRgb(HexInput.Text, out byte r, out byte g, out byte b))
        {
            SetFromRgb(r, g, b, skipHexText: true);
        }
    }

    private async void OnEyedropperClick(object sender, RoutedEventArgs e)
    {
        if (!OperatingSystem.IsWindows()) return;

        EyedropperButton.Content = "Click anywhere...";
        EyedropperButton.IsEnabled = false;

        try
        {
            // Wait for button release, then sample pixel under cursor on next left-click
            await Task.Delay(250);
            var (r, g, b, captured) = await Task.Run(() =>
            {
                const int vkLButton = 0x01;
                const int vkEscape = 0x1B;
                var deadline = DateTime.UtcNow.AddSeconds(12);

                while (DateTime.UtcNow < deadline)
                {
                    if ((GetAsyncKeyState(vkEscape) & 0x8000) != 0)
                        return ((byte)0, (byte)0, (byte)0, false);

                    if ((GetAsyncKeyState(vkLButton) & 0x8000) != 0)
                    {
                        if (GetCursorPos(out var pt))
                        {
                            nint hdc = GetDC(nint.Zero);
                            if (hdc != nint.Zero)
                            {
                                try
                                {
                                    uint colorRef = GetPixel(hdc, pt.X, pt.Y);
                                    byte rr = (byte)(colorRef & 0xFF);
                                    byte gg = (byte)((colorRef >> 8) & 0xFF);
                                    byte bb = (byte)((colorRef >> 16) & 0xFF);
                                    return (rr, gg, bb, true);
                                }
                                finally
                                {
                                    ReleaseDC(nint.Zero, hdc);
                                }
                            }
                        }
                    }
                    Thread.Sleep(20);
                }
                return ((byte)0, (byte)0, (byte)0, false);
            });

            if (captured)
            {
                SetFromRgb(r, g, b);
            }
        }
        finally
        {
            EyedropperButton.Content = "Eyedropper";
            EyedropperButton.IsEnabled = true;
            Activate();
        }
    }

    private void SetFromRgb(byte r, byte g, byte b, bool skipHexText = false)
    {
        RgbToHsv(r, g, b, out _hue, out _sat, out _val);
        ApplyUiValues(r, g, b, skipHexText);
    }

    private void SyncFromHsv()
    {
        var rgb = ColorMath.HsvToRgb(_hue, _sat, _val);
        ApplyUiValues(rgb.R, rgb.G, rgb.B, skipHexText: false);
    }

    private void ApplyUiValues(byte r, byte g, byte b, bool skipHexText)
    {
        _suppressUpdates = true;
        try
        {
            SelectedHex = SwitchSpiColorProtocol.FormatHex(r, g, b);
            PreviewSwatch.Background = new SolidColorBrush(Color.FromRgb(r, g, b));

            var pureHue = ColorMath.HsvToRgb(_hue, 1.0, 1.0);
            SvCanvas.Background = new SolidColorBrush(Color.FromRgb(pureHue.R, pureHue.G, pureHue.B));

            RedSlider.Value = r;
            GreenSlider.Value = g;
            BlueSlider.Value = b;
            RedValueText.Text = r.ToString();
            GreenValueText.Text = g.ToString();
            BlueValueText.Text = b.ToString();
            if (!skipHexText) HexInput.Text = SelectedHex;

            HsvSummaryText.Text = $"HSV: {_hue:0}°, {_sat * 100:0}%, {_val * 100:0}%";
            UpdateThumbPositions();
        }
        finally
        {
            _suppressUpdates = false;
        }
    }

    private void UpdateThumbPositions()
    {
        if (SvCanvas.ActualWidth > 1 && SvCanvas.ActualHeight > 1)
        {
            Canvas.SetLeft(SvThumb, _sat * SvCanvas.ActualWidth - SvThumb.Width * 0.5);
            Canvas.SetTop(SvThumb, (1.0 - _val) * SvCanvas.ActualHeight - SvThumb.Height * 0.5);
        }

        if (HueStrip.ActualHeight > 1)
        {
            Canvas.SetTop(HueThumb, Math.Clamp((_hue / 360.0) * HueStrip.ActualHeight - 3, 0, HueStrip.ActualHeight - 6));
        }
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        double rf = r / 255.0;
        double gf = g / 255.0;
        double bf = b / 255.0;
        double max = Math.Max(rf, Math.Max(gf, bf));
        double min = Math.Min(rf, Math.Min(gf, bf));
        double delta = max - min;

        v = max;
        s = max <= 0.0001 ? 0 : delta / max;

        if (delta <= 0.0001)
        {
            h = 0;
        }
        else if (max == rf)
        {
            h = 60.0 * (((gf - bf) / delta) % 6.0);
        }
        else if (max == gf)
        {
            h = 60.0 * (((bf - rf) / delta) + 2.0);
        }
        else
        {
            h = 60.0 * (((rf - gf) / delta) + 4.0);
        }

        if (h < 0) h += 360.0;
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
