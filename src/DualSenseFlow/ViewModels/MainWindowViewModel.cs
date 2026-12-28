using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Packs;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public enum NavSection
{
    Dashboard,
    Lighting,
    SwitchColors,
    Triggers,
    TouchpadGyro,
    Remapper,
    Emulation,
    Profiles,
    Settings
}

public sealed partial class PlayerSlotTabItem : ObservableObject
{
    public int SlotNumber { get; }
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _label = "P1";
    [ObservableProperty] private string _tooltipText = "Empty Player Slot";

    public PlayerSlotTabItem(int slotNumber)
    {
        SlotNumber = slotNumber;
        Label = $"P{slotNumber}";
    }
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private readonly DispatcherTimer _uiTimer;

    public DashboardViewModel Dashboard { get; }
    public LightingViewModel Lighting { get; }
    public SwitchColorsViewModel SwitchColors { get; }
    public TriggersViewModel Triggers { get; }
    public TouchpadGyroViewModel TouchpadGyro { get; }
    public RemapperViewModel Remapper { get; }
    public EmulationViewModel Emulation { get; }
    public ProfilesViewModel Profiles { get; }
    public SettingsViewModel Settings { get; }

    public ObservableCollection<PlayerSlotTabItem> PlayerSlots { get; } =
    [
        new(1), new(2), new(3), new(4)
    ];

    [ObservableProperty] private NavSection _selectedSection = NavSection.Dashboard;
    [ObservableProperty] private object _currentPageViewModel;

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _sidebarControllerTitle = "No Controller";
    [ObservableProperty] private string _sidebarConnectionText = "Disconnected";
    [ObservableProperty] private string _sidebarBatteryText = "—";
    [ObservableProperty] private int _sidebarBatteryPercent;
    [ObservableProperty] private string _sidebarProfileName = "Default (Rainbow Flow)";
    [ObservableProperty] private RgbColor _sidebarRgbColor = RgbColor.PlayStationBlue;
    [ObservableProperty] private bool _showPlayerSlotBar;

    // Context-aware HARDWARE sidebar visibility & adaptive labels
    [ObservableProperty] private bool _showLightingTab = true;
    [ObservableProperty] private bool _showSwitchColorsTab;
    [ObservableProperty] private bool _showTriggersTab = true;
    [ObservableProperty] private string _triggersTabTitle = "Triggers & Haptics";
    [ObservableProperty] private string _motionTabTitle = "Touchpad & Gyro";

    // On-Demand Controller Pack popup
    [ObservableProperty] private bool _showPackPopup;
    [ObservableProperty] private string _packPopupId = string.Empty;
    [ObservableProperty] private string _packPopupTitle = string.Empty;
    [ObservableProperty] private string _packPopupDescription = string.Empty;
    [ObservableProperty] private string _packPopupSize = string.Empty;
    [ObservableProperty] private bool _isDownloadingPopupPack;
    [ObservableProperty] private double _packPopupProgress;
    [ObservableProperty] private string _packPopupStatus = string.Empty;

    public MainWindowViewModel(
        IpcClientService ipc,
        DashboardViewModel dashboard,
        LightingViewModel lighting,
        SwitchColorsViewModel switchColors,
        TriggersViewModel triggers,
        TouchpadGyroViewModel touchpadGyro,
        RemapperViewModel remapper,
        EmulationViewModel emulation,
        ProfilesViewModel profiles,
        SettingsViewModel settings)
    {
        _ipc = ipc;
        Dashboard = dashboard;
        Lighting = lighting;
        SwitchColors = switchColors;
        Triggers = triggers;
        TouchpadGyro = touchpadGyro;
        Remapper = remapper;
        Emulation = emulation;
        Profiles = profiles;
        Settings = settings;

        _currentPageViewModel = Dashboard;
        _ipc.FullSnapshotUpdated += () => DispatchSafe(ReloadAllViewModelsFromProfile);

        // 30 FPS IPC telemetry polling while disposable --ui window is visible
        _uiTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _uiTimer.Tick += (_, _) => PollTelemetryAndRefresh();
    }

    public void SetUiActive(bool isVisible)
    {
        if (isVisible)
        {
            ReloadAllViewModelsFromProfile();
            PollTelemetryAndRefresh();
            if (!_uiTimer.IsEnabled)
                _uiTimer.Start();
        }
        else
        {
            if (_uiTimer.IsEnabled)
                _uiTimer.Stop();
        }
    }

