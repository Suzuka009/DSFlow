using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public enum NavSection
{
    Dashboard,
    Lighting,
    Triggers,
    TouchpadGyro,
    Emulation,
    Profiles,
    Settings
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private readonly DispatcherTimer _uiTimer;

    public DashboardViewModel Dashboard { get; }
    public LightingViewModel Lighting { get; }
    public TriggersViewModel Triggers { get; }
    public TouchpadGyroViewModel TouchpadGyro { get; }
    public EmulationViewModel Emulation { get; }
    public ProfilesViewModel Profiles { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty] private NavSection _selectedSection = NavSection.Dashboard;
    [ObservableProperty] private object _currentPageViewModel;

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _sidebarControllerTitle = "No Controller";
    [ObservableProperty] private string _sidebarConnectionText = "Disconnected";
    [ObservableProperty] private string _sidebarBatteryText = "—";
    [ObservableProperty] private int _sidebarBatteryPercent;
    [ObservableProperty] private string _sidebarProfileName = "Default (Rainbow Flow)";
    [ObservableProperty] private RgbColor _sidebarRgbColor = RgbColor.PlayStationBlue;

    public MainWindowViewModel(
        IpcClientService ipc,
        DashboardViewModel dashboard,
        LightingViewModel lighting,
        TriggersViewModel triggers,
        TouchpadGyroViewModel touchpadGyro,
        EmulationViewModel emulation,
        ProfilesViewModel profiles,
        SettingsViewModel settings)
    {
        _ipc = ipc;
        Dashboard = dashboard;
        Lighting = lighting;
        Triggers = triggers;
        TouchpadGyro = touchpadGyro;
        Emulation = emulation;
        Profiles = profiles;
        Settings = settings;

        _currentPageViewModel = Dashboard;
        _ipc.FullSnapshotUpdated += () => DispatchSafe(ReloadAllViewModelsFromProfile);

        // 30 FPS IPC telemetry polling while disposable --ui window is open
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
            NavSection.Triggers => Triggers,
            NavSection.TouchpadGyro => TouchpadGyro,
            NavSection.Emulation => Emulation,
            NavSection.Profiles => Profiles,
            NavSection.Settings => Settings,
            _ => Dashboard
        };
        PollTelemetryAndRefresh();
    }

    private void ReloadAllViewModelsFromProfile()
    {
        Dashboard.LoadFromActiveProfile();
        Lighting.LoadFromActiveProfile();
        Triggers.LoadFromActiveProfile();
        TouchpadGyro.LoadFromActiveProfile();
        Emulation.LoadFromActiveProfile();
        Profiles.RefreshList();
        Settings.LoadFromSettings();
        SidebarProfileName = _ipc.ActiveProfile.Name;
    }

    private void PollTelemetryAndRefresh()
    {
        // If the daemon exited (e.g. during self-update restart or Tray -> Exit), exit --ui cleanly too
        if (!_ipc.RefreshTelemetry() && !_ipc.IsConnectedToDaemon)
        {
            if (System.Windows.Application.Current is App app)
                app.TerminateUiProcess();
            return;
        }

        var t = _ipc.Telemetry;
        var conn = t.Connection;
        var input = t.Input;

        IsConnected = conn.IsConnected;
        SidebarControllerTitle = conn.IsConnected ? conn.ControllerName : "No Controller";
        SidebarConnectionText = conn.ConnectionType switch
        {
            ConnectionType.Usb => "USB-C Wired",
            ConnectionType.Bluetooth => "Bluetooth",
            _ => "Searching..."
        };
        SidebarBatteryPercent = conn.IsConnected ? input.BatteryPercent : 0;
        SidebarBatteryText = conn.IsConnected
            ? input.ChargingState == BatteryChargingState.Charging
                ? $"{input.BatteryPercent}% ⚡"
                : $"{input.BatteryPercent}%"
            : "—";
        SidebarProfileName = _ipc.ActiveProfile.Name;
        SidebarRgbColor = t.LiveLightbarColor;

        switch (SelectedSection)
        {
            case NavSection.Dashboard:
                Dashboard.RefreshTelemetry();
                break;
            case NavSection.Lighting:
                Lighting.RefreshLivePreview();
                break;
            case NavSection.TouchpadGyro:
                TouchpadGyro.RefreshTelemetry();
                break;
            case NavSection.Emulation:
                Emulation.RefreshDriverStatus();
                break;
            case NavSection.Settings:
                Settings.RefreshUpdateStatus();
                break;
        }
    }

    private static void DispatchSafe(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
            return;

        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }
}
