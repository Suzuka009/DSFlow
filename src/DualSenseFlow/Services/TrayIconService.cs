using System.Drawing;
using System.IO;
using System.Windows;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using WinForms = System.Windows.Forms;

namespace DualSenseFlow.Services;

/// <summary>
/// Native Windows System Tray integration with zero-flash hidden startup support,
/// sleek dark-themed context menu, live battery status, Pause/Resume RGB toggle,
/// Quick Switch Profile, Quick LED Color presets, and low-battery Windows notifications.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly ControllerCoordinatorService _coordinator;
    private readonly Action _openDashboardAction;
    private readonly Action _exitApplicationAction;

    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ContextMenuStrip? _contextMenu;
    private WinForms.ToolStripMenuItem? _statusHeaderItem;
    private WinForms.ToolStripMenuItem? _rgbToggleItem;
    private WinForms.ToolStripMenuItem? _profilesMenu;
    private WinForms.ToolStripMenuItem? _ledPresetsMenu;
    private Icon? _appIcon;
    private bool _disposed;

    public TrayIconService(
        ControllerCoordinatorService coordinator,
        Action openDashboardAction,
        Action exitApplicationAction)
    {
        _coordinator = coordinator;
        _openDashboardAction = openDashboardAction;
        _exitApplicationAction = exitApplicationAction;
    }

    public void Initialize()
    {
        if (_notifyIcon is not null)
            return;

        _appIcon = LoadAppIcon();
        _contextMenu = BuildContextMenu();

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _appIcon,
            Text = "DualSenseFlow — Rainbow RGB Ready",
            Visible = true,
            ContextMenuStrip = _contextMenu
        };

        _notifyIcon.DoubleClick += (_, _) => _openDashboardAction();

        _coordinator.ConnectionStateChanged += _ => UpdateTooltipSafe();
        _coordinator.BatteryUpdated += (_, _) => UpdateTooltipSafe();
        _coordinator.LowBatteryAlertTriggered += OnLowBatteryAlert;
        _coordinator.RgbAnimation.PausedStateChanged += _ => UpdateTooltipSafe();

        UpdateTooltipSafe();
    }

    private WinForms.ContextMenuStrip BuildContextMenu()
    {
        var menu = new WinForms.ContextMenuStrip
        {
            Renderer = new DarkTrayMenuRenderer(),
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Regular)
        };

        _statusHeaderItem = new WinForms.ToolStripMenuItem("No Controller Connected")
        {
            Enabled = false,
            ForeColor = Color.FromArgb(170, 180, 200)
        };

        _rgbToggleItem = new WinForms.ToolStripMenuItem("Pause RGB Cycling", null, (_, _) =>
        {
            _coordinator.ToggleRgbPause();
        });

        _profilesMenu = new WinForms.ToolStripMenuItem("Switch Profile");
        _ledPresetsMenu = BuildQuickLedPresetsMenu();

        var openItem = new WinForms.ToolStripMenuItem("Open Dashboard", null, (_, _) => _openDashboardAction())
        {
            Font = new Font("Segoe UI", 9.5f, System.Drawing.FontStyle.Bold)
        };

        var exitItem = new WinForms.ToolStripMenuItem("Exit DualSenseFlow", null, (_, _) => _exitApplicationAction());

        menu.Items.Add(_statusHeaderItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_rgbToggleItem);
        menu.Items.Add(_profilesMenu);
        menu.Items.Add(_ledPresetsMenu);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(openItem);
        menu.Items.Add(exitItem);

        menu.Opening += (_, _) => RefreshDynamicMenuItems();
        return menu;
    }

    private WinForms.ToolStripMenuItem BuildQuickLedPresetsMenu()
    {
        var presetsMenu = new WinForms.ToolStripMenuItem("Quick LED Presets");

        void AddPreset(string title, LedMode mode, RgbColor? color = null)
        {
            var item = new WinForms.ToolStripMenuItem(title, null, (_, _) =>
            {
                _coordinator.ApplyQuickLedPreset(mode, color);
            });
            presetsMenu.DropDownItems.Add(item);
        }

        AddPreset("Rainbow Cycle (Default)", LedMode.RainbowCycle);
        presetsMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
        AddPreset("PlayStation Blue", LedMode.Static, RgbColor.PlayStationBlue);
        AddPreset("Cyber Magenta", LedMode.Static, RgbColor.CyberMagenta);
        AddPreset("Emerald Green", LedMode.Static, RgbColor.Emerald);
        AddPreset("Sunset Amber", LedMode.Static, RgbColor.SunsetAmber);
        AddPreset("Crimson Red", LedMode.Static, RgbColor.CrimsonRed);
        AddPreset("Pure White", LedMode.Static, RgbColor.PureWhite);
        presetsMenu.DropDownItems.Add(new WinForms.ToolStripSeparator());
        AddPreset("Breathing Glow", LedMode.Breathing);
        AddPreset("Battery-Level Indicator", LedMode.BatteryIndicator);
        AddPreset("Lightbar Off", LedMode.Off);

        return presetsMenu;
    }

    private void RefreshDynamicMenuItems()
    {
        if (_statusHeaderItem is not null)
        {
            var conn = _coordinator.HidService.ConnectionInfo;
            if (conn.IsConnected)
            {
                string transport = conn.ConnectionType == ConnectionType.Bluetooth ? "BT" : "USB";
                var input = _coordinator.HidService.LatestInput;
                string charge = input.ChargingState switch
                {
                    BatteryChargingState.Charging => "Charging",
                    BatteryChargingState.Full => "Full",
                    BatteryChargingState.Discharging => "Battery",
                    _ => "Connected"
                };
                _statusHeaderItem.Text = $"{conn.ControllerName} ({transport}) • {input.BatteryPercent}% ({charge})";
            }
            else
            {
                _statusHeaderItem.Text = "DualSense • Disconnected";
            }
        }

        if (_rgbToggleItem is not null)
        {
            bool paused = _coordinator.RgbAnimation.IsPaused;
            var mode = _coordinator.ActiveProfile.Lighting.Mode;
            _rgbToggleItem.Text = paused ? "Resume RGB Cycling" : "Pause RGB Cycling";
            _rgbToggleItem.Checked = !paused && mode == LedMode.RainbowCycle;
        }

        if (_profilesMenu is not null)
        {
            _profilesMenu.DropDownItems.Clear();
            string activeId = _coordinator.ActiveProfile.Id;
            foreach (var profile in _coordinator.ProfileStorage.Profiles)
            {
                string id = profile.Id;
                var item = new WinForms.ToolStripMenuItem(profile.Name, null, (_, _) =>
                {
                    _coordinator.SwitchProfile(id);
                })
                {
                    Checked = id == activeId
                };
                _profilesMenu.DropDownItems.Add(item);
            }
        }
    }

    private void UpdateTooltipSafe()
    {
        if (_notifyIcon is null || _disposed)
            return;

        string text;
        var conn = _coordinator.HidService.ConnectionInfo;
        if (conn.IsConnected)
        {
            string transport = conn.ConnectionType == ConnectionType.Bluetooth ? "BT" : "USB";
            var input = _coordinator.HidService.LatestInput;
            string rgbState = _coordinator.RgbAnimation.IsPaused ? "RGB Paused" : "RGB Active";
            text = $"DualSenseFlow • {conn.ControllerName} ({transport}) {input.BatteryPercent}% • {rgbState}";
        }
        else
        {
            text = "DualSenseFlow • Waiting for DualSense";
        }

        // WinForms NotifyIcon.Text limit is 63 chars on older shells; keep cleanly under 63
        if (text.Length > 63)
            text = text[..63];

        try
        {
            _notifyIcon.Text = text;
        }
        catch
        {
            // Ignore cross-thread shutdown races
        }
    }

    private void OnLowBatteryAlert(int batteryPercent)
    {
        ShowBalloon(
            "DualSense Low Battery",
            $"Your controller battery is at {batteryPercent}%. Connect via USB to recharge.",
            WinForms.ToolTipIcon.Warning);
    }

    public void ShowBalloon(string title, string message, WinForms.ToolTipIcon icon = WinForms.ToolTipIcon.Info)
    {
        if (_notifyIcon is null || _disposed)
            return;

        try
        {
            _notifyIcon.ShowBalloonTip(4500, title, message, icon);
        }
        catch
        {
            // Ignore notification failures
        }
    }

    private static Icon LoadAppIcon()
    {
        foreach (string resourcePath in new[] { "Assets/DualSenseFlowTray.ico", "Assets/DualSenseFlow.ico" })
        {
            try
            {
                var uri = new Uri($"pack://application:,,,/{resourcePath}", UriKind.Absolute);
                var streamInfo = System.Windows.Application.GetResourceStream(uri);
                if (streamInfo?.Stream is not null)
                {
                    using var stream = streamInfo.Stream;
                    return new Icon(stream);
                }
            }
            catch
            {
                // Try next resource path
            }
        }

        try
        {
            string diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", "DualSenseFlowTray.ico");
            if (File.Exists(diskPath))
                return new Icon(diskPath);
        }
        catch { /* ignore */ }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _coordinator.LowBatteryAlertTriggered -= OnLowBatteryAlert;

        if (_notifyIcon is not null)
        {
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch { /* ignore */ }
            _notifyIcon = null;
        }

        _contextMenu?.Dispose();
        _contextMenu = null;
        _appIcon?.Dispose();
        _appIcon = null;
    }

    /// <summary>
    /// Dark minimalist Windows 11 Fluent renderer for the System Tray context menu.
    /// </summary>
    private sealed class DarkTrayMenuRenderer : WinForms.ToolStripProfessionalRenderer
    {
        public DarkTrayMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(WinForms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled
                ? Color.FromArgb(240, 244, 252)
                : Color.FromArgb(148, 158, 178);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(WinForms.ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.FromArgb(190, 200, 220);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(WinForms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Color.FromArgb(46, 52, 68));
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        private sealed class DarkColorTable : WinForms.ProfessionalColorTable
        {
            private static readonly Color Bg = Color.FromArgb(24, 26, 36);
            private static readonly Color Border = Color.FromArgb(52, 58, 76);
            private static readonly Color Hover = Color.FromArgb(46, 56, 86);

            public override Color ToolStripDropDownBackground => Bg;
            public override Color MenuBorder => Border;
            public override Color MenuItemBorder => Hover;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
            public override Color ImageMarginGradientBegin => Bg;
            public override Color ImageMarginGradientMiddle => Bg;
            public override Color ImageMarginGradientEnd => Bg;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => Border;
        }
    }
}
