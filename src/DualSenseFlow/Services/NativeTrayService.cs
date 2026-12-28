using System.Runtime.InteropServices;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.MultiPlayer;

namespace DualSenseFlow.Services;

/// <summary>
/// Pure native Win32 System Tray implementation using Shell_NotifyIconW + a hidden
/// message window and native Win32 popup menu (ZERO WPF, ZERO WinForms, ZERO GDI+).
/// Keeps background daemon RAM floor ultra-low (~4-8 MB).
/// </summary>
public sealed class NativeTrayService : IDisposable
{
    private const uint WmUser = 0x0400;
    private const uint WmTrayCallback = WmUser + 1;
    private const uint WmDestroy = 0x0002;
    private const uint WmClose = 0x0010;
    private const uint WmLButtonDblClk = 0x0203;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmContextMenu = 0x007B;

    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;

    private const uint NiifInfo = 0x00000001;
    private const uint NiifWarning = 0x00000002;

    private const uint MfString = 0x00000000;
    private const uint MfGrayed = 0x00000001;
    private const uint MfChecked = 0x00000008;
    private const uint MfPopup = 0x00000010;
    private const uint MfSeparator = 0x00000800;

    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmBottomAlign = 0x0020;

    private const uint CmdOpenUi = 1001;
    private const uint CmdToggleRgb = 1002;
    private const uint CmdCheckUpdates = 1003;
    private const uint CmdExit = 1004;
    private const uint CmdToggleRemapping = 1005;
    private const uint CmdProfileBase = 2000;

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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint CbSize;
        public nint HWnd;
        public uint UId;
        public uint UFlags;
        public uint UCallbackMessage;
        public nint HIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string SzTip;
        public uint DwState;
        public uint DwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string SzInfo;
        public uint UTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string SzInfoTitle;
        public uint DwInfoFlags;
        public Guid GuidItem;
        public nint HBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint HWnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public PointStruct Pt;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint hWnd, uint uMsg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Msg lpMsg);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessageW(ref Msg lpMsg);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int nExitCode);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PointStruct lpPoint);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(nint hMenu, uint uFlags, int x, int y, nint hWnd, nint lptpm);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint hMenu);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, out nint phiconLarge, out nint phiconSmall, uint nIcons);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    private readonly ControllerCoordinatorService _coordinator;
    private readonly GitHubUpdateService _updater;
    private readonly Action _openUiAction;
    private readonly Action _exitAction;
    private readonly object _notifyLock = new();

    private WndProcDelegate? _wndProcDelegate;
    private nint _hWnd;
    private nint _defaultIcon;
    private nint _dynamicBatteryIcon;
    private int _renderedBatteryPercent = -1;
    private bool _renderedCharging;
    private bool _renderedConnected;
    private uint _taskbarCreatedMsg;
    private bool _iconAdded;
    private volatile bool _disposed;

    public NativeTrayService(
        ControllerCoordinatorService coordinator,
        GitHubUpdateService updater,
        Action openUiAction,
        Action exitAction)
    {
        _coordinator = coordinator;
        _updater = updater;
        _openUiAction = openUiAction;
        _exitAction = exitAction;
    }

    /// <summary>
    /// Runs the native Win32 message pump on the calling thread until RequestQuit() is called.
    /// </summary>
    public void RunMessageLoop()
    {
        nint hInstance = GetModuleHandleW(null);
        string className = $"DSFlow_TrayWindow_{Environment.ProcessId}";

        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");
        _wndProcDelegate = WindowProc;

        var wc = new WndClassEx
        {
            CbSize = (uint)Marshal.SizeOf<WndClassEx>(),
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            HInstance = hInstance,
            LpszClassName = className
        };

        RegisterClassExW(ref wc);

        // Top-level invisible window (supports TaskbarCreated broadcasts + popup menus)
        _hWnd = CreateWindowExW(0, className, "DSFlow", 0, 0, 0, 0, 0, nint.Zero, nint.Zero, hInstance, nint.Zero);
        _defaultIcon = LoadEmbeddedExeIcon();

        AddTrayIcon();

        _coordinator.ConnectionStateChanged += OnStateChanged;
        _coordinator.BatteryUpdated += OnBatteryUpdated;
        _coordinator.LowBatteryAlertTriggered += OnLowBatteryAlert;
        _coordinator.FullBatteryAlertTriggered += OnFullBatteryAlert;
        _coordinator.RemappingStateChanged += OnRemappingStateChanged;
        _coordinator.RgbAnimation.PausedStateChanged += OnRgbPausedChanged;
        _updater.UpdateAvailableDetected += OnUpdateAvailableDetected;

        RefreshTrayIconAndTooltip();

        while (GetMessageW(out Msg msg, nint.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }

        RemoveTrayIcon();
    }

    public void RequestQuit()
    {
        if (_hWnd != nint.Zero)
        {
            PostMessageW(_hWnd, WmClose, nint.Zero, nint.Zero);
        }
    }

    public void ShowBalloon(string title, string message, bool isWarning = false)
    {
        if (_disposed || _hWnd == nint.Zero || !_iconAdded)
            return;

        lock (_notifyLock)
        {
            var data = CreateBaseIconData();
            data.UFlags = NifInfo;
            data.SzInfoTitle = Truncate(title, 63);
            data.SzInfo = Truncate(message, 255);
            data.DwInfoFlags = isWarning ? NiifWarning : NiifInfo;
            Shell_NotifyIconW(NimModify, ref data);
        }
    }

    private void OnStateChanged(ControllerConnectionInfo _) => RefreshTrayIconAndTooltip();
    private void OnBatteryUpdated(int _, BatteryChargingState __) => RefreshTrayIconAndTooltip();
    private void OnRgbPausedChanged(bool _) => RefreshTrayIconAndTooltip();

    private void OnLowBatteryAlert(int batteryPercent)
    {
        if (!_coordinator.Settings.EnableFullscreenOverlayToast)
        {
            ShowBalloon(
                "DSFlow — Low Battery",
                $"Your controller battery is at {batteryPercent}%. Connect via USB-C to recharge.",
                isWarning: true);
        }
    }

    private void OnFullBatteryAlert()
    {
        if (!_coordinator.Settings.EnableFullscreenOverlayToast)
        {
            ShowBalloon(
                "DSFlow — Battery Full",
                "Your controller is fully charged (100%).",
                isWarning: false);
        }
    }

    private void OnRemappingStateChanged(bool enabled, bool fromHardwareCombo)
    {
        if (fromHardwareCombo && !_coordinator.Settings.EnableFullscreenOverlayToast)
        {
            ShowBalloon(
                enabled ? "DSFlow — Remapping ON" : "DSFlow — Remapping OFF",
                enabled
                    ? $"Profile \"{ _coordinator.ActiveProfile.Name }\" remapping enabled via PS/Home + Create/Back."
                    : "Remapping turned off via PS/Home + Create/Back.",
                isWarning: false);
        }
        RefreshTrayIconAndTooltip();
    }

    private void OnUpdateAvailableDetected(string latestVersion)
    {
        ShowBalloon(
            $"DSFlow {latestVersion} Available",
            "Open DSFlow → Settings & Tray → Updates to install in one click.",
            isWarning: false);
    }

    private nint WindowProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == _taskbarCreatedMsg && _taskbarCreatedMsg != 0)
        {
            AddTrayIcon();
            RefreshTrayIconAndTooltip(forceIconRebuild: true);
            return nint.Zero;
        }

        if (msg == WmTrayCallback)
        {
            uint mouseMsg = (uint)(lParam.ToInt64() & 0xFFFF);
            if (mouseMsg == WmLButtonDblClk)
            {
                _openUiAction();
            }
            else if (mouseMsg is WmRButtonUp or WmContextMenu)
            {
                ShowNativeContextMenu();
            }
            return nint.Zero;
        }

        if (msg == WmClose)
        {
            DestroyWindow(hWnd);
            return nint.Zero;
        }

        if (msg == WmDestroy)
        {
            PostQuitMessage(0);
            return nint.Zero;
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    // True when the slot on display isn't the DualSense that HidService is reading
    private static bool IsOtherController(PlayerSlotState? slot, ControllerConnectionInfo conn) =>
        slot?.IsConnected == true &&
        (!conn.IsConnected || !string.Equals(slot.DeviceId, conn.DevicePath, StringComparison.OrdinalIgnoreCase));

    private void ShowNativeContextMenu()
    {
        nint hMenu = CreatePopupMenu();
        nint hProfilesSub = CreatePopupMenu();
        if (hMenu == nint.Zero)
            return;

        try
        {
            // Status header (disabled) — reflects any connected PlayStation, Xbox, or Switch controller
            var activeSlot = _coordinator.GetActiveDisplaySlot();
            var conn = _coordinator.HidService.ConnectionInfo;
            bool isConnected = conn.IsConnected || (activeSlot?.IsConnected == true);
            string statusLine;
            if (isConnected)
            {
                string ctrlName = activeSlot?.IsConnected == true ? activeSlot.ControllerName : conn.ControllerName;
                int slotNum = activeSlot?.IsConnected == true ? activeSlot.SlotNumber : 1;
                var transportType = activeSlot?.IsConnected == true ? activeSlot.ConnectionType : conn.ConnectionType;
                string transport = transportType == ConnectionType.Bluetooth ? "BT" : "USB";
                int batt = IsOtherController(activeSlot, conn) ? activeSlot!.BatteryPercent
                    : _coordinator.HidService.LatestInput.BatteryPercent;
                statusLine = $"P{slotNum} • {ctrlName} ({transport}) • {batt}%";
            }
            else
            {
                statusLine = "DSFlow • No Controller Connected";
            }

            AppendMenuW(hMenu, MfString | MfGrayed, 0, statusLine);
            AppendMenuW(hMenu, MfSeparator, 0, null);

            AppendMenuW(hMenu, MfString, CmdOpenUi, "Open DSFlow");

            bool remappingOn = _coordinator.Settings.RemappingEnabled;
            uint remapFlags = MfString | (remappingOn ? MfChecked : 0u);
            AppendMenuW(hMenu, remapFlags, CmdToggleRemapping, remappingOn ? "Remapping: ON (Click to Pause)" : "Remapping: OFF (Click to Enable)");

            bool rgbPaused = _coordinator.RgbAnimation.IsPaused;
            string rgbText = rgbPaused ? "Resume RGB Cycling" : "Pause RGB Cycling";
            uint rgbFlags = MfString | (!rgbPaused && _coordinator.ActiveProfile.Lighting.Mode == LedMode.RainbowCycle ? MfChecked : 0u);
            AppendMenuW(hMenu, rgbFlags, CmdToggleRgb, rgbText);

            // Switch Profile submenu
            var profiles = _coordinator.ProfileStorage.Profiles;
            string activeId = _coordinator.ActiveProfile.Id;
            for (int i = 0; i < profiles.Count && i < 64; i++)
            {
                uint pFlags = MfString | (profiles[i].Id == activeId ? MfChecked : 0u);
                AppendMenuW(hProfilesSub, pFlags, (nuint)(CmdProfileBase + i), profiles[i].Name);
            }
            AppendMenuW(hMenu, MfPopup, (nuint)hProfilesSub, "Switch Profile");

            var updateStatus = _updater.CurrentStatus;
            string updateLabel = updateStatus.IsUpdateAvailable
                ? $"Update Available ({updateStatus.LatestVersion}) — Open Settings"
                : "Check for Updates";
            AppendMenuW(hMenu, MfString, CmdCheckUpdates, updateLabel);

            AppendMenuW(hMenu, MfSeparator, 0, null);
            AppendMenuW(hMenu, MfString, CmdExit, "Exit");

            GetCursorPos(out PointStruct pt);
            SetForegroundWindow(_hWnd);

            uint cmd = TrackPopupMenuEx(hMenu, TpmRightButton | TpmReturnCmd | TpmBottomAlign, pt.X, pt.Y, _hWnd, nint.Zero);
            PostMessageW(_hWnd, 0, nint.Zero, nint.Zero);

            if (cmd == CmdOpenUi)
            {
                _openUiAction();
            }
            else if (cmd == CmdToggleRemapping)
            {
                _coordinator.SetRemappingEnabled(!_coordinator.Settings.RemappingEnabled, fromHardwareCombo: false, persist: true);
            }
            else if (cmd == CmdToggleRgb)
            {
                _coordinator.ToggleRgbPause();
            }
            else if (cmd == CmdCheckUpdates)
            {
                if (_updater.CurrentStatus.IsUpdateAvailable)
                {
                    _openUiAction();
                }
                else
                {
                    _ = Task.Run(async () =>
                    {
                        var result = await _updater.CheckForUpdatesAsync(notifyIfAvailable: false).ConfigureAwait(false);
                        if (result.IsUpdateAvailable)
                        {
                            ShowBalloon($"DSFlow {result.LatestVersion} Available", "Open DSFlow → Settings & Tray to download and install.", false);
                        }
                        else
                        {
                            ShowBalloon("DSFlow Updates", result.StatusMessage, false);
                        }
                    });
                }
            }
            else if (cmd == CmdExit)
            {
                _exitAction();
            }
            else if (cmd >= CmdProfileBase && cmd < CmdProfileBase + (uint)profiles.Count)
            {
                int idx = (int)(cmd - CmdProfileBase);
                _coordinator.SwitchProfile(profiles[idx].Id);
            }
        }
        finally
        {
            if (hProfilesSub != nint.Zero) DestroyMenu(hProfilesSub);
            DestroyMenu(hMenu);
        }
    }

    private void AddTrayIcon()
    {
        if (_hWnd == nint.Zero) return;
        lock (_notifyLock)
        {
            var data = CreateBaseIconData();
            data.UFlags = NifMessage | NifIcon | NifTip;
            data.UCallbackMessage = WmTrayCallback;
            data.HIcon = _dynamicBatteryIcon != nint.Zero ? _dynamicBatteryIcon : _defaultIcon;
            data.SzTip = "DSFlow — Ready";
            _iconAdded = Shell_NotifyIconW(NimAdd, ref data);
        }
    }

    private void RefreshTrayIconAndTooltip(bool forceIconRebuild = false)
    {
        if (_disposed || _hWnd == nint.Zero || !_iconAdded)
            return;

        var activeSlot = _coordinator.GetActiveDisplaySlot();
        var conn = _coordinator.HidService.ConnectionInfo;
        bool isConnected = conn.IsConnected || (activeSlot?.IsConnected == true);

        bool useSlot = IsOtherController(activeSlot, conn);
        int batteryPct = useSlot ? activeSlot!.BatteryPercent : _coordinator.HidService.LatestInput.BatteryPercent;
        var chargingState = useSlot ? activeSlot!.ChargingState : _coordinator.HidService.LatestInput.ChargingState;
        bool isCharging = chargingState is BatteryChargingState.Charging or BatteryChargingState.Full;

        string tip;
        if (isConnected)
        {
            string ctrlName = activeSlot?.IsConnected == true ? activeSlot.ControllerName : conn.ControllerName;
            int slotNum = activeSlot?.IsConnected == true ? activeSlot.SlotNumber : 1;
            var transportType = activeSlot?.IsConnected == true ? activeSlot.ConnectionType : conn.ConnectionType;
            string transport = transportType == ConnectionType.Bluetooth ? "BT" : "USB";
            string chargeLabel = chargingState switch
            {
                BatteryChargingState.Charging => "Charging",
                BatteryChargingState.Full => "Full",
                BatteryChargingState.Discharging => "Battery",
                _ => "Connected"
            };
            tip = $"DSFlow • P{slotNum} {ctrlName} ({transport}) • {batteryPct}% ({chargeLabel})";
        }
        else
        {
            tip = "DSFlow • No Controller Connected";
        }

        lock (_notifyLock)
        {
            uint flags = NifTip;
            nint iconToUse = _defaultIcon;

            bool iconStateChanged = forceIconRebuild ||
                                    isConnected != _renderedConnected ||
                                    (isConnected && (batteryPct != _renderedBatteryPercent || isCharging != _renderedCharging));

            if (iconStateChanged)
            {
                nint previousDynamic = _dynamicBatteryIcon;
                if (isConnected)
                {
                    nint created = NativeBatteryIconRenderer.CreateBatteryPercentageIcon(batteryPct, isCharging);
                    _dynamicBatteryIcon = created;
                    iconToUse = created != nint.Zero ? created : _defaultIcon;
                }
                else
                {
                    _dynamicBatteryIcon = nint.Zero;
                    iconToUse = _defaultIcon;
                }

                _renderedConnected = isConnected;
                _renderedBatteryPercent = batteryPct;
                _renderedCharging = isCharging;
                flags |= NifIcon;

                var data = CreateBaseIconData();
                data.UFlags = flags;
                data.HIcon = iconToUse;
                data.SzTip = Truncate(tip, 127);
                Shell_NotifyIconW(NimModify, ref data);

                // Strictly destroy the previous dynamic HICON AFTER Shell_NotifyIconW adopts the new handle
                if (previousDynamic != nint.Zero && previousDynamic != _dynamicBatteryIcon)
                {
                    DestroyIcon(previousDynamic);
                }
            }
            else
            {
                var data = CreateBaseIconData();
                data.UFlags = NifTip;
                data.SzTip = Truncate(tip, 127);
                Shell_NotifyIconW(NimModify, ref data);
            }
        }
    }

    private void RemoveTrayIcon()
    {
        if (_hWnd == nint.Zero || !_iconAdded)
            return;

        lock (_notifyLock)
        {
            var data = CreateBaseIconData();
            Shell_NotifyIconW(NimDelete, ref data);
            _iconAdded = false;
        }
    }

    private NotifyIconData CreateBaseIconData() => new()
    {
        CbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
        HWnd = _hWnd,
        UId = 1,
        SzTip = string.Empty,
        SzInfo = string.Empty,
        SzInfoTitle = string.Empty
    };

    private static nint LoadEmbeddedExeIcon()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                uint count = ExtractIconExW(exePath, 0, out nint large, out nint small, 1);
                if (count > 0)
                {
                    if (small != nint.Zero)
                    {
                        if (large != nint.Zero) DestroyIcon(large);
                        return small;
                    }
                    if (large != nint.Zero)
                        return large;
                }
            }
        }
        catch
        {
            // Fallback gracefully
        }

        return nint.Zero;
    }

    private static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : s[..maxLen];

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _coordinator.ConnectionStateChanged -= OnStateChanged;
        _coordinator.BatteryUpdated -= OnBatteryUpdated;
        _coordinator.LowBatteryAlertTriggered -= OnLowBatteryAlert;
        _coordinator.FullBatteryAlertTriggered -= OnFullBatteryAlert;
        _coordinator.RemappingStateChanged -= OnRemappingStateChanged;
        _coordinator.RgbAnimation.PausedStateChanged -= OnRgbPausedChanged;
        _updater.UpdateAvailableDetected -= OnUpdateAvailableDetected;

        RemoveTrayIcon();
        lock (_notifyLock)
        {
            if (_dynamicBatteryIcon != nint.Zero)
            {
                DestroyIcon(_dynamicBatteryIcon);
                _dynamicBatteryIcon = nint.Zero;
            }
            if (_defaultIcon != nint.Zero)
            {
                DestroyIcon(_defaultIcon);
                _defaultIcon = nint.Zero;
            }
        }
    }
}
