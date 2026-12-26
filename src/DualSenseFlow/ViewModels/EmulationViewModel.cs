using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

/// <summary>
/// Reactive card model for each Emulation target mode (Off / Xbox 360 / DualShock 4).
/// Sharing one DataTemplate guarantees ONLY the active mode card displays highlighted state.
/// </summary>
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
    private readonly ControllerCoordinatorService _coordinator;
    private bool _isLoading;

    public ObservableCollection<EmulationModeCardItem> ModeCards { get; }

    [ObservableProperty] private bool _isViGEmInstalled;
    [ObservableProperty] private string _driverStatusMessage = string.Empty;
    [ObservableProperty] private VirtualControllerMode _selectedMode = VirtualControllerMode.Xbox360;
    [ObservableProperty] private string _activeTargetText = "Off";
    [ObservableProperty] private bool _forwardEmulatedRumble = true;

    public EmulationViewModel(ControllerCoordinatorService coordinator)
    {
        _coordinator = coordinator;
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

        _coordinator.ViGEm.StatusChanged += OnViGEmStatusChanged;
        LoadFromActiveProfile();
        RefreshDriverStatus();
    }

    private void OnViGEmStatusChanged()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.HasShutdownStarted && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(RefreshDriverStatus);
            return;
        }
        RefreshDriverStatus();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            SelectedMode = _coordinator.ActiveProfile.EmulationMode;
            ForwardEmulatedRumble = _coordinator.ActiveProfile.Haptics.ForwardEmulatedRumble;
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
        IsViGEmInstalled = _coordinator.ViGEm.IsDriverInstalled;
        DriverStatusMessage = _coordinator.ViGEm.DriverStatusMessage;

        var profileMode = _coordinator.ActiveProfile.EmulationMode;
        if (SelectedMode != profileMode)
        {
            SelectedMode = profileMode;
        }
        SyncCardSelectionStates(SelectedMode);

        ActiveTargetText = _coordinator.ViGEm.ActiveMode switch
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
        _coordinator.SetEmulationMode(mode, persist: true);
        RefreshDriverStatus();
    }

    partial void OnForwardEmulatedRumbleChanged(bool value)
    {
        if (_isLoading) return;
        _coordinator.ActiveProfile.Haptics.ForwardEmulatedRumble = value;
        _coordinator.SaveActiveProfile();
    }

    [RelayCommand]
    private void RetryDriverDetection()
    {
        _coordinator.ViGEm.RetryDriverDetection();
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
