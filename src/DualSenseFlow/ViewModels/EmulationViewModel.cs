using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Drivers;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Ipc;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Packs;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public enum RowContextualActionKind
{
    None = 0,
    InstallDriver = 1,
    InstallPack = 2
}

public sealed partial class PlayerEmulationRowItem : ObservableObject
{
    private readonly Action<int, EmulationTargetMode> _onTargetChanged;
    private bool _syncing;

    public int SlotNumber { get; }
    public string SlotBadge => $"P{SlotNumber}";
    public string DropHintText => $"Drop here to reorder (P{SlotNumber})";

    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private bool _isCombinedJoyConPair;
    [ObservableProperty] private string _controllerName = "Empty Slot — Connect any controller";
    [ObservableProperty] private string _subtitleLine = "Standby • Drag another slot here to reassign";
    [ObservableProperty] private EmulationTargetMode _selectedTarget = EmulationTargetMode.Off;
    [ObservableProperty] private bool _isDropTarget;

    // Smart Per-Row Contextual Action (Missing ViGEmBus driver OR Missing Brand Controller Pack)
    [ObservableProperty] private bool _hasContextualIssue;
    [ObservableProperty] private string _issueBadgeText = string.Empty;
    [ObservableProperty] private string _actionButtonText = string.Empty;
    public RowContextualActionKind ActionKind { get; private set; } = RowContextualActionKind.None;
    public string ActionTargetId { get; private set; } = string.Empty;

    public IReadOnlyList<EmulationTargetDescriptor> AllTargets { get; } = ControllerCatalog.AllEmulationTargets;

    public EmulationTargetDescriptor SelectedDescriptor
    {
        get => ControllerCatalog.GetDescriptor(SelectedTarget);
        set
        {
            if (value is null || SelectedTarget == value.Mode) return;
            SelectedTarget = value.Mode;
            if (!_syncing)
                _onTargetChanged(SlotNumber, value.Mode);
        }
    }

    public PlayerEmulationRowItem(int slotNumber, Action<int, EmulationTargetMode> onTargetChanged)
    {
        SlotNumber = slotNumber;
        _onTargetChanged = onTargetChanged;
    }

    public void UpdateFromSnapshot(
        PlayerSlotSnapshotDto dto,
        bool vigemInstalled,
        IReadOnlyList<ControllerPackStatusDto>? packs)
    {
        _syncing = true;
        try
        {
            IsConnected = dto.IsConnected;
            IsCombinedJoyConPair = dto.IsCombinedJoyConPair;
            ControllerName = dto.IsConnected ? dto.ControllerName : "Empty Slot — Connect any controller";
            SelectedTarget = dto.IsConnected ? dto.EmulationTarget : EmulationTargetMode.Off;

            var desc = ControllerCatalog.GetDescriptor(SelectedTarget);
            if (dto.IsConnected)
            {
                string connLabel = dto.ConnectionType switch
                {
                    ConnectionType.Usb => "USB",
                    ConnectionType.Bluetooth => "Bluetooth",
                    _ => "Connected"
                };
                string emuLabel = SelectedTarget == EmulationTargetMode.Off
                    ? "Emulation: Off"
                    : $"Emulation: {desc.DisplayName}";
                SubtitleLine = $"{dto.Family} ({connLabel})  •  {emuLabel}";
            }
            else
            {
                SubtitleLine = "Standby • Drag any player row here to reorder";
            }

            // Determine per-row contextual status badge + one-click action
            HasContextualIssue = false;
            IssueBadgeText = string.Empty;
            ActionButtonText = string.Empty;
            ActionKind = RowContextualActionKind.None;
            ActionTargetId = string.Empty;

            if (dto.IsConnected)
            {
                if (!vigemInstalled && SelectedTarget != EmulationTargetMode.Off)
                {
                    HasContextualIssue = true;
                    IssueBadgeText = "Driver Required";
                    ActionButtonText = "Install Driver";
                    ActionKind = RowContextualActionKind.InstallDriver;
                    ActionTargetId = DriverCatalog.ViGEmBusId;
                }
                else
                {
                    var brandPack = ControllerPackCatalog.FindForFamily(dto.Family);
                    if (brandPack is not null)
                    {
                        var packStatus = packs?.FirstOrDefault(p => string.Equals(p.Id, brandPack.Id, StringComparison.OrdinalIgnoreCase));
                        if (packStatus is not null && !packStatus.IsInstalled)
                        {
                            HasContextualIssue = true;
                            IssueBadgeText = packStatus.IsDownloading
                                ? $"Installing Pack ({packStatus.DownloadProgressPercent:0}%)"
                                : $"{dto.Family} Pack Missing";
                            ActionButtonText = packStatus.IsDownloading ? "Installing..." : "Install Pack";
                            ActionKind = RowContextualActionKind.InstallPack;
                            ActionTargetId = brandPack.Id;
                        }
                    }
                }
            }

            OnPropertyChanged(nameof(SelectedDescriptor));
        }
        finally
        {
            _syncing = false;
        }
    }
}

