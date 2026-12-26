using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Controls;
using DualSenseFlow.Core.Drivers;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Packs;
using DualSenseFlow.Core.Updates;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class ThemeOptionItem : ObservableObject
{
    public AppThemeId Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string SwatchCanvas { get; }
    public string SwatchCard { get; }
    public string SwatchBorder { get; }

    [ObservableProperty] private bool _isSelected;

    public ThemeOptionItem(ThemeDescriptor d)
    {
        Id = d.Id;
        Name = d.Name;
        Description = d.Description;
        SwatchCanvas = d.SwatchCanvas;
        SwatchCard = d.SwatchCard;
        SwatchBorder = d.SwatchBorder;
    }
}

public sealed partial class AccentOptionItem : ObservableObject
{
    public AppAccentId Id { get; }
    public string Name { get; }
    [ObservableProperty] private string _swatchHex;
    [ObservableProperty] private bool _isSelected;

    public AccentOptionItem(AccentDescriptor d)
    {
        Id = d.Id;
        Name = d.Name;
        _swatchHex = d.SwatchHex;
    }
}

public sealed partial class ControllerPackItemViewModel : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public string SizeLabel { get; }
    public string Description { get; }

    [ObservableProperty] private bool _isInstalled;
    [ObservableProperty] private bool _hasUpdate;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _primaryButtonText = "Download";

    public ControllerPackItemViewModel(ControllerPackStatusDto dto)
    {
        Id = dto.Id;
        Name = dto.Name;
        SizeLabel = dto.SizeLabel;
        Description = dto.Description;
        UpdateFrom(dto);
    }

    public void UpdateFrom(ControllerPackStatusDto dto)
    {
        IsInstalled = dto.IsInstalled;
        HasUpdate = dto.HasUpdate;
        IsDownloading = dto.IsDownloading;
        DownloadProgress = dto.DownloadProgressPercent;
        StatusMessage = dto.StatusMessage;
        PrimaryButtonText = dto.IsDownloading
            ? "Installing..."
            : dto.HasUpdate ? "Update" : dto.IsInstalled ? "Reinstall" : "Download";
    }
}