    [RelayCommand]
    private void Navigate(NavSection section)
    {
        SelectedSection = section;
        CurrentPageViewModel = section switch
        {
            NavSection.Dashboard => Dashboard,
            NavSection.Lighting => Lighting,
            NavSection.SwitchColors => SwitchColors,
            NavSection.Triggers => Triggers,
            NavSection.TouchpadGyro => TouchpadGyro,
            NavSection.Remapper => Remapper,
            NavSection.Emulation => Emulation,
            NavSection.Profiles => Profiles,
            NavSection.Settings => Settings,
            _ => Dashboard
        };
        PollTelemetryAndRefresh();
    }

    [RelayCommand]
    private void SelectPlayerSlot(int slotNumber)
    {
        _ipc.SelectPlayerSlot(slotNumber);
        PollTelemetryAndRefresh();
    }

    [RelayCommand]
    private void DownloadPopupPack()
    {
        if (string.IsNullOrWhiteSpace(PackPopupId) || IsDownloadingPopupPack) return;
        IsDownloadingPopupPack = true;
        PackPopupProgress = 10;
        PackPopupStatus = "Starting download...";
        _ipc.DownloadPack(PackPopupId);
    }

    [RelayCommand]
    private void DismissPackPopup()
    {
        if (!string.IsNullOrWhiteSpace(PackPopupId))
            _ipc.DismissPackPrompt(PackPopupId);
        ShowPackPopup = false;
        IsDownloadingPopupPack = false;
    }

    private void ReloadAllViewModelsFromProfile()
    {
        Dashboard.LoadFromActiveProfile();
        Lighting.LoadFromActiveProfile();
        Triggers.LoadFromActiveProfile();
        TouchpadGyro.LoadFromActiveProfile();
        Remapper.LoadFromActiveProfile();
        Emulation.LoadFromActiveProfile();
        Profiles.RefreshList();
        Settings.LoadFromSettings();
        SidebarProfileName = _ipc.ActiveProfile.Name;
    }

    private void PollTelemetryAndRefresh()
    {
        if (!_ipc.RefreshTelemetry() && !_ipc.IsConnectedToDaemon)
        {
            if (Application.Current is App app)
                app.TerminateUiProcess();
            return;
        }

        var t = _ipc.Telemetry;
        var conn = t.Connection;
        var activeSlot = t.Players?.FirstOrDefault(p => p.SlotNumber == t.SelectedPlayerSlot && p.IsConnected)
                         ?? t.Players?.FirstOrDefault(p => p.IsConnected);
        var input = activeSlot?.Input ?? t.Input;

        IsConnected = conn.IsConnected;
        SidebarControllerTitle = conn.IsConnected
            ? (conn.AssignedPlayerSlot > 0 ? $"P{conn.AssignedPlayerSlot} • {conn.ControllerName}" : conn.ControllerName)
            : "No Controller";
        SidebarConnectionText = conn.ConnectionType switch
        {
            ConnectionType.Usb => "USB Wired",
            ConnectionType.Bluetooth => "Bluetooth",
            _ => "Searching..."
        };
        int bat = activeSlot is not null ? activeSlot.BatteryPercent : input.BatteryPercent;
        var chg = activeSlot is not null ? activeSlot.ChargingState : input.ChargingState;
        SidebarBatteryPercent = conn.IsConnected ? bat : 0;
        SidebarBatteryText = conn.IsConnected
            ? chg == BatteryChargingState.Charging
                ? $"{bat}% ⚡"
                : $"{bat}%"
            : "—";
        SidebarProfileName = _ipc.ActiveProfile.Name;
        SidebarRgbColor = t.LiveLightbarColor;

        UpdatePlayerSlotStrip(t.Players, t.SelectedPlayerSlot);
        UpdateContextAwareSidebar(conn);
        UpdatePackPopupState(t.PendingPackPromptId, t.Packs);

        switch (SelectedSection)
        {
            case NavSection.Dashboard:
                Dashboard.RefreshTelemetry();
                break;
            case NavSection.Lighting:
                Lighting.RefreshLivePreview();
                break;
            case NavSection.SwitchColors:
                SwitchColors.RefreshFromTelemetry();
                break;
            case NavSection.TouchpadGyro:
                TouchpadGyro.RefreshTelemetry();
                break;
            case NavSection.Remapper:
                Remapper.RefreshTelemetry();
                break;
            case NavSection.Emulation:
                Emulation.RefreshDriverStatus();
                break;
            case NavSection.Settings:
                Settings.RefreshUpdateStatus();
                break;
        }
    }