public sealed partial class EmulationViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private bool _isLoading;

    public IReadOnlyList<EmulationTargetDescriptor> PlayStationTargets { get; } = ControllerCatalog.PlayStationTargets;
    public IReadOnlyList<EmulationTargetDescriptor> XboxTargets { get; } = ControllerCatalog.XboxTargets;
    public IReadOnlyList<EmulationTargetDescriptor> NintendoSwitchTargets { get; } = ControllerCatalog.NintendoSwitchTargets;

    public ObservableCollection<PlayerEmulationRowItem> PlayerRows { get; } = [];

    [ObservableProperty] private bool _isViGEmInstalled;
    [ObservableProperty] private string _driverStatusMessage = string.Empty;
    [ObservableProperty] private bool _isInstallingViGEm;
    [ObservableProperty] private double _viGEmInstallProgress;

    [ObservableProperty] private EmulationTargetMode _activeTarget = EmulationTargetMode.Off;
    [ObservableProperty] private string _activeTargetBadge = "OFF";
    [ObservableProperty] private string _activeTargetText = "Off — Connect a controller";
    [ObservableProperty] private bool _isOffActive = true;
    [ObservableProperty] private bool _isPlayStationActive;
    [ObservableProperty] private bool _isXboxActive;
    [ObservableProperty] private bool _isSwitchActive;

    [ObservableProperty] private EmulationTargetDescriptor? _selectedPlayStationTarget;
    [ObservableProperty] private EmulationTargetDescriptor? _selectedXboxTarget;
    [ObservableProperty] private EmulationTargetDescriptor? _selectedSwitchTarget;

    [ObservableProperty] private bool _autoSelectEmulationTarget = true;
    [ObservableProperty] private bool _autoCombineJoyConPair = true;
    [ObservableProperty] private bool _forwardEmulatedRumble = true;
    [ObservableProperty] private int _activePlayerSlot = 1;
    [ObservableProperty] private bool _canSplitJoyConPair;
    [ObservableProperty] private bool _canCombineJoyCons;

    public EmulationViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        for (int i = 1; i <= 4; i++)
        {
            PlayerRows.Add(new PlayerEmulationRowItem(i, OnPlayerRowTargetChanged));
        }

        LoadFromActiveProfile();
        RefreshDriverStatus();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            AutoSelectEmulationTarget = _ipc.Settings.AutoSelectEmulationTarget;
            AutoCombineJoyConPair = _ipc.Settings.AutoCombineJoyConPair;
            ForwardEmulatedRumble = _ipc.ActiveProfile.Haptics.ForwardEmulatedRumble;
            RefreshDriverStatus();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshDriverStatus()
    {
        var t = _ipc.Telemetry;
        IsViGEmInstalled = t.ViGEmDriverInstalled;
        DriverStatusMessage = t.ViGEmDriverMessage;
        ActivePlayerSlot = t.SelectedPlayerSlot;
        CanSplitJoyConPair = t.CanSplitJoyConPair;
        CanCombineJoyCons = t.CanCombineJoyCons;

        var vigemDrv = t.Drivers?.FirstOrDefault(d => string.Equals(d.Id, DriverCatalog.ViGEmBusId, StringComparison.OrdinalIgnoreCase));
        if (vigemDrv is not null)
        {
            IsInstallingViGEm = vigemDrv.IsInstalling;
            ViGEmInstallProgress = vigemDrv.ProgressPercent;
            if (vigemDrv.IsInstalling)
                DriverStatusMessage = vigemDrv.StatusMessage;
        }

        // Strict auto-Off when no controller is connected (no ghost virtual controller)
        var effectiveTarget = t.Connection.IsConnected ? t.ActiveEmulationTarget : EmulationTargetMode.Off;
        SyncGroupDropdowns(effectiveTarget);

        var desc = ControllerCatalog.GetDescriptor(effectiveTarget);
        ActiveTargetBadge = desc.ShortBadge;
        ActiveTargetText = !t.Connection.IsConnected
            ? "Off — No physical controller connected (zero ghost virtual pads)"
            : effectiveTarget == EmulationTargetMode.Off
                ? $"Player {ActivePlayerSlot}: Native Hardware Only (Virtual Emulation Off)"
                : IsViGEmInstalled
                    ? $"Player {ActivePlayerSlot}: Active as {desc.DisplayName}"
                    : $"Waiting for ViGEmBus driver to activate {desc.DisplayName}";

        if (t.Players is not null)
        {
            foreach (var row in PlayerRows)
            {
                var snap = t.Players.FirstOrDefault(p => p.SlotNumber == row.SlotNumber);
                if (snap is not null)
                    row.UpdateFromSnapshot(snap, IsViGEmInstalled, t.Packs);
            }
        }
    }

    public void SetDropTargetSlot(int? slotNumber)
    {
        foreach (var row in PlayerRows)
        {
            row.IsDropTarget = slotNumber.HasValue && row.SlotNumber == slotNumber.Value;
        }
    }

    public void ReorderPlayerSlots(int fromSlot, int toSlot)
    {
        SetDropTargetSlot(null);
        if (fromSlot == toSlot || fromSlot is < 1 or > 4 || toSlot is < 1 or > 4)
            return;

        _ipc.ReorderPlayerSlots(fromSlot, toSlot);
        RefreshDriverStatus();
    }

    [RelayCommand]
    private void ExecuteRowAction(PlayerEmulationRowItem? row)
    {
        if (row is null || !row.HasContextualIssue)
            return;

        if (row.ActionKind == RowContextualActionKind.InstallDriver)
        {
            InstallViGEmBusAuto();
        }
        else if (row.ActionKind == RowContextualActionKind.InstallPack && !string.IsNullOrWhiteSpace(row.ActionTargetId))
        {
            _ipc.DownloadPack(row.ActionTargetId);
            RefreshDriverStatus();
        }
    }

    [RelayCommand]
    private void SplitJoyConPair()
    {
        var pairSlot = _ipc.Telemetry.Players?.FirstOrDefault(p => p.IsCombinedJoyConPair);
        if (pairSlot is not null)
        {
            _ipc.SplitJoyConPair(pairSlot.SlotNumber);
            AutoCombineJoyConPair = false;
            RefreshDriverStatus();
        }
    }

    [RelayCommand]
    private void CombineJoyConPair()
    {
        _ipc.CombineJoyConPair();
        AutoCombineJoyConPair = true;
        RefreshDriverStatus();
    }

    private void SyncGroupDropdowns(EmulationTargetMode target)
    {
        bool prev = _isLoading;
        _isLoading = true;
        try
        {
            ActiveTarget = target;
            var desc = ControllerCatalog.GetDescriptor(target);
            IsOffActive = target == EmulationTargetMode.Off;
            IsPlayStationActive = desc.Group == ControllerFamily.PlayStation;
            IsXboxActive = desc.Group == ControllerFamily.Xbox;
            IsSwitchActive = desc.Group == ControllerFamily.NintendoSwitch;

            SelectedPlayStationTarget = IsPlayStationActive ? desc : null;
            SelectedXboxTarget = IsXboxActive ? desc : null;
            SelectedSwitchTarget = IsSwitchActive ? desc : null;
        }
        finally
        {
            _isLoading = prev;
        }
    }

    partial void OnSelectedPlayStationTargetChanged(EmulationTargetDescriptor? value)
    {
        if (_isLoading || value is null) return;
        ApplyTargetToActiveSlot(value.Mode);
    }

    partial void OnSelectedXboxTargetChanged(EmulationTargetDescriptor? value)
    {
        if (_isLoading || value is null) return;
        ApplyTargetToActiveSlot(value.Mode);
    }

    partial void OnSelectedSwitchTargetChanged(EmulationTargetDescriptor? value)
    {
        if (_isLoading || value is null) return;
        ApplyTargetToActiveSlot(value.Mode);
    }

    [RelayCommand]
    private void SelectOff()
    {
        ApplyTargetToActiveSlot(EmulationTargetMode.Off);
    }

    private void ApplyTargetToActiveSlot(EmulationTargetMode mode)
    {
        SyncGroupDropdowns(mode);
        _ipc.SetSlotEmulationTarget(ActivePlayerSlot, mode);
        RefreshDriverStatus();
    }

    private void OnPlayerRowTargetChanged(int slotNumber, EmulationTargetMode mode)
    {
        _ipc.SetSlotEmulationTarget(slotNumber, mode);
        RefreshDriverStatus();
    }

    partial void OnAutoSelectEmulationTargetChanged(bool value)
    {
        if (_isLoading) return;
        _ipc.Settings.AutoSelectEmulationTarget = value;
        _ipc.PushAppSettings();
    }

    partial void OnAutoCombineJoyConPairChanged(bool value)
    {
        if (_isLoading) return;
        _ipc.Settings.AutoCombineJoyConPair = value;
        _ipc.PushAppSettings();
    }

    partial void OnForwardEmulatedRumbleChanged(bool value)
    {
        if (_isLoading) return;
        _ipc.ActiveProfile.Haptics.ForwardEmulatedRumble = value;
        _ipc.PushActiveProfile();
    }

    [RelayCommand]
    private void InstallViGEmBusAuto()
    {
        if (IsInstallingViGEm) return;
        IsInstallingViGEm = true;
        ViGEmInstallProgress = 10;
        DriverStatusMessage = "Downloading ViGEmBus driver...";
        _ipc.InstallDriver(DriverCatalog.ViGEmBusId);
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
