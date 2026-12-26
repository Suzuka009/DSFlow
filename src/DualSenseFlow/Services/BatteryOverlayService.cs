using System.Runtime.InteropServices;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Services;

/// <summary>
/// Fullscreen-friendly, zero-WPF native Win32 Layered Window Battery Overlay Toast.
/// Configured with WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED
/// so it floats cleanly over borderless fullscreen games with smooth fade/slide animations
/// without EVER stealing focus, triggering Alt-Tab, or blocking mouse clicks.
/// </summary>
public sealed class BatteryOverlayService : IDisposable
{
    private const uint WsPopup = 0x80000000;
    private const uint WsExTopMost = 0x00000008;
    private const uint WsExTransparent = 0x00000020;
    private const uint WsExToolWindow = 0x00000080;
    private const uint WsExLayered = 0x00080000;
    private const uint WsExNoActivate = 0x08000000;

    private const int SwShowNoActivate = 4;
    private const uint UlwAlpha = 0x00000002;
    private const byte AcSrcOver = 0x00;
    private const byte AcSrcAlpha = 0x01;
    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const int DibRgbColors = 0;
    private const uint BiRgb = 0;
    private const int TransparentBk = 1;
    private const uint DtLeft = 0x00000000;
    private const uint DtSingleLine = 0x00000020;
    private const uint DtEndEllipsis = 0x00008000;

