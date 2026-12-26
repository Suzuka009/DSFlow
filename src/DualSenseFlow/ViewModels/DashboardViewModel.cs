using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly ControllerCoordinatorService _coordinator;
    private bool _isLoading;

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _controllerName = "No Controller Detected";
    [ObservableProperty] private string _connectionBadge = "Disconnected";
    [ObservableProperty] private string _macAddress = "—";
    [ObservableProperty] private int _batteryPercent;
    [ObservableProperty] private string _batteryStatusText = "—";
    [ObservableProperty] private double _pollingRateHz;
    [ObservableProperty] private long _packetsReceived;
    [ObservableProperty] private long _packetsSent;

    [ObservableProperty] private DualSenseInputState _liveInput = DualSenseInputState.Neutral;
    [ObservableProperty] private RgbColor _liveLightbarColor = RgbColor.PlayStationBlue;
    [ObservableProperty] private byte _playerLedMask = DualSenseConstants.PlayerLedMask1;

    [ObservableProperty] private string _leftStickCoords = "0.00, 0.00";
    [ObservableProperty] private string _rightStickCoords = "0.00, 0.00";
    [ObservableProperty] private double _leftDeadzone = 0.08;
    [ObservableProperty] private double _rightDeadzone = 0.08;
    [ObservableProperty] private string _activeProfileName = "Default (Rainbow Flow)";
    [ObservableProperty] private string _emulationStatusText = "Off";
    [ObservableProperty] private bool _isRgbPaused;
    [ObservableProperty] private string _rgbStatusText = "Rainbow Cycle";

    public DashboardViewModel(ControllerCoordinatorService coordinator)
    {
        _coordinator = coordinator;
        LoadFromActiveProfile();
        RefreshTelemetry();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var p = _coordinator.ActiveProfile;
            ActiveProfileName = p.Name;
            LeftDeadzone = p.Sticks.LeftDeadzone;
            RightDeadzone = p.Sticks.RightDeadzone;
            PlayerLedMask = p.Lighting.ResolvePlayerLedMask();
            IsRgbPaused = _coordinator.RgbAnimation.IsPaused;
            RgbStatusText = FormatRgbStatus(p.Lighting.Mode, IsRgbPaused);
            EmulationStatusText = FormatEmulationStatus();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshTelemetry()
    {
        var conn = _coordinator.HidService.ConnectionInfo;
        IsConnected = conn.IsConnected;
        ControllerName = conn.IsConnected ? conn.ControllerName : "Waiting for DualSense...";
        ConnectionBadge = conn.ConnectionType switch
        {
            ConnectionType.Usb => "USB-C Wired",
            ConnectionType.Bluetooth => "Bluetooth Wireless",
            _ => "Disconnected"
        };
        MacAddress = string.IsNullOrEmpty(conn.MacAddress) ? "—" : conn.MacAddress;

        var input = _coordinator.HidService.LatestInput;
        LiveInput = input;
        LiveLightbarColor = _coordinator.RgbAnimation.CurrentColor;
        PlayerLedMask = _coordinator.ActiveProfile.Lighting.ResolvePlayerLedMask();

        BatteryPercent = conn.IsConnected ? input.BatteryPercent : 0;
        BatteryStatusText = conn.IsConnected
            ? input.ChargingState switch
            {
                BatteryChargingState.Charging => $"{input.BatteryPercent}% • Charging",
                BatteryChargingState.Full => "100% • Fully Charged",
                BatteryChargingState.Discharging => $"{input.BatteryPercent}% • Battery",
                _ => $"{input.BatteryPercent}%"
            }
            : "—";

        PollingRateHz = _coordinator.HidService.PollingRateHz;
        PacketsReceived = _coordinator.HidService.PacketsReceived;
        PacketsSent = _coordinator.HidService.PacketsSent;

        var (lx, ly) = StickMath.ApplyRadialDeadzone(input.LeftStickX, input.LeftStickY, LeftDeadzone);
        var (rx, ry) = StickMath.ApplyRadialDeadzone(input.RightStickX, input.RightStickY, RightDeadzone);
        LeftStickCoords = $"X: {lx:+0.00;-0.00;0.00}   Y: {ly:+0.00;-0.00;0.00}";
        RightStickCoords = $"X: {rx:+0.00;-0.00;0.00}   Y: {ry:+0.00;-0.00;0.00}";

        IsRgbPaused = _coordinator.RgbAnimation.IsPaused;
        RgbStatusText = FormatRgbStatus(_coordinator.ActiveProfile.Lighting.Mode, IsRgbPaused);
        ActiveProfileName = _coordinator.ActiveProfile.Name;
        EmulationStatusText = FormatEmulationStatus();
    }

    partial void OnLeftDeadzoneChanged(double value)
    {
        if (_isLoading) return;
        _coordinator.ActiveProfile.Sticks.LeftDeadzone = Math.Clamp(value, 0.0, 0.5);
        _coordinator.SaveActiveProfile();
    }

    partial void OnRightDeadzoneChanged(double value)
    {
        if (_isLoading) return;
        _coordinator.ActiveProfile.Sticks.RightDeadzone = Math.Clamp(value, 0.0, 0.5);
        _coordinator.SaveActiveProfile();
    }

    [RelayCommand]
    private void ToggleRgbPause()
    {
        IsRgbPaused = _coordinator.ToggleRgbPause();
        RgbStatusText = FormatRgbStatus(_coordinator.ActiveProfile.Lighting.Mode, IsRgbPaused);
    }

    [RelayCommand]
    private void RescanController()
    {
        _coordinator.HidService.TriggerReconnectScan();
    }

    private string FormatEmulationStatus()
    {
        if (!_coordinator.ViGEm.IsDriverInstalled)
            return "ViGEmBus Missing";

        return _coordinator.ViGEm.ActiveMode switch
        {
            VirtualControllerMode.Xbox360 => "Xbox 360 Active",
            VirtualControllerMode.DualShock4 => "DualShock 4 Active",
            _ => _coordinator.ActiveProfile.EmulationMode == VirtualControllerMode.Off
                ? "Disabled"
                : $"{_coordinator.ActiveProfile.EmulationMode} (Standby)"
        };
    }

    private static string FormatRgbStatus(LedMode mode, bool paused) =>
        paused
            ? $"{mode} (Paused)"
            : mode switch
            {
                LedMode.RainbowCycle => "Rainbow Cycle (Live)",
                LedMode.Static => "Static Color",
                LedMode.Breathing => "Breathing Glow",
                LedMode.BatteryIndicator => "Battery Indicator",
                _ => "Lightbar Off"
            };
}