public sealed partial class DriverItemViewModel : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }

    [ObservableProperty] private bool _isInstalled;
    [ObservableProperty] private bool _hasUpdate;
    [ObservableProperty] private bool _isInstalling;
    [ObservableProperty] private double _progressPercent;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _actionButtonText = "Download & Install";

    public DriverItemViewModel(DriverStatusDto dto)
    {
        Id = dto.Id;
        Name = dto.Name;
        Description = dto.Description;
        UpdateFrom(dto);
    }

    public void UpdateFrom(DriverStatusDto dto)
    {
        IsInstalled = dto.IsInstalled;
        HasUpdate = dto.HasUpdate;
        IsInstalling = dto.IsInstalling;
        ProgressPercent = dto.ProgressPercent;
        StatusMessage = dto.StatusMessage;
        ActionButtonText = dto.IsInstalling
            ? "Installing..."
            : dto.HasUpdate ? "Update Driver" : dto.IsInstalled ? "Reinstall" : "Download & Install";
    }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private readonly ThemeService _themeService;
    private bool _isLoading;

    public ObservableCollection<ThemeOptionItem> ThemeOptions { get; } = [];
    public ObservableCollection<AccentOptionItem> AccentOptions { get; } = [];
    public ObservableCollection<ControllerPackItemViewModel> PackItems { get; } = [];
    public ObservableCollection<DriverItemViewModel> DriverItems { get; } = [];

    public IReadOnlyList<OverlayCornerPosition> AvailableOverlayPositions { get; } = Enum.GetValues<OverlayCornerPosition>();

    [ObservableProperty] private bool _isCustomAccentSelected;
    [ObservableProperty] private string _customAccentHex = "#7AA8E8";

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimizedToTray;
    [ObservableProperty] private bool _minimizeToTray = true;
    [ObservableProperty] private bool _closeToTray = true;
    [ObservableProperty] private bool _autoApplyProfileOnConnect = true;
    [ObservableProperty] private bool _resetControllerOnExit = true;

    // Battery & Fullscreen Overlay Toast
    [ObservableProperty] private bool _enableLowBatteryNotifications = true;
    [ObservableProperty] private int _lowBatteryThresholdPercent = 20;
    [ObservableProperty] private int _criticalBatteryThresholdPercent = 10;
    [ObservableProperty] private bool _notifyOnFullCharge = true;
    [ObservableProperty] private bool _enableFullscreenOverlayToast = true;
    [ObservableProperty] private OverlayCornerPosition _overlayPosition = OverlayCornerPosition.TopRight;

    [ObservableProperty] private string _startupRegistryStatus = string.Empty;
    [ObservableProperty] private string _storageDirectory = string.Empty;

    // Driver Manager update state
    [ObservableProperty] private bool _isCheckingDriverUpdates;
    [ObservableProperty] private string _driverSectionStatus = "Managed Windows virtual gamepad & controller drivers.";

    // Auto-Updater properties
    [ObservableProperty] private bool _autoCheckUpdatesOnStartup = true;
    [ObservableProperty] private string _currentVersionText = "v1.4.0";
    [ObservableProperty] private bool _isCheckingUpdates;
    [ObservableProperty] private bool _isDownloadingUpdate;
    [ObservableProperty] private double _downloadProgressPercent;
    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private string _latestVersionText = "v1.4.0";
    [ObservableProperty] private string _releaseNotesSummary = string.Empty;
    [ObservableProperty] private string _updateStatusMessage = "Up to date";

    public SettingsViewModel(IpcClientService ipc, ThemeService themeService)
    {
        _ipc = ipc;
        _themeService = themeService;

        foreach (var t in ThemeService.AvailableThemes)
            ThemeOptions.Add(new ThemeOptionItem(t));

        foreach (var a in ThemeService.AvailableAccents)
            AccentOptions.Add(new AccentOptionItem(a));

        LoadFromSettings();
    }

    public void LoadFromSettings()
    {
        _isLoading = true;
        try
        {
            var s = _ipc.Settings;
            StartWithWindows = s.StartWithWindows;
            StartMinimizedToTray = s.StartMinimizedToTray;
            MinimizeToTray = s.MinimizeToTray;
            CloseToTray = s.CloseToTray;
            AutoApplyProfileOnConnect = s.AutoApplyProfileOnConnect;
            ResetControllerOnExit = s.ResetControllerOnExit;
            EnableLowBatteryNotifications = s.EnableLowBatteryNotifications;
            LowBatteryThresholdPercent = s.LowBatteryThresholdPercent;
            CriticalBatteryThresholdPercent = s.CriticalBatteryThresholdPercent;
            NotifyOnFullCharge = s.NotifyOnFullCharge;
            EnableFullscreenOverlayToast = s.EnableFullscreenOverlayToast;
            OverlayPosition = s.OverlayPosition;
            AutoCheckUpdatesOnStartup = s.AutoCheckUpdatesOnStartup;
            CustomAccentHex = string.IsNullOrWhiteSpace(s.CustomAccentHex) ? "#7AA8E8" : s.CustomAccentHex;
            StorageDirectory = _ipc.StorageDirectory;

            SyncAppearanceSelection(s.Theme, s.Accent);
            UpdateRegistryHint();
            RefreshUpdateStatus();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshUpdateStatus()
    {
        var t = _ipc.Telemetry;
        ApplyUpdateSnapshot(t.UpdateStatus);
        SyncPacks(t.Packs);
        SyncDrivers(t.Drivers);
    }

    private void SyncPacks(List<ControllerPackStatusDto>? packs)
    {
        if (packs is null) return;
        foreach (var dto in packs)
        {
            var existing = PackItems.FirstOrDefault(p => p.Id == dto.Id);
            if (existing is null)
                PackItems.Add(new ControllerPackItemViewModel(dto));
            else
                existing.UpdateFrom(dto);
        }
    }

    private void SyncDrivers(List<DriverStatusDto>? drivers)
    {
        if (drivers is null) return;
        foreach (var dto in drivers)
        {
            var existing = DriverItems.FirstOrDefault(d => d.Id == dto.Id);
            if (existing is null)
                DriverItems.Add(new DriverItemViewModel(dto));
            else
                existing.UpdateFrom(dto);
        }
    }

    private void ApplyUpdateSnapshot(UpdateStatusSnapshot u)
    {
        CurrentVersionText = u.CurrentVersion;
        IsCheckingUpdates = u.IsChecking;
        IsDownloadingUpdate = u.IsDownloading;
        DownloadProgressPercent = u.DownloadProgressPercent;
        IsUpdateAvailable = u.IsUpdateAvailable;
        LatestVersionText = u.LatestVersion;
        ReleaseNotesSummary = u.ReleaseNotesSummary;
        UpdateStatusMessage = u.StatusMessage;

        if (u.DownloadProgressPercent >= 100 &&
            u.StatusMessage.StartsWith("Installing update", StringComparison.OrdinalIgnoreCase))
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(150).ConfigureAwait(false);
                if (Application.Current is App app)
                    app.TerminateUiProcess();
                else
                    Environment.Exit(0);
            });
        }
    }

    private void SyncAppearanceSelection(AppThemeId activeTheme, AppAccentId activeAccent)
    {
        foreach (var item in ThemeOptions)
            item.IsSelected = item.Id == activeTheme;

        foreach (var item in AccentOptions)
            item.IsSelected = item.Id == activeAccent;

        IsCustomAccentSelected = activeAccent == AppAccentId.Custom;
    }

    [RelayCommand]
    private void SelectTheme(AppThemeId themeId)
    {
        _themeService.SetTheme(themeId);
        SyncAppearanceSelection(_themeService.CurrentTheme, _themeService.CurrentAccent);
    }

    [RelayCommand]
    private void SelectAccent(AppAccentId accentId)
    {
        _themeService.SetAccent(accentId);
        SyncAppearanceSelection(_themeService.CurrentTheme, _themeService.CurrentAccent);
    }

    [RelayCommand]
    private void PickCustomAccentColor()
    {
        var dlg = new ColorPickerDialog(CustomAccentHex, "Pick Custom Accent Color")
        {
            Owner = Application.Current?.MainWindow
        };

        if (dlg.ShowDialog() == true)
        {
            CustomAccentHex = dlg.SelectedHex;
            _themeService.SetCustomAccent(dlg.SelectedHex);
            SyncAppearanceSelection(_themeService.CurrentTheme, _themeService.CurrentAccent);
        }
    }

    [RelayCommand]
    private void PreviewOverlayToast()
    {
        _ipc.PreviewOverlayToast();
    }

    [RelayCommand]
    private void DownloadOrUpdatePack(string packId)
    {
        if (string.IsNullOrWhiteSpace(packId)) return;
        _ipc.DownloadPack(packId);
    }

    [RelayCommand]
    private void DeletePack(string packId)
    {
        if (string.IsNullOrWhiteSpace(packId)) return;
        _ipc.DeletePack(packId);
        _ipc.RefreshTelemetry();
        SyncPacks(_ipc.Telemetry.Packs);
    }

    [RelayCommand]
    private async Task CheckDriverUpdatesAsync()
    {
        if (IsCheckingDriverUpdates) return;
        IsCheckingDriverUpdates = true;
        DriverSectionStatus = "Checking driver repositories for updates...";
        try
        {
            var list = await _ipc.CheckDriverUpdatesAsync();
            SyncDrivers(list);
            int updates = list.Count(d => d.HasUpdate);
            DriverSectionStatus = updates > 0
                ? $"{updates} driver update(s) available."
                : "All detected drivers are up to date.";
        }
        finally
        {
            IsCheckingDriverUpdates = false;
        }
    }

    [RelayCommand]
    private void InstallDriver(string driverId)
    {
        if (string.IsNullOrWhiteSpace(driverId)) return;
        _ipc.InstallDriver(driverId);
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        IsCheckingUpdates = true;
        UpdateStatusMessage = "Checking GitHub Releases...";
        var result = await _ipc.CheckForUpdatesAsync();
        ApplyUpdateSnapshot(result);
    }

    [RelayCommand]
    private void DownloadAndInstallUpdate()
    {
        if (!IsUpdateAvailable || IsDownloadingUpdate)
            return;

        IsDownloadingUpdate = true;
        DownloadProgressPercent = 0;
        UpdateStatusMessage = $"Downloading DSFlow {LatestVersionText}...";
        _ipc.TriggerDownloadAndInstallUpdate(relaunchWithUi: true);
    }

    private void UpdateRegistryHint()
    {
        StartupRegistryStatus = StartWithWindows
            ? @"Registered as DSFlow in HKCU\...\Run with --minimized (zero-WPF daemon boots silently at ~4–8 MB RAM)"
            : "Not registered at Windows startup";
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_isLoading) return;
        _ipc.Settings.StartWithWindows = value;
        _ipc.PushAppSettings();
        UpdateRegistryHint();
    }

    partial void OnStartMinimizedToTrayChanged(bool value) => PersistSettings();
    partial void OnMinimizeToTrayChanged(bool value) => PersistSettings();
    partial void OnCloseToTrayChanged(bool value) => PersistSettings();
    partial void OnAutoApplyProfileOnConnectChanged(bool value) => PersistSettings();
    partial void OnResetControllerOnExitChanged(bool value) => PersistSettings();
    partial void OnEnableLowBatteryNotificationsChanged(bool value) => PersistSettings();
    partial void OnLowBatteryThresholdPercentChanged(int value) => PersistSettings();
    partial void OnCriticalBatteryThresholdPercentChanged(int value) => PersistSettings();
    partial void OnNotifyOnFullChargeChanged(bool value) => PersistSettings();
    partial void OnEnableFullscreenOverlayToastChanged(bool value) => PersistSettings();
    partial void OnOverlayPositionChanged(OverlayCornerPosition value) => PersistSettings();
    partial void OnAutoCheckUpdatesOnStartupChanged(bool value) => PersistSettings();

    private void PersistSettings()
    {
        if (_isLoading) return;
        var s = _ipc.Settings;
        s.StartMinimizedToTray = StartMinimizedToTray;
        s.MinimizeToTray = MinimizeToTray;
        s.CloseToTray = CloseToTray;
        s.AutoApplyProfileOnConnect = AutoApplyProfileOnConnect;
        s.ResetControllerOnExit = ResetControllerOnExit;
        s.EnableLowBatteryNotifications = EnableLowBatteryNotifications;
        s.LowBatteryThresholdPercent = LowBatteryThresholdPercent;
        s.CriticalBatteryThresholdPercent = CriticalBatteryThresholdPercent;
        s.NotifyOnFullCharge = NotifyOnFullCharge;
        s.EnableFullscreenOverlayToast = EnableFullscreenOverlayToast;
        s.OverlayPosition = OverlayPosition;
        s.AutoCheckUpdatesOnStartup = AutoCheckUpdatesOnStartup;
        _ipc.PushAppSettings();
    }
}