    private delegate nint WndProcDelegate(nint hWnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint CbSize;
        public uint Style;
        public nint LpfnWndProc;
        public int CbClsExtra;
        public int CbWndExtra;
        public nint HInstance;
        public nint HIcon;
        public nint HCursor;
        public nint HbrBackground;
        public string? LpszMenuName;
        public string LpszClassName;
        public nint HIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SizeStruct { public int Cx; public int Cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RectStruct { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsgStruct
    {
        public nint HWnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public PointStruct Pt;
    }

    private const uint PmRemove = 0x0001;

    [DllImport("user32.dll")]
    private static extern bool PeekMessageW(out MsgStruct lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MsgStruct lpMsg);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessageW(ref MsgStruct lpMsg);

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WndClassEx lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint hWnd, uint uMsg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDc);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(
        nint hWnd, nint hdcDst, ref PointStruct pptDst, ref SizeStruct psize,
        nint hdcSrc, ref PointStruct pptSrc, uint crKey, ref BlendFunction pblend, uint dwFlags);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, ref BitmapInfo pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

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

    private readonly object _toastLock = new();
    private CancellationTokenSource? _activeToastCts;
    private WndProcDelegate? _wndProc;
    private bool _classRegistered;
    private string _className = string.Empty;
    private bool _disposed;

    public void ShowOverlayToast(
        string title,
        string subtitle,
        int batteryPercent,
        AppSettings settings,
        bool isWarning = false,
        int holdDurationMs = 3800)
    {
        if (_disposed || !OperatingSystem.IsWindows() || !settings.EnableFullscreenOverlayToast)
            return;

        CancellationTokenSource cts;
        lock (_toastLock)
        {
            try { _activeToastCts?.Cancel(); } catch { /* ignore */ }
            try { _activeToastCts?.Dispose(); } catch { /* ignore */ }
            cts = new CancellationTokenSource();
            _activeToastCts = cts;
        }

        var ct = cts.Token;
        var theme = settings.Theme;
        var accent = settings.Accent;
        string customHex = settings.CustomAccentHex;
        var corner = settings.OverlayPosition;

        var thread = new Thread(() => RunOverlayAnimationThread(
            title, subtitle, Math.Clamp(batteryPercent, 0, 100),
            theme, accent, customHex, corner, isWarning, holdDurationMs, ct))
        {
            IsBackground = true,
            Name = "DSFlow_BatteryOverlayToast"
        };
        thread.Start();
    }

    private void RunOverlayAnimationThread(
        string title,
        string subtitle,
        int batteryPercent,
        AppThemeId theme,
        AppAccentId accent,
        string customHex,
        OverlayCornerPosition corner,
        bool isWarning,
        int holdDurationMs,
        CancellationToken ct)
    {
        const int width = 336;
        const int height = 78;
        const int margin = 24;

        nint hWnd = nint.Zero;
        nint screenDc = nint.Zero;
        nint memDc = nint.Zero;
        nint dib = nint.Zero;
        nint prevBmp = nint.Zero;

        try
        {
            nint hInst = GetModuleHandleW(null);
            EnsureWindowClassRegistered(hInst);

            int screenW = Math.Max(800, GetSystemMetrics(SmCxScreen));
            int screenH = Math.Max(600, GetSystemMetrics(SmCyScreen));

            var (targetX, targetY) = corner switch
            {
                OverlayCornerPosition.TopLeft => (margin, margin),
                OverlayCornerPosition.BottomRight => (screenW - width - margin, screenH - height - margin - 42),
                OverlayCornerPosition.BottomLeft => (margin, screenH - height - margin - 42),
                _ => (screenW - width - margin, margin)
            };

            uint exStyle = WsExTopMost | WsExNoActivate | WsExTransparent | WsExToolWindow | WsExLayered;
            hWnd = CreateWindowExW(exStyle, _className, "DSFlow Battery Toast", WsPopup,
                targetX, targetY, width, height, nint.Zero, nint.Zero, hInst, nint.Zero);
            if (hWnd == nint.Zero)
                return;

            screenDc = GetDC(nint.Zero);
            memDc = CreateCompatibleDC(screenDc);
            var bmi = new BitmapInfo
            {
                BmiHeader = new BitmapInfoHeader
                {
                    BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    BiWidth = width,
                    BiHeight = -height,
                    BiPlanes = 1,
                    BiBitCount = 32,
                    BiCompression = BiRgb
                }
            };

            dib = CreateDIBSection(memDc, ref bmi, DibRgbColors, out nint bits, nint.Zero, 0);
            if (dib == nint.Zero || bits == nint.Zero)
                return;

            prevBmp = SelectObject(memDc, dib);
            RenderToastSurface(memDc, bits, width, height, title, subtitle, batteryPercent, theme, accent, customHex, isWarning);

            ShowWindow(hWnd, SwShowNoActivate);

            var size = new SizeStruct { Cx = width, Cy = height };
            var srcPt = new PointStruct { X = 0, Y = 0 };
            int slideOffset = corner is OverlayCornerPosition.TopLeft or OverlayCornerPosition.BottomLeft ? -24 : 24;

            // Smooth 240ms slide + fade enter
            for (int step = 0; step <= 14 && !ct.IsCancellationRequested; step++)
            {
                double t = step / 14.0;
                double ease = 1.0 - Math.Pow(1.0 - t, 3);
                var pt = new PointStruct { X = targetX + (int)Math.Round(slideOffset * (1.0 - ease)), Y = targetY };
                var blend = new BlendFunction { BlendOp = AcSrcOver, BlendFlags = 0, SourceConstantAlpha = (byte)(245 * ease), AlphaFormat = AcSrcAlpha };
                UpdateLayeredWindow(hWnd, screenDc, ref pt, ref size, memDc, ref srcPt, 0, ref blend, UlwAlpha);
                PumpPendingMessages(hWnd);
                Thread.Sleep(16);
            }

            // Hold visible
            int elapsed = 0;
            while (elapsed < holdDurationMs && !ct.IsCancellationRequested)
            {
                PumpPendingMessages(hWnd);
                Thread.Sleep(40);
                elapsed += 40;
            }

            // Smooth 240ms fade + slide exit
            for (int step = 0; step <= 14 && !ct.IsCancellationRequested; step++)
            {
                double t = step / 14.0;
                double ease = 1.0 - t;
                var pt = new PointStruct { X = targetX + (int)Math.Round(slideOffset * t), Y = targetY };
                var blend = new BlendFunction { BlendOp = AcSrcOver, BlendFlags = 0, SourceConstantAlpha = (byte)(245 * ease), AlphaFormat = AcSrcAlpha };
                UpdateLayeredWindow(hWnd, screenDc, ref pt, ref size, memDc, ref srcPt, 0, ref blend, UlwAlpha);
                PumpPendingMessages(hWnd);
                Thread.Sleep(16);
            }
        }
        catch
        {
            // Never crash daemon if overlay cannot be displayed
        }
        finally
        {
            if (prevBmp != nint.Zero && memDc != nint.Zero) SelectObject(memDc, prevBmp);
            if (dib != nint.Zero) DeleteObject(dib);
            if (memDc != nint.Zero) DeleteDC(memDc);
            if (screenDc != nint.Zero) ReleaseDC(nint.Zero, screenDc);
            if (hWnd != nint.Zero) DestroyWindow(hWnd);
        }
    }

    private static void PumpPendingMessages(nint hWnd)
    {
        while (PeekMessageW(out var msg, hWnd, 0, 0, PmRemove))
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }
    }

    private void RenderToastSurface(
        nint memDc,
        nint bits,
        int w,
        int h,
        string title,
        string subtitle,
        int batteryPercent,
        AppThemeId theme,
        AppAccentId accent,
        string customHex,
        bool isWarning)
    {
        unsafe
        {
            new Span<byte>((void*)bits, w * h * 4).Clear();
        }

        bool isLight = theme == AppThemeId.PorcelainLight;
        uint bgColor = theme switch
        {
            AppThemeId.ObsidianSlate => Rgb(25, 31, 44),
            AppThemeId.BrushedGraphite => Rgb(32, 34, 38),
            AppThemeId.PorcelainLight => Rgb(246, 244, 240),
            _ => Rgb(18, 20, 27)
        };
        uint borderColor = isLight ? Rgb(208, 204, 194) : Rgb(46, 52, 68);
        uint textPrimary = isLight ? Rgb(24, 27, 34) : Rgb(240, 243, 248);
        uint textSecondary = isLight ? Rgb(92, 98, 112) : Rgb(150, 158, 178);
        uint accentColor = ResolveAccentColorRef(accent, customHex, isWarning);

        nint bgBrush = CreateSolidBrush(bgColor);
        nint borderPen = CreatePen(0, 1, borderColor);
        nint accentBrush = CreateSolidBrush(accentColor);
        nint accentPen = CreatePen(0, 1, accentColor);
        nint titleFont = CreateFontW(-16, 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        nint subFont = CreateFontW(-13, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

        try
        {
            nint pb = SelectObject(memDc, bgBrush);
            nint pp = SelectObject(memDc, borderPen);
            RoundRect(memDc, 0, 0, w, h, 18, 18);

            // Left accent pill indicator
            SelectObject(memDc, accentBrush);
            SelectObject(memDc, accentPen);
            RoundRect(memDc, 12, 16, 17, h - 16, 4, 4);

            // Battery progress bar at bottom
            int barX = 28;
            int barW = w - 44;
            int barY = h - 14;
            int fillW = Math.Max(4, (int)Math.Round(barW * (batteryPercent / 100.0)));
            RoundRect(memDc, barX, barY, barX + fillW, barY + 4, 3, 3);

            SelectObject(memDc, pb);
            SelectObject(memDc, pp);

            SetBkMode(memDc, TransparentBk);

            nint pf = SelectObject(memDc, titleFont);
            SetTextColor(memDc, textPrimary);
            var titleRc = new RectStruct { Left = 28, Top = 14, Right = w - 16, Bottom = 36 };
            DrawTextW(memDc, title, title.Length, ref titleRc, DtLeft | DtSingleLine | DtEndEllipsis);

            SelectObject(memDc, subFont);
            SetTextColor(memDc, textSecondary);
            var subRc = new RectStruct { Left = 28, Top = 36, Right = w - 16, Bottom = 56 };
            DrawTextW(memDc, subtitle, subtitle.Length, ref subRc, DtLeft | DtSingleLine | DtEndEllipsis);

            SelectObject(memDc, pf);

            // Ensure premultiplied opaque alpha on drawn pixels
            unsafe
            {
                uint* px = (uint*)bits;
                int count = w * h;
                for (int i = 0; i < count; i++)
                {
                    if ((px[i] & 0x00FFFFFF) != 0)
                    {
                        px[i] |= 0xFF000000;
                    }
                }
            }
        }
        finally
        {
            DeleteObject(subFont);
            DeleteObject(titleFont);
            DeleteObject(accentPen);
            DeleteObject(accentBrush);
            DeleteObject(borderPen);
            DeleteObject(bgBrush);
        }
    }

    private void EnsureWindowClassRegistered(nint hInst)
    {
        lock (_toastLock)
        {
            if (_classRegistered) return;
            _className = $"DSFlow_OverlayToast_{Environment.ProcessId}";
            _wndProc = DefWindowProcW;
            var wc = new WndClassEx
            {
                CbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                LpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                HInstance = hInst,
                LpszClassName = _className
            };
            RegisterClassExW(ref wc);
            _classRegistered = true;
        }
    }

    private static uint ResolveAccentColorRef(AppAccentId accent, string customHex, bool isWarning)
    {
        if (isWarning)
            return Rgb(240, 106, 120);

        if (accent == AppAccentId.Custom && SwitchSpiColorProtocol.TryParseHexRgb(customHex, out byte r, out byte g, out byte b))
            return Rgb(r, g, b);

        return accent switch
        {
            AppAccentId.IceBlue => Rgb(122, 168, 232),
            AppAccentId.MutedEmerald => Rgb(92, 196, 145),
            AppAccentId.WarmAmber => Rgb(224, 164, 88),
            _ => Rgb(220, 225, 234)
        };
    }

    private static uint Rgb(byte r, byte g, byte b) => (uint)(r | (g << 8) | (b << 16));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_toastLock)
        {
            try { _activeToastCts?.Cancel(); } catch { /* ignore */ }
            try { _activeToastCts?.Dispose(); } catch { /* ignore */ }
            _activeToastCts = null;
        }
    }
}
