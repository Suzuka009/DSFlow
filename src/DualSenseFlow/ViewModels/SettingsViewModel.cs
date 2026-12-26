using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Models;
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

    public ThemeOptionItem(ThemeDescriptor desc)
    {
        Id = desc.Id;
        Name = desc.Name;
        Description = desc.Description;
        SwatchCanvas = desc.SwatchCanvas;
        SwatchCard = desc.SwatchCard;
        SwatchBorder = desc.SwatchBorder;
    }
}

public sealed partial class AccentOptionItem : ObservableObject
{
    public AppAccentId Id { get; }
    public string Name { get; }
    public string SwatchHex { get; }

    [ObservableProperty] private bool _isSelected;

    public AccentOptionItem(AccentDescriptor desc)
    {
        Id = desc.Id;
        Name = desc.Name;
        SwatchHex = desc.SwatchHex;
    }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private readonly ThemeService _themeService;
    private bool _isLoading;

    public ObservableCollection<ThemeOptionItem> ThemeOptions { get; } = [];
    public ObservableCollection<AccentOptionItem> AccentOptions { get; } = [];

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimizedToTray;
    [ObservableProperty] private bool _minimizeToTray;
    [ObservableProperty] private bool _closeToTray;
    [ObservableProperty] private bool _autoApplyProfileOnConnect;
    [ObservableProperty] private bool _resetControllerOnExit;
    [ObservableProperty] private bool _enableLowBatteryNotifications;
    [ObservableProperty] private int _lowBatteryThresholdPercent;
    [ObservableProperty] private bool _autoCheckUpdatesOnStartup = true;
    [ObservableProperty] private string _startupRegistryStatus = string.Empty;
    [ObservableProperty] private string _storageDirectory = string.Empty;

    // Auto-Updater UI properties
    [ObservableProperty] private string _currentVersionText = "v1.3.0";
    [ObservableProperty] private bool _isCheckingUpdates;
    [ObservableProperty] private bool _isDownloadingUpdate;
    [ObservableProperty] private double _downloadProgressPercent;
    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private string _latestVersionText = string.Empty;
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
            AutoCheckUpdatesOnStartup = s.AutoCheckUpdatesOnStartup;
            StorageDirectory = _ipc.StorageDirectory;

            SyncAppearanceSelection(_themeService.CurrentTheme, _themeService.CurrentAccent);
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
        ApplyUpdateSnapshot(_ipc.Telemetry.UpdateStatus);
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
            // Release the --ui process lock on DSFlow.exe immediately so apply_update.ps1 can replace it cleanly
            _ = Task.Run(async () =>
            {
                await Task.Delay(150).ConfigureAwait(false);
                if (System.Windows.Application.Current is App app)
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
        _isLoading = true;
        StartWithWindows = _ipc.Settings.StartWithWindows;
        _isLoading = false;
        UpdateRegistryHint();
    }

    partial void OnStartMinimizedToTrayChanged(bool value) => Persist(s => s.StartMinimizedToTray = value);
    partial void OnMinimizeToTrayChanged(bool value) => Persist(s => s.MinimizeToTray = value);
    partial void OnCloseToTrayChanged(bool value) => Persist(s => s.CloseToTray = value);
    partial void OnAutoApplyProfileOnConnectChanged(bool value) => Persist(s => s.AutoApplyProfileOnConnect = value);
    partial void OnResetControllerOnExitChanged(bool value) => Persist(s => s.ResetControllerOnExit = value);
    partial void OnEnableLowBatteryNotificationsChanged(bool value) => Persist(s => s.EnableLowBatteryNotifications = value);
    partial void OnLowBatteryThresholdPercentChanged(int value) => Persist(s => s.LowBatteryThresholdPercent = Math.Clamp(value, 5, 50));
    partial void OnAutoCheckUpdatesOnStartupChanged(bool value) => Persist(s => s.AutoCheckUpdatesOnStartup = value);

    private void Persist(Action<AppSettings> update)
    {
        if (_isLoading) return;
        update(_ipc.Settings);
        _ipc.PushAppSettings();
    }
}
