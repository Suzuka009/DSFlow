using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Controls;
using DualSenseFlow.Core.Remapping;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class RemapControlTileViewModel : ObservableObject
{
    public string Id { get; }
    public string DisplayName { get; }
    public string ShortLabel { get; }
    public string Category { get; }
    public bool IsStick { get; }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isMapped;
    [ObservableProperty] private bool _isLivePressed;
    [ObservableProperty] private bool _isTurbo;
    [ObservableProperty] private string _bindingSummary = "Default";

    public RemapControlTileViewModel(RemapControlDescriptor desc)
    {
        Id = desc.Id;
        DisplayName = desc.DisplayName;
        ShortLabel = desc.ShortLabel;
        Category = desc.Category;
        IsStick = desc.IsStick;
    }
}

public sealed class ActionLibraryGroupViewModel
{
    public string GroupName { get; }
    public int Count => Items.Count;
    public ObservableCollection<RemapActionItem> Items { get; }

    public ActionLibraryGroupViewModel(string groupName, IEnumerable<RemapActionItem> items)
    {
        GroupName = groupName;
        Items = new ObservableCollection<RemapActionItem>(items);
    }
}

public sealed partial class RemapperViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private bool _isLoading;

    public ObservableCollection<RemapControlTileViewModel> Controls { get; } = [];
    public ObservableCollection<ActionLibraryGroupViewModel> FilteredActionGroups { get; } = [];

    [ObservableProperty] private bool _isRemappingEnabled;
    [ObservableProperty] private bool _toggleComboEnabled = true;
    [ObservableProperty] private double _triggerThreshold = 0.50;
    [ObservableProperty] private int _turboRateHz = 12;

    [ObservableProperty] private string _activeProfileName = "Default";
    [ObservableProperty] private string _mappingStatusBanner = "Remapping is OFF — controller behaves normally.";
    [ObservableProperty] private string _mappedCountBadge = "0 mapped";

    [ObservableProperty] private string _selectedControlId = RemapControlIds.Cross;
    [ObservableProperty] private string _selectedControlName = "Cross / A";
    [ObservableProperty] private bool _isStickSelected;
    [ObservableProperty] private string _selectedActionText = "Nothing (default)";
    [ObservableProperty] private bool _hasSelectedAction;
    [ObservableProperty] private bool _selectedTurboEnabled;
    [ObservableProperty] private string _selectedStickClickLabel = "L3";

    // Stick inspector properties (active when LS or RS is selected)
    [ObservableProperty] private StickRemapMode _selectedStickMode = StickRemapMode.Off;
    [ObservableProperty] private double _selectedStickSpeed = 5.0;
    [ObservableProperty] private double _selectedStickDeadzone = 0.10;

    [ObservableProperty] private string _librarySearchQuery = string.Empty;

    public RemapperViewModel(IpcClientService ipc)
    {
        _ipc = ipc;

        foreach (var desc in RemapControlIds.AllDescriptors)
            Controls.Add(new RemapControlTileViewModel(desc));

        RebuildActionLibrary();
        LoadFromActiveProfile();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var s = _ipc.Settings;
            IsRemappingEnabled = s.RemappingEnabled;
            ToggleComboEnabled = s.ToggleRemappingComboEnabled;
            TriggerThreshold = Math.Clamp(s.RemapTriggerThreshold, 0.10, 0.95);
            TurboRateHz = Math.Clamp(s.RemapTurboRateHz, 2, 30);

            var profile = _ipc.ActiveProfile;
            profile.Remapper ??= new RemapperProfileConfig();
            ActiveProfileName = profile.Name;

            SyncAllControlTiles();
            SyncInspectorFromSelected();
            UpdateStatusBanner();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshTelemetry()
    {
        var t = _ipc.Telemetry;
        if (t.IsRemappingEnabled != IsRemappingEnabled)
        {
            _isLoading = true;
            IsRemappingEnabled = t.IsRemappingEnabled;
            UpdateStatusBanner();
            _isLoading = false;
        }

        var activeSlot = t.Players?.FirstOrDefault(p => p.SlotNumber == t.SelectedPlayerSlot && p.IsConnected)
                         ?? t.Players?.FirstOrDefault(p => p.IsConnected);
        var input = activeSlot?.Input ?? t.Input;

        foreach (var tile in Controls)
        {
            if (tile.Id == RemapControlIds.LeftStick)
                tile.IsLivePressed = input.L3;
            else if (tile.Id == RemapControlIds.RightStick)
                tile.IsLivePressed = input.R3;
            else
                tile.IsLivePressed = RemapperProcessor.IsControlPressed(in input, tile.Id, TriggerThreshold);
        }
    }

    [RelayCommand]
    private void SelectControl(string controlId)
    {
        if (string.IsNullOrWhiteSpace(controlId)) return;
        SelectedControlId = controlId;
        foreach (var tile in Controls)
            tile.IsSelected = string.Equals(tile.Id, controlId, StringComparison.OrdinalIgnoreCase);

        _isLoading = true;
        try
        {
            SyncInspectorFromSelected();
        }
        finally
        {
            _isLoading = false;
        }
    }

    [RelayCommand]
    private void AssignAction(string? action)
    {
        var remap = EnsureRemapper();
        string targetButton = ResolveTargetButtonId(SelectedControlId);

        if (string.IsNullOrWhiteSpace(action))
        {
            remap.Buttons.Remove(targetButton);
            remap.Turbo.Remove(targetButton);
        }
        else
        {
            remap.Buttons[targetButton] = action.Trim();
        }

        PushProfileAndRefresh();
    }

    [RelayCommand]
    private void ClearSelectedAction() => AssignAction(null);

    [RelayCommand]
    private void RecordAction()
    {
        string targetButton = ResolveTargetButtonId(SelectedControlId);
        string title = IsStickSelected ? $"{SelectedControlName} Press ({targetButton})" : SelectedControlName;
        var dlg = new KeyRecorderDialog(title)
        {
            Owner = Application.Current?.MainWindow
        };

        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.RecordedAction))
        {
            AssignAction(dlg.RecordedAction);
        }
    }

    [RelayCommand]
    private void SetStickMode(StickRemapMode mode)
    {
        if (!IsStickSelected) return;
        var stick = GetSelectedStickConfig();
        stick.Mode = mode;
        _isLoading = true;
        SelectedStickMode = mode;
        _isLoading = false;
        PushProfileAndRefresh();
    }

    [RelayCommand]
    private void ApplyDesktopMousePreset()
    {
        _ipc.ActiveProfile.Remapper = RemapperProfileConfig.CreateDesktopMousePreset();
        PushProfileAndRefresh();
    }

    [RelayCommand]
    private void ClearAllMappings()
    {
        _ipc.ActiveProfile.Remapper = new RemapperProfileConfig();
        PushProfileAndRefresh();
    }

    [RelayCommand]
    private void ClearLibrarySearch()
    {
        LibrarySearchQuery = string.Empty;
    }

    partial void OnIsRemappingEnabledChanged(bool value)
    {
        UpdateStatusBanner();
        if (_isLoading) return;
        _ipc.Settings.RemappingEnabled = value;
        _ipc.SetRemappingEnabled(value);
    }

    partial void OnToggleComboEnabledChanged(bool value)
    {
        if (_isLoading) return;
        _ipc.Settings.ToggleRemappingComboEnabled = value;
        _ipc.PushAppSettings();
        UpdateStatusBanner();
    }

    partial void OnTriggerThresholdChanged(double value)
    {
        if (_isLoading) return;
        _ipc.Settings.RemapTriggerThreshold = Math.Clamp(value, 0.10, 0.95);
        _ipc.PushAppSettings();
    }

    partial void OnTurboRateHzChanged(int value)
    {
        if (_isLoading) return;
        _ipc.Settings.RemapTurboRateHz = Math.Clamp(value, 2, 30);
        _ipc.PushAppSettings();
    }

    partial void OnSelectedTurboEnabledChanged(bool value)
    {
        if (_isLoading) return;
        var remap = EnsureRemapper();
        string targetButton = ResolveTargetButtonId(SelectedControlId);
        if (value)
            remap.Turbo[targetButton] = true;
        else
            remap.Turbo.Remove(targetButton);
        PushProfileAndRefresh();
    }

    partial void OnSelectedStickSpeedChanged(double value)
    {
        if (_isLoading || !IsStickSelected) return;
        GetSelectedStickConfig().Speed = Math.Round(Math.Clamp(value, 1.0, 10.0), 1);
        PushProfileAndRefresh();
    }

    partial void OnSelectedStickDeadzoneChanged(double value)
    {
        if (_isLoading || !IsStickSelected) return;
        GetSelectedStickConfig().Deadzone = Math.Round(Math.Clamp(value, 0.0, 0.40), 2);
        PushProfileAndRefresh();
    }

    partial void OnLibrarySearchQueryChanged(string value) => RebuildActionLibrary();

    private RemapperProfileConfig EnsureRemapper()
    {
        _ipc.ActiveProfile.Remapper ??= new RemapperProfileConfig();
        return _ipc.ActiveProfile.Remapper;
    }

    private StickRemapConfig GetSelectedStickConfig()
    {
        var remap = EnsureRemapper();
        return SelectedControlId == RemapControlIds.RightStick ? remap.RightStick : remap.LeftStick;
    }

    private static string ResolveTargetButtonId(string controlId) => controlId switch
    {
        RemapControlIds.LeftStick => RemapControlIds.L3,
        RemapControlIds.RightStick => RemapControlIds.R3,
        _ => controlId
    };

    private void PushProfileAndRefresh()
    {
        _ipc.PushActiveProfile();
        _isLoading = true;
        try
        {
            SyncAllControlTiles();
            SyncInspectorFromSelected();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void SyncAllControlTiles()
    {
        var remap = EnsureRemapper();
        MappedCountBadge = $"{remap.MappedCount()} mapped";

        foreach (var tile in Controls)
        {
            tile.IsSelected = string.Equals(tile.Id, SelectedControlId, StringComparison.OrdinalIgnoreCase);

            if (tile.IsStick)
            {
                var st = tile.Id == RemapControlIds.RightStick ? remap.RightStick : remap.LeftStick;
                string clickId = ResolveTargetButtonId(tile.Id);
                remap.Buttons.TryGetValue(clickId, out string? clickAct);
                bool hasStick = st.Mode != StickRemapMode.Off;
                bool hasClick = !string.IsNullOrWhiteSpace(clickAct);

                tile.IsMapped = hasStick || hasClick;
                tile.IsTurbo = remap.Turbo.TryGetValue(clickId, out bool t) && t;
                tile.BindingSummary = hasStick
                    ? FormatStickMode(st.Mode) + (hasClick ? $" · {clickAct}" : string.Empty)
                    : (hasClick ? clickAct! : "Default");
            }
            else
            {
                remap.Buttons.TryGetValue(tile.Id, out string? action);
                tile.IsMapped = !string.IsNullOrWhiteSpace(action);
                tile.IsTurbo = remap.Turbo.TryGetValue(tile.Id, out bool t) && t;
                tile.BindingSummary = tile.IsMapped ? action! : "Default";
            }
        }
    }

    private void SyncInspectorFromSelected()
    {
        var desc = RemapControlIds.AllDescriptors.FirstOrDefault(d =>
                       string.Equals(d.Id, SelectedControlId, StringComparison.OrdinalIgnoreCase))
                   ?? RemapControlIds.AllDescriptors[0];

        SelectedControlId = desc.Id;
        SelectedControlName = desc.DisplayName;
        IsStickSelected = desc.IsStick;

        var remap = EnsureRemapper();
        string targetButton = ResolveTargetButtonId(desc.Id);
        SelectedStickClickLabel = targetButton;

        remap.Buttons.TryGetValue(targetButton, out string? action);
        HasSelectedAction = !string.IsNullOrWhiteSpace(action);
        SelectedActionText = HasSelectedAction ? action! : "Nothing (default)";
        SelectedTurboEnabled = remap.Turbo.TryGetValue(targetButton, out bool t) && t;

        if (desc.IsStick)
        {
            var stick = GetSelectedStickConfig();
            SelectedStickMode = stick.Mode;
            SelectedStickSpeed = stick.Speed;
            SelectedStickDeadzone = stick.Deadzone;
        }
    }

    private void UpdateStatusBanner()
    {
        string comboNote = ToggleComboEnabled ? " Press PS/Home + Create/Back anytime to toggle." : string.Empty;
        MappingStatusBanner = IsRemappingEnabled
            ? $"Remapping is ON — \"{ActiveProfileName}\" is sending keyboard & mouse input.{comboNote}"
            : $"Remapping is OFF — controller acts normally. Flip the switch above to enable.{comboNote}";
    }

    private void RebuildActionLibrary()
    {
        FilteredActionGroups.Clear();
        string filter = (LibrarySearchQuery ?? string.Empty).Trim();

        foreach (var group in RemapActionCatalog.Groups)
        {
            var items = string.IsNullOrEmpty(filter)
                ? group.Items
                : group.Items.Where(i =>
                    i.Label.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    i.Action.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            if (items.Count > 0)
                FilteredActionGroups.Add(new ActionLibraryGroupViewModel(group.GroupName, items));
        }
    }

    private static string FormatStickMode(StickRemapMode mode) => mode switch
    {
        StickRemapMode.Mouse => "Mouse",
        StickRemapMode.Wasd => "WASD",
        StickRemapMode.Arrows => "Arrows",
        StickRemapMode.Scroll => "Scroll",
        _ => "Off"
    };
}
