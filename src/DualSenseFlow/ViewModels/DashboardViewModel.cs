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
    private readonly IpcClientService _ipc;
    private bool _isLoading;

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private string _controllerName = "No Controller Detected";
    [ObservableProperty] private ControllerHardwareType _hardwareType = ControllerHardwareType.DualSense;
    [ObservableProperty] private SwitchControllerColors? _switchColors;
    [ObservableProperty] private int _assignedPlayerSlot = 1;
    [ObservableProperty] private string _visualizerHeading = "Live Controller Input Visualizer";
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
    [ObservableProperty] private bool _canSplitJoyConPair;
    [ObservableProperty] private bool _canCombineJoyCons;

    public DashboardViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        LoadFromActiveProfile();
        RefreshTelemetry();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var p = _ipc.ActiveProfile;
            ActiveProfileName = p.Name;
            LeftDeadzone = p.Sticks.LeftDeadzone;
            RightDeadzone = p.Sticks.RightDeadzone;
            PlayerLedMask = p.Lighting.ResolvePlayerLedMask();
            IsRgbPaused = _ipc.Telemetry.IsRgbPaused;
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
        var t = _ipc.Telemetry;
        var conn = t.Connection;
        var activeSlot = t.Players?.FirstOrDefault(p => p.SlotNumber == t.SelectedPlayerSlot && p.IsConnected)
                         ?? t.Players?.FirstOrDefault(p => p.IsConnected);

        IsConnected = conn.IsConnected;
        HardwareType = conn.IsConnected && conn.HardwareType != ControllerHardwareType.None
            ? conn.HardwareType
            : ControllerHardwareType.DualSense;
        SwitchColors = activeSlot?.SwitchColors;
        AssignedPlayerSlot = conn.AssignedPlayerSlot > 0 ? conn.AssignedPlayerSlot : 1;
        CanSplitJoyConPair = t.CanSplitJoyConPair;
        CanCombineJoyCons = t.CanCombineJoyCons;

        ControllerName = conn.IsConnected
            ? $"Player {AssignedPlayerSlot} • {conn.ControllerName}"
            : "Waiting for Controller...";
        VisualizerHeading = conn.IsConnected
            ? $"Live {conn.ControllerName} Visualizer (Player {AssignedPlayerSlot})"
            : "Live Controller Input Visualizer";

        ConnectionBadge = conn.ConnectionType switch
        {
            ConnectionType.Usb => "USB Wired",
            ConnectionType.Bluetooth => "Bluetooth Wireless",
            _ => "Disconnected"
        };
        MacAddress = string.IsNullOrEmpty(conn.MacAddress) ? "—" : conn.MacAddress;

        // Strictly read input & battery from the currently selected player slot
        var input = activeSlot?.Input ?? t.Input;
        LiveInput = input;
        LiveLightbarColor = t.LiveLightbarColor;
        PlayerLedMask = _ipc.ActiveProfile.Lighting.ResolvePlayerLedMask();

        int bat = activeSlot is not null ? activeSlot.BatteryPercent : input.BatteryPercent;
        var chg = activeSlot is not null ? activeSlot.ChargingState : input.ChargingState;
        BatteryPercent = conn.IsConnected ? bat : 0;
        BatteryStatusText = conn.IsConnected
            ? chg switch
            {
                BatteryChargingState.Charging => $"{bat}% • Charging",
                BatteryChargingState.Full => "100% • Fully Charged",
                BatteryChargingState.Discharging => $"{bat}% • Battery",
                _ => $"{bat}%"
            }
            : "—";

        PollingRateHz = activeSlot?.PollingRateHz ?? t.PollingRateHz;
        PacketsReceived = activeSlot?.PacketsReceived ?? t.PacketsReceived;
        PacketsSent = t.PacketsSent;

        var (lx, ly) = StickMath.ApplyRadialDeadzone(input.LeftStickX, input.LeftStickY, LeftDeadzone);
        var (rx, ry) = StickMath.ApplyRadialDeadzone(input.RightStickX, input.RightStickY, RightDeadzone);
        LeftStickCoords = $"X: {lx:+0.00;-0.00;0.00}   Y: {ly:+0.00;-0.00;0.00}";
        RightStickCoords = $"X: {rx:+0.00;-0.00;0.00}   Y: {ry:+0.00;-0.00;0.00}";

        IsRgbPaused = t.IsRgbPaused;
        RgbStatusText = FormatRgbStatus(_ipc.ActiveProfile.Lighting.Mode, IsRgbPaused);
        ActiveProfileName = _ipc.ActiveProfile.Name;
        EmulationStatusText = FormatEmulationStatus();
    }

    partial void OnLeftDeadzoneChanged(double value)
    {
        if (_isLoading) return;
        _ipc.ActiveProfile.Sticks.LeftDeadzone = Math.Clamp(value, 0.0, 0.5);
        _ipc.PushActiveProfile();
    }

    partial void OnRightDeadzoneChanged(double value)
    {
        if (_isLoading) return;
        _ipc.ActiveProfile.Sticks.RightDeadzone = Math.Clamp(value, 0.0, 0.5);
        _ipc.PushActiveProfile();
    }

    [RelayCommand]
    private void ToggleRgbPause()
    {
        IsRgbPaused = _ipc.ToggleRgbPause();
        RgbStatusText = FormatRgbStatus(_ipc.ActiveProfile.Lighting.Mode, IsRgbPaused);
    }

    [RelayCommand]
    private void RescanController()
    {
        _ipc.TriggerRescan();
    }

    [RelayCommand]
    private void SplitJoyConPair()
    {
        var pairSlot = _ipc.Telemetry.Players?.FirstOrDefault(p => p.IsCombinedJoyConPair);
        if (pairSlot is not null)
        {
            _ipc.SplitJoyConPair(pairSlot.SlotNumber);
            RefreshTelemetry();
        }
    }

    [RelayCommand]
    private void CombineJoyConPair()
    {
        _ipc.CombineJoyConPair();
        RefreshTelemetry();
    }

    private string FormatEmulationStatus()
    {
        var t = _ipc.Telemetry;
        if (!t.Connection.IsConnected)
            return "Off (Disconnected)";

        if (!t.ViGEmDriverInstalled)
            return "ViGEmBus Missing";

        var desc = ControllerCatalog.GetDescriptor(t.ActiveEmulationTarget);
        return t.ActiveEmulationTarget == EmulationTargetMode.Off
            ? "Off (Native Only)"
            : $"{desc.ShortBadge} • {desc.DisplayName}";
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
