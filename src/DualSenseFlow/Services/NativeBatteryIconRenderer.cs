using System.Runtime.InteropServices;

namespace DualSenseFlow.Services;

/// <summary>
/// Pure Win32 GDI High-DPI dynamic battery percentage HICON renderer for the Windows System Tray.
/// Uses zero WPF, zero WinForms, and zero GDI+ so background daemon RAM remains ~4-8 MB.
/// Color-codes battery levels (Green/White >50%, Amber 21-50%, Red <=20%), draws a subtle charging bar
/// when charging, and frees every intermediate GDI object cleanly so handle counts never leak.
/// </summary>
public static class NativeBatteryIconRenderer
{
    private const int DibRgbColors = 0;
    private const int BiRgb = 0;
    private const int TransparentBk = 1;
    private const uint DtCenter = 0x00000001;
    private const uint DtVCenter = 0x00000004;
    private const uint DtSingleLine = 0x00000020;
    private const int FwBold = 700;
    private const uint ClearTypeQuality = 5;
    private const uint AntialiasedQuality = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader BmiHeader;
        public uint BmiColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int FIcon;
        public int XHotspot;
        public int YHotspot;
        public nint HbmMask;
        public nint HbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RectStruct
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, ref BitmapInfo pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, nint lpBits);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint ho);

    [DllImport("gdi32.dll")]
    private static extern nint CreateSolidBrush(uint color);

    [DllImport("gdi32.dll")]
    private static extern nint CreatePen(int iStyle, int cWidth, uint color);

    [DllImport("gdi32.dll")]
    private static extern bool RoundRect(nint hdc, int left, int top, int right, int bottom, int width, int height);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateFontW(
        int cHeight, int cWidth, int cEscapement, int cOrientation, int cWeight,
        uint bItalic, uint bUnderline, uint bStrikeOut, uint iCharSet, uint iOutPrecision,
        uint iClipPrecision, uint iQuality, uint iPitchAndFamily, string pszFaceName);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(nint hdc, uint color);

    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(nint hdc, int mode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextW(nint hdc, string lpchText, int cchText, ref RectStruct lprc, uint format);

    [DllImport("user32.dll")]
    private static extern nint CreateIconIndirect(ref IconInfo piconinfo);

    /// <summary>
    /// Creates a crisp High-DPI HICON displaying the exact battery percentage (0..100).
    /// Caller owns the returned HICON and MUST call DestroyIcon when replacing or disposing it.
    /// </summary>
    public static nint CreateBatteryPercentageIcon(int batteryPercent, bool isCharging)
    {
        if (!OperatingSystem.IsWindows())
            return nint.Zero;

        int pct = Math.Clamp(batteryPercent, 0, 100);
        int size = ResolveTrayIconSize();

        nint memDc = nint.Zero;
        nint colorBmp = nint.Zero;
        nint maskBmp = nint.Zero;
        nint prevBmp = nint.Zero;
        nint bgBrush = nint.Zero;
        nint borderPen = nint.Zero;
        nint chargeBrush = nint.Zero;
        nint font = nint.Zero;

        try
        {
            memDc = CreateCompatibleDC(nint.Zero);
            if (memDc == nint.Zero)
                return nint.Zero;

            var bmi = new BitmapInfo
            {
                BmiHeader = new BitmapInfoHeader
                {
                    BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    BiWidth = size,
                    BiHeight = -size, // top-down 32bpp BGRA
                    BiPlanes = 1,
                    BiBitCount = 32,
                    BiCompression = BiRgb
                }
            };

            colorBmp = CreateDIBSection(memDc, ref bmi, DibRgbColors, out nint bits, nint.Zero, 0);
            if (colorBmp == nint.Zero || bits == nint.Zero)
                return nint.Zero;

            prevBmp = SelectObject(memDc, colorBmp);

            // Clear to transparent black
            int totalBytes = size * size * 4;
            unsafe
            {
                new Span<byte>((void*)bits, totalBytes).Clear();
            }

            // Color-coded palette (COLORREF = 0x00BBGGRR)
            uint textColorRef;
            uint borderColorRef;
            if (pct <= 20)
            {
                textColorRef = Rgb(248, 113, 113);   // Soft Red
                borderColorRef = Rgb(239, 68, 68);
            }
            else if (pct <= 50)
            {
                textColorRef = Rgb(250, 204, 21);    // Warm Yellow/Amber
                borderColorRef = Rgb(234, 179, 8);
            }
            else
            {
                textColorRef = isCharging ? Rgb(74, 222, 128) : Rgb(242, 245, 250);
                borderColorRef = isCharging ? Rgb(74, 222, 128) : Rgb(92, 196, 145);
            }

            uint bgColorRef = Rgb(14, 16, 22);
            bgBrush = CreateSolidBrush(bgColorRef);
            borderPen = CreatePen(0, Math.Max(1, size / 16), borderColorRef);

            nint prevBrush = SelectObject(memDc, bgBrush);
            nint prevPen = SelectObject(memDc, borderPen);
            int radius = Math.Max(4, size / 4);
            RoundRect(memDc, 0, 0, size, size, radius, radius);
            SelectObject(memDc, prevBrush);
            SelectObject(memDc, prevPen);

            // Subtle top/bottom charging accent bar when charging
            if (isCharging)
            {
                chargeBrush = CreateSolidBrush(Rgb(74, 222, 128));
                nint pb = SelectObject(memDc, chargeBrush);
                nint pp = SelectObject(memDc, borderPen);
                int barH = Math.Max(2, size / 10);
                RoundRect(memDc, 2, size - barH - 1, size - 2, size - 1, 2, 2);
                SelectObject(memDc, pb);
                SelectObject(memDc, pp);
            }

            // Crisp centered percentage text ("100" uses slightly tighter height so all 3 digits fit cleanly)
            string label = pct.ToString();
            int fontHeight = pct >= 100
                ? -(int)Math.Round(size * 0.50)
                : -(int)Math.Round(size * 0.64);

            font = CreateFontW(
                fontHeight, 0, 0, 0, FwBold,
                0, 0, 0, 1, 0, 0,
                size >= 24 ? ClearTypeQuality : AntialiasedQuality,
                0, "Segoe UI");

            nint prevFont = SelectObject(memDc, font);
            SetBkMode(memDc, TransparentBk);
            SetTextColor(memDc, textColorRef);

            var rc = new RectStruct
            {
                Left = 0,
                Top = isCharging ? -1 : 0,
                Right = size,
                Bottom = isCharging ? size - Math.Max(2, size / 10) : size
            };
            DrawTextW(memDc, label, label.Length, ref rc, DtCenter | DtVCenter | DtSingleLine);
            SelectObject(memDc, prevFont);

            // Fix alpha channel: GDI leaves alpha=0 on drawn pixels; restore opaque alpha on all non-zero pixels
            unsafe
            {
                uint* px = (uint*)bits;
                int count = size * size;
                for (int i = 0; i < count; i++)
                {
                    if ((px[i] & 0x00FFFFFF) != 0)
                    {
                        px[i] |= 0xFF000000;
                    }
                }
            }

            maskBmp = CreateBitmap(size, size, 1, 1, nint.Zero);
            var iconInfo = new IconInfo
            {
                FIcon = 1,
                HbmColor = colorBmp,
                HbmMask = maskBmp
            };

            return CreateIconIndirect(ref iconInfo);
        }
        catch
        {
            return nint.Zero;
        }
        finally
        {
            if (prevBmp != nint.Zero && memDc != nint.Zero) SelectObject(memDc, prevBmp);
            if (font != nint.Zero) DeleteObject(font);
            if (chargeBrush != nint.Zero) DeleteObject(chargeBrush);
            if (borderPen != nint.Zero) DeleteObject(borderPen);
            if (bgBrush != nint.Zero) DeleteObject(bgBrush);
            if (colorBmp != nint.Zero) DeleteObject(colorBmp);
            if (maskBmp != nint.Zero) DeleteObject(maskBmp);
            if (memDc != nint.Zero) DeleteDC(memDc);
        }
    }

    private static int ResolveTrayIconSize()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            if (dpi >= 168) return 32;
            if (dpi >= 120) return 24;
        }
        catch { /* fallback */ }
        return 16;
    }

    private static uint Rgb(byte r, byte g, byte b) =>
        (uint)(r | (g << 8) | (b << 16));
}
