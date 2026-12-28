using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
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

public enum SettingsCategory
{
    StartupTray,
    AppearanceStyle,
    NotificationsOverlay,
    ControllerPacks,
    DriversUpdates,
    BackupData,
    Troubleshooting,
    About
}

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

public sealed partial class AccentSwatchViewModel : ObservableObject
{
    public ColorSwatchItem Model { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _hex;
    [ObservableProperty] private bool _isSelected;

    public AccentSwatchViewModel(ColorSwatchItem model)
    {
        Model = model;
        _name = model.Name;
        _hex = model.Hex;
    }

    public void SyncFromModel()
    {
        Name = Model.Name;
        Hex = Model.Hex;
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
    public string ReleasesPageUrl { get; private set; } = string.Empty;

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
        if (!string.IsNullOrWhiteSpace(dto.ReleasesPageUrl))
            ReleasesPageUrl = dto.ReleasesPageUrl;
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
    public ObservableCollection<AccentSwatchViewModel> AccentSwatches { get; } = [];
    public ObservableCollection<ControllerPackItemViewModel> PackItems { get; } = [];
    public ObservableCollection<DriverItemViewModel> DriverItems { get; } = [];

    public IReadOnlyList<OverlayCornerPosition> AvailableOverlayPositions { get; } = Enum.GetValues<OverlayCornerPosition>();

    // Categorized Sidebar & Search state
    [ObservableProperty] private SettingsCategory _selectedCategory = SettingsCategory.AppearanceStyle;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private bool _showStartupTraySection;
    [ObservableProperty] private bool _showAppearanceSection = true;
    [ObservableProperty] private bool _showNotificationsSection;
    [ObservableProperty] private bool _showPacksSection;
    [ObservableProperty] private bool _showDriversUpdatesSection;
    [ObservableProperty] private bool _showBackupDataSection;
    [ObservableProperty] private bool _showTroubleshootingSection;
    [ObservableProperty] private bool _showAboutSection;
    [ObservableProperty] private bool _showNoSearchResults;

    // Accent & Theme state
    [ObservableProperty] private string _customAccentHex = "#DCE1EA";

    // Startup & Tray
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _startMinimizedToTray;
    [ObservableProperty] private bool _minimizeToTray;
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
    [ObservableProperty] private string _roamingAppDataDirectory = ProfileStorageService.DefaultRoamingDataDirectory;
    [ObservableProperty] private string _packsDirectory = ControllerPackService.DefaultPacksRoot;
    [ObservableProperty] private string _driversDirectory = DriverManagerService.DefaultDriversDirectory;
    [ObservableProperty] private string _cacheStatusMessage = "Packs and driver installers are stored centrally in %AppData%\\DSFlow\\ (zero files next to DSFlow.exe).";
    [ObservableProperty] private string _troubleshootingStatus = "Ready — use these actions if a controller or virtual gamepad needs a clean reset.";

    // Driver Manager update state
    [ObservableProperty] private bool _isCheckingDriverUpdates;
    [ObservableProperty] private string _driverSectionStatus = "Managed Windows virtual gamepad & controller drivers.";

    // Auto-Updater properties
    [ObservableProperty] private bool _autoCheckUpdatesOnStartup = true;
    [ObservableProperty] private string _currentVersionText = "v1.5.0";
    [ObservableProperty] private bool _isCheckingUpdates;
    [ObservableProperty] private bool _isDownloadingUpdate;
    [ObservableProperty] private double _downloadProgressPercent;
    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private string _latestVersionText = "v1.5.0";
    [ObservableProperty] private string _releaseNotesSummary = string.Empty;
    [ObservableProperty] private string _updateStatusMessage = "Up to date";

    public SettingsViewModel(IpcClientService ipc, ThemeService themeService)
    {
        _ipc = ipc;
        _themeService = themeService;

        foreach (var t in ThemeService.AvailableThemes)
            ThemeOptions.Add(new ThemeOptionItem(t));

        LoadFromSettings();
        UpdateVisibleSections();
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
            CustomAccentHex = ResolveActiveAccentHex(s);
            StorageDirectory = _ipc.StorageDirectory;

            SyncAccentSwatches(s.CustomAccentSwatches);
            SyncAppearanceSelection(s.Theme, CustomAccentHex);
            UpdateRegistryHint();
            RefreshUpdateStatus();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static string ResolveActiveAccentHex(AppSettings s)
    {
        if (s.Accent == AppAccentId.Custom && !string.IsNullOrWhiteSpace(s.CustomAccentHex))
            return s.CustomAccentHex;

        return s.Accent switch
        {
            AppAccentId.IceBlue => "#7AA8E8",
            AppAccentId.MutedEmerald => "#5CC491",
            AppAccentId.WarmAmber => "#E0A458",
            _ => "#DCE1EA"
        };
    }

    private void SyncAccentSwatches(List<ColorSwatchItem>? swatches)
    {
        var src = swatches is { Count: > 0 } ? swatches : ColorSwatchItem.CreateDefaultAccents();
        AccentSwatches.Clear();
        foreach (var sw in src)
        {
            AccentSwatches.Add(new AccentSwatchViewModel(sw.Clone()));
        }
    }

    private void PersistAccentSwatches()
    {
        _ipc.Settings.CustomAccentSwatches = AccentSwatches.Select(s => s.Model.Clone()).ToList();
        _ipc.PushAppSettings();
    }

    [RelayCommand]
    private void SelectCategory(SettingsCategory category)
    {
        SelectedCategory = category;
        if (!string.IsNullOrEmpty(SearchQuery))
            SearchQuery = string.Empty;
        UpdateVisibleSections();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchQuery = string.Empty;
    }

    partial void OnSelectedCategoryChanged(SettingsCategory value) => UpdateVisibleSections();
    partial void OnSearchQueryChanged(string value) => UpdateVisibleSections();

    private void UpdateVisibleSections()
    {
        string q = (SearchQuery ?? string.Empty).Trim();
        IsSearching = q.Length > 0;

        if (!IsSearching)
        {
            ShowStartupTraySection = SelectedCategory == SettingsCategory.StartupTray;
            ShowAppearanceSection = SelectedCategory == SettingsCategory.AppearanceStyle;
            ShowNotificationsSection = SelectedCategory == SettingsCategory.NotificationsOverlay;
            ShowPacksSection = SelectedCategory == SettingsCategory.ControllerPacks;
            ShowDriversUpdatesSection = SelectedCategory == SettingsCategory.DriversUpdates;
            ShowBackupDataSection = SelectedCategory == SettingsCategory.BackupData;
            ShowTroubleshootingSection = SelectedCategory == SettingsCategory.Troubleshooting;
            ShowAboutSection = SelectedCategory == SettingsCategory.About;
            ShowNoSearchResults = false;
            return;
        }

        ShowStartupTraySection = Matches(q, "startup windows tray minimized close background profile reset exit ram");
        ShowAppearanceSection = Matches(q, "appearance theme style oled slate graphite porcelain light dark accent color swatch picker hex");
        ShowNotificationsSection = Matches(q, "notifications overlay toast battery low critical full charge corner fullscreen");
        ShowPacksSection = Matches(q, "controller packs playstation xbox nintendo switch download vector");
        ShowDriversUpdatesSection = Matches(q, "drivers vigembus hidhide bthps3 updates github version check release");
        ShowBackupDataSection = Matches(q, "backup data appdata folder cache clear storage profiles roaming");
        ShowTroubleshootingSection = Matches(q, "troubleshooting reset vigem scan controllers gyro calibrate ghost disconnect");
        ShowAboutSection = Matches(q, "about dsflow dualsenseflow version contributors suzuka009");

        ShowNoSearchResults = !(ShowStartupTraySection || ShowAppearanceSection || ShowNotificationsSection ||
                                ShowPacksSection || ShowDriversUpdatesSection || ShowBackupDataSection ||
                                ShowTroubleshootingSection || ShowAboutSection);
    }

    private static bool Matches(string query, string keywords)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return terms.All(term => keywords.Contains(term, StringComparison.OrdinalIgnoreCase));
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

    private void SyncAppearanceSelection(AppThemeId activeTheme, string activeHex)
    {
        foreach (var item in ThemeOptions)
            item.IsSelected = item.Id == activeTheme;

        foreach (var sw in AccentSwatches)
            sw.IsSelected = string.Equals(sw.Hex, activeHex, StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void SelectTheme(AppThemeId themeId)
    {
        _themeService.SetTheme(themeId);
        SyncAppearanceSelection(_themeService.CurrentTheme, CustomAccentHex);
    }

    [RelayCommand]
    private void ApplyAccentSwatch(AccentSwatchViewModel? swatch)
    {
        if (swatch is null) return;
        CustomAccentHex = swatch.Hex;
        _themeService.SetCustomAccent(swatch.Hex);
        SyncAppearanceSelection(_themeService.CurrentTheme, CustomAccentHex);
    }

    [RelayCommand]
    private void AddCustomAccentSwatch()
    {
        var dlg = new ColorPickerDialog(CustomAccentHex, "Add Custom Accent Swatch", showNameInput: true, initialName: "Custom Accent")
        {
            Owner = Application.Current?.MainWindow
        };

        if (dlg.ShowDialog() == true)
        {
            var newModel = new ColorSwatchItem
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Name = dlg.SwatchName,
                Hex = dlg.SelectedHex
            };
            var vmItem = new AccentSwatchViewModel(newModel);
            AccentSwatches.Add(vmItem);
            CustomAccentHex = dlg.SelectedHex;
            _themeService.SetCustomAccent(dlg.SelectedHex);
            PersistAccentSwatches();
            SyncAppearanceSelection(_themeService.CurrentTheme, CustomAccentHex);
        }
    }

    [RelayCommand]
    private void EditAccentSwatch(AccentSwatchViewModel? swatch)
    {
        if (swatch is null) return;
        var dlg = new ColorPickerDialog(swatch.Hex, $"Edit Accent — {swatch.Name}", showNameInput: true, initialName: swatch.Name)
        {
            Owner = Application.Current?.MainWindow
        };

        if (dlg.ShowDialog() == true)
        {
            swatch.Model.Name = dlg.SwatchName;
            swatch.Model.Hex = dlg.SelectedHex;
            swatch.SyncFromModel();
            CustomAccentHex = dlg.SelectedHex;
            _themeService.SetCustomAccent(dlg.SelectedHex);
            PersistAccentSwatches();
            SyncAppearanceSelection(_themeService.CurrentTheme, CustomAccentHex);
        }
    }

    [RelayCommand]
    private void DeleteAccentSwatch(AccentSwatchViewModel? swatch)
    {
        if (swatch is null || AccentSwatches.Count <= 1) return;
        AccentSwatches.Remove(swatch);
        PersistAccentSwatches();
        SyncAppearanceSelection(_themeService.CurrentTheme, CustomAccentHex);
    }

    public void ReorderAccentSwatch(AccentSwatchViewModel source, AccentSwatchViewModel target)
    {
        int oldIdx = AccentSwatches.IndexOf(source);
        int newIdx = AccentSwatches.IndexOf(target);
        if (oldIdx < 0 || newIdx < 0 || oldIdx == newIdx) return;

        AccentSwatches.Move(oldIdx, newIdx);
        PersistAccentSwatches();
    }

    [RelayCommand]
    private void ResetAccentSwatches()
    {
        SyncAccentSwatches(ColorSwatchItem.CreateDefaultAccents());
        CustomAccentHex = AccentSwatches[0].Hex;
        _themeService.SetAccent(AppAccentId.MonochromeSilver);
        PersistAccentSwatches();
        SyncAppearanceSelection(_themeService.CurrentTheme, CustomAccentHex);
    }

    [RelayCommand]
    private void OpenRoamingAppDataFolder()
    {
        OpenFolderSafe(RoamingAppDataDirectory);
    }

    [RelayCommand]
    private void OpenProfilesFolder()
    {
        OpenFolderSafe(StorageDirectory);
    }

    [RelayCommand]
    private void ClearCachedDriverInstallers()
    {
        var (filesDeleted, freedMb) = _ipc.ClearCachedDriverInstallers();
        CacheStatusMessage = filesDeleted > 0
            ? $"Cleared {filesDeleted} cached installer file(s) ({freedMb:0.00} MB freed) from %AppData%\\DSFlow\\Drivers\\."
            : "Driver installer cache is already clean (0 files to remove).";
    }

    [RelayCommand]
    private void ExportBackup()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export DSFlow Profiles & Settings Backup",
            Filter = "DSFlow Backup (*.json)|*.json|All Files (*.*)|*.*",
            FileName = "dsflow-backup.json",
            DefaultExt = ".json"
        };

        if (dlg.ShowDialog() != true) return;

        string? json = _ipc.ExportBackupJson();
        if (string.IsNullOrWhiteSpace(json))
        {
            CacheStatusMessage = "Could not export backup (daemon unavailable).";
            return;
        }

        try
        {
            File.WriteAllText(dlg.FileName, json);
            CacheStatusMessage = $"Exported all profiles and settings to {dlg.FileName}.";
        }
        catch (Exception ex)
        {
            CacheStatusMessage = $"Export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ImportBackup()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import DSFlow or NovaDock Backup",
            Filter = "DSFlow / NovaDock Backup (*.json)|*.json|All Files (*.*)|*.*",
            DefaultExt = ".json"
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            string json = File.ReadAllText(dlg.FileName);
            var (ok, message) = _ipc.ImportBackupJson(json);
            CacheStatusMessage = message;
            if (ok)
            {
                LoadFromSettings();
            }
        }
        catch (Exception ex)
        {
            CacheStatusMessage = $"Import failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ScanControllersNow()
    {
        _ipc.TriggerRescan();
        TroubleshootingStatus = "Triggered USB & Bluetooth HID controller rescan.";
    }

    [RelayCommand]
    private void ResetAllVirtualControllers()
    {
        _ipc.DisconnectAllVirtualControllers();
        TroubleshootingStatus = "Disconnected all virtual ViGEm controllers cleanly (0 ghost controllers active).";
    }

    [RelayCommand]
    private void RetryViGEmDetection()
    {
        _ipc.RetryViGEmDetection();
        TroubleshootingStatus = _ipc.Telemetry.ViGEmDriverInstalled
            ? "ViGEmBus driver detected and ready."
            : _ipc.Telemetry.ViGEmDriverMessage;
    }

    [RelayCommand]
    private void RecalibrateGyroNow()
    {
        _ipc.BeginGyroCalibration();
        TroubleshootingStatus = "Started 120-frame gyro zero-bias calibration. Keep controller flat and still.";
    }

    private static void OpenFolderSafe(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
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
    private void OpenDriverReleases(string driverId)
    {
        if (string.IsNullOrWhiteSpace(driverId)) return;
        string? url = DriverItems.FirstOrDefault(d => string.Equals(d.Id, driverId, StringComparison.OrdinalIgnoreCase))?.ReleasesPageUrl;
        if (string.IsNullOrWhiteSpace(url))
            url = DriverCatalog.FindById(driverId)?.ReleasesPageUrl;
        if (string.IsNullOrWhiteSpace(url)) return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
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
    partial void OnLowBatteryThresholdPercentChanged(int value)
    {
        if (CriticalBatteryThresholdPercent > value)
            CriticalBatteryThresholdPercent = value;
        PersistSettings();
    }
    partial void OnCriticalBatteryThresholdPercentChanged(int value)
    {
        // The critical level can't sit above the low level; show what will actually be saved
        if (value > LowBatteryThresholdPercent)
            CriticalBatteryThresholdPercent = LowBatteryThresholdPercent;
        else
            PersistSettings();
    }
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
