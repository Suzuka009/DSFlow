using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class EmulationModeCardItem : ObservableObject
{
    public VirtualControllerMode Mode { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Description { get; }
    public string SelectLabel { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonLabel))]
    private bool _isSelected;

    public string ButtonLabel => IsSelected ? "Active" : SelectLabel;

    public EmulationModeCardItem(
        VirtualControllerMode mode,
        string title,
        string subtitle,
        string description,
        string selectLabel)
    {
        Mode = mode;
        Title = title;
        Subtitle = subtitle;
        Description = description;
        SelectLabel = selectLabel;
    }
}

public sealed partial class EmulationViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private bool _isLoading;

    public ObservableCollection<EmulationModeCardItem> ModeCards { get; }

    [ObservableProperty] private bool _isViGEmInstalled;
    [ObservableProperty] private string _driverStatusMessage = string.Empty;
    [ObservableProperty] private VirtualControllerMode _selectedMode = VirtualControllerMode.Xbox360;
    [ObservableProperty] private string _activeTargetText = "Off";
    [ObservableProperty] private bool _forwardEmulatedRumble = true;

    public EmulationViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        ModeCards =
        [
            new(VirtualControllerMode.Off,
                "Off",
                "Native DualSense Only",
                "No virtual controller attached. Ideal for titles with built-in native DualSense support.",
                "Select Off"),
            new(VirtualControllerMode.Xbox360,
                "Xbox 360",
                "XInput Compatibility",
                "Universal compatibility across PC games, Xbox Game Pass, and older titles over USB & Bluetooth.",
                "Select Xbox 360"),
            new(VirtualControllerMode.DualShock4,
                "DualShock 4",
                "PlayStation Prompts",
                "Displays PlayStation button icons in supported PC games while preserving touchpad click & rumble.",
                "Select DualShock 4")
        ];

        LoadFromActiveProfile();
        RefreshDriverStatus();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            SelectedMode = _ipc.ActiveProfile.EmulationMode;
            ForwardEmulatedRumble = _ipc.ActiveProfile.Haptics.ForwardEmulatedRumble;
            SyncCardSelectionStates(SelectedMode);
            RefreshDriverStatus();
        }
        finally
        {
            _isLoading = false;
        }
    }

    partial void OnSelectedModeChanged(VirtualControllerMode value)
    {
        SyncCardSelectionStates(value);
    }

    private void SyncCardSelectionStates(VirtualControllerMode activeMode)
    {
        foreach (var card in ModeCards)
        {
            card.IsSelected = card.Mode == activeMode;
        }
    }

    public void RefreshDriverStatus()
    {
        var t = _ipc.Telemetry;
        IsViGEmInstalled = t.ViGEmDriverInstalled;
        DriverStatusMessage = t.ViGEmDriverMessage;

        var profileMode = _ipc.ActiveProfile.EmulationMode;
        if (SelectedMode != profileMode)
        {
            SelectedMode = profileMode;
        }
        SyncCardSelectionStates(SelectedMode);

        ActiveTargetText = t.ViGEmActiveMode switch
        {
            VirtualControllerMode.Xbox360 => "Virtual Xbox 360 Controller Active",
            VirtualControllerMode.DualShock4 => "Virtual DualShock 4 Controller Active",
            _ => SelectedMode == VirtualControllerMode.Off
                ? "Emulation Disabled (Native DualSense Only)"
                : IsViGEmInstalled
                    ? $"Standby ({SelectedMode}) — Connect DualSense to attach virtual pad"
                    : "Waiting for ViGEmBus Driver Installation"
        };
    }

    [RelayCommand]
    private void SelectEmulationMode(VirtualControllerMode mode)
    {
        SelectedMode = mode;
        SyncCardSelectionStates(mode);
        _ipc.ActiveProfile.EmulationMode = mode;
        _ipc.PushActiveProfile();
        RefreshDriverStatus();
    }

    partial void OnForwardEmulatedRumbleChanged(bool value)
    {
        if (_isLoading) return;
        _ipc.ActiveProfile.Haptics.ForwardEmulatedRumble = value;
        _ipc.PushActiveProfile();
    }

    [RelayCommand]
    private void RetryDriverDetection()
    {
        _ipc.RetryViGEmDetection();
        RefreshDriverStatus();
    }

    [RelayCommand]
    private void OpenViGEmDownloadPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = ViGEmService.ViGEmBusDownloadUrl,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }
}