    private void UpdatePlayerSlotStrip(List<DualSenseFlow.Core.Ipc.PlayerSlotSnapshotDto>? players, int selectedSlot)
    {
        if (players is null || players.Count == 0)
        {
            ShowPlayerSlotBar = false;
            return;
        }

        int connectedCount = players.Count(p => p.IsConnected);
        ShowPlayerSlotBar = connectedCount >= 1;

        foreach (var tab in PlayerSlots)
        {
            var match = players.FirstOrDefault(p => p.SlotNumber == tab.SlotNumber);
            tab.IsConnected = match?.IsConnected == true;
            tab.IsSelected = tab.SlotNumber == selectedSlot;
            tab.TooltipText = match?.IsConnected == true
                ? $"Player {tab.SlotNumber}: {match.ControllerName} ({ControllerCatalog.GetDescriptor(match.EmulationTarget).DisplayName})"
                : $"Player {tab.SlotNumber}: Empty Slot";
        }
    }

    private void UpdateContextAwareSidebar(DualSenseFlow.Core.Ipc.ConnectionSnapshotDto conn)
    {
        if (!conn.IsConnected || conn.HardwareType == ControllerHardwareType.None)
        {
            // Default view when idle/disconnected: show DualSense standard controls
            ShowLightingTab = true;
            ShowSwitchColorsTab = false;
            ShowTriggersTab = true;
            TriggersTabTitle = "Triggers & Haptics";
            MotionTabTitle = "Touchpad & Gyro";
            return;
        }

        var caps = ControllerCatalog.ForHardware(conn.HardwareType);
        ShowLightingTab = caps.HasLightbar || (caps.HasPlayerLeds && !caps.HasSwitchSpiColors);
        ShowSwitchColorsTab = caps.HasSwitchSpiColors;
        ShowTriggersTab = caps.HasAdaptiveTriggers || caps.HasRumble || caps.HasHdRumble || caps.HasImpulseTriggers;

        TriggersTabTitle = caps.HasAdaptiveTriggers
            ? (caps.HasBackButtons ? "Triggers & Edge" : "Triggers & Haptics")
            : caps.HasHdRumble
                ? "HD Rumble"
                : caps.HasImpulseTriggers
                    ? "Rumble & Impulse"
                    : "Haptics & Rumble";

        MotionTabTitle = caps.HasTouchpad && caps.HasGyro
            ? "Touchpad & Gyro"
            : caps.HasGyro
                ? "Gyro & Sticks"
                : "Stick Diagnostics";

        // If user is on a tab that no longer applies to the connected hardware, return cleanly to Dashboard
        if ((SelectedSection == NavSection.Lighting && !ShowLightingTab) ||
            (SelectedSection == NavSection.SwitchColors && !ShowSwitchColorsTab) ||
            (SelectedSection == NavSection.Triggers && !ShowTriggersTab))
        {
            Navigate(NavSection.Dashboard);
        }
    }

    private void UpdatePackPopupState(string? pendingPackId, List<ControllerPackStatusDto>? packs)
    {
        if (string.IsNullOrWhiteSpace(pendingPackId))
        {
            // Controller unplugged, or the download finished: nothing left to offer
            IsDownloadingPopupPack = false;
            ShowPackPopup = false;
            return;
        }

        var pack = packs?.FirstOrDefault(p => p.Id == pendingPackId);
        if (pack is null) return;

        PackPopupId = pack.Id;
        PackPopupTitle = $"Download {pack.Name}?";
        PackPopupDescription = pack.Description;
        PackPopupSize = pack.SizeLabel;
        IsDownloadingPopupPack = pack.IsDownloading;
        PackPopupProgress = pack.DownloadProgressPercent;
        PackPopupStatus = pack.StatusMessage;
        ShowPackPopup = !pack.IsInstalled || pack.IsDownloading;
    }

    private static void DispatchSafe(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
            return;

        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }
}
