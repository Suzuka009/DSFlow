using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

public sealed partial class LightingViewModel : ObservableObject
{
    private readonly IpcClientService _ipc;
    private bool _isLoading;

    public IReadOnlyList<LedMode> AvailableLedModes { get; } = Enum.GetValues<LedMode>();
    public IReadOnlyList<PlayerLedPreset> AvailablePlayerLedPresets { get; } = Enum.GetValues<PlayerLedPreset>();
    public IReadOnlyList<LedBrightnessLevel> AvailableLedBrightnessLevels { get; } = Enum.GetValues<LedBrightnessLevel>();
    public IReadOnlyList<MuteLedMode> AvailableMuteLedModes { get; } = Enum.GetValues<MuteLedMode>();

    [ObservableProperty] private LedMode _selectedLedMode = LedMode.RainbowCycle;
    [ObservableProperty] private double _cycleSpeed = 0.18;
    [ObservableProperty] private double _brightness = 90.0;
    [ObservableProperty] private double _saturation = 100.0;

    [ObservableProperty] private byte _staticRed = 0;
    [ObservableProperty] private byte _staticGreen = 120;
    [ObservableProperty] private byte _staticBlue = 255;
    [ObservableProperty] private string _staticHexColor = "#0078FF";

    [ObservableProperty] private RgbColor _livePreviewColor = RgbColor.PlayStationBlue;
    [ObservableProperty] private string _liveHexColor = "#0078FF";
    [ObservableProperty] private bool _isRgbPaused;

    [ObservableProperty] private PlayerLedPreset _selectedPlayerLedPreset = PlayerLedPreset.Player1;
    [ObservableProperty] private bool _playerLed1;
    [ObservableProperty] private bool _playerLed2;
    [ObservableProperty] private bool _playerLed3;
    [ObservableProperty] private bool _playerLed4;
    [ObservableProperty] private bool _playerLed5;
    [ObservableProperty] private LedBrightnessLevel _selectedPlayerLedBrightness = LedBrightnessLevel.High;
    [ObservableProperty] private bool _playerLedsInstant = true;

    [ObservableProperty] private MuteLedMode _selectedMuteLedMode = MuteLedMode.Off;

    public bool ShowSpeedControl => SelectedLedMode is LedMode.RainbowCycle or LedMode.Breathing;
    public bool ShowSaturationControl => SelectedLedMode == LedMode.RainbowCycle;
    public bool ShowStaticColorPicker => SelectedLedMode is LedMode.Static or LedMode.Breathing;
    public bool ShowCustomPlayerLedToggles => SelectedPlayerLedPreset == PlayerLedPreset.Custom;

    public LightingViewModel(IpcClientService ipc)
    {
        _ipc = ipc;
        LoadFromActiveProfile();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var l = _ipc.ActiveProfile.Lighting;
            SelectedLedMode = l.Mode;
            CycleSpeed = l.CycleSpeed;
            Brightness = l.Brightness;
            Saturation = l.Saturation;
            StaticRed = l.StaticRed;
            StaticGreen = l.StaticGreen;
            StaticBlue = l.StaticBlue;
            StaticHexColor = new RgbColor(l.StaticRed, l.StaticGreen, l.StaticBlue).ToHex();

            SelectedPlayerLedPreset = l.PlayerLedPreset;
            ApplyMaskToLedBooleans(l.ResolvePlayerLedMask());
            SelectedPlayerLedBrightness = l.PlayerLedBrightness;
            PlayerLedsInstant = l.PlayerLedsInstant;
            SelectedMuteLedMode = l.MuteLedMode;

            RefreshLivePreview();
            NotifyVisibilityHelpers();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void RefreshLivePreview()
    {
        var c = _ipc.Telemetry.LiveLightbarColor;
        LivePreviewColor = c;
        LiveHexColor = c.ToHex();
        IsRgbPaused = _ipc.Telemetry.IsRgbPaused;
    }

    private void NotifyVisibilityHelpers()
    {
        OnPropertyChanged(nameof(ShowSpeedControl));
        OnPropertyChanged(nameof(ShowSaturationControl));
        OnPropertyChanged(nameof(ShowStaticColorPicker));
        OnPropertyChanged(nameof(ShowCustomPlayerLedToggles));
    }

    private void PushLightingToDaemon()
    {
        if (_isLoading) return;
        var l = _ipc.ActiveProfile.Lighting;
        l.Mode = SelectedLedMode;
        l.CycleSpeed = CycleSpeed;
        l.Brightness = Brightness;
        l.Saturation = Saturation;
        l.StaticRed = StaticRed;
        l.StaticGreen = StaticGreen;
        l.StaticBlue = StaticBlue;
        l.PlayerLedPreset = SelectedPlayerLedPreset;
        l.CustomPlayerLedMask = BuildCustomLedMask();
        l.PlayerLedBrightness = SelectedPlayerLedBrightness;
        l.PlayerLedsInstant = PlayerLedsInstant;
        l.MuteLedMode = SelectedMuteLedMode;

        _ipc.PushActiveProfile();
        RefreshLivePreview();
    }

    partial void OnSelectedLedModeChanged(LedMode value)
    {
        NotifyVisibilityHelpers();
        PushLightingToDaemon();
    }

    partial void OnCycleSpeedChanged(double value) => PushLightingToDaemon();
    partial void OnBrightnessChanged(double value) => PushLightingToDaemon();
    partial void OnSaturationChanged(double value) => PushLightingToDaemon();

    partial void OnStaticRedChanged(byte value)
    {
        if (!_isLoading) StaticHexColor = new RgbColor(StaticRed, StaticGreen, StaticBlue).ToHex();
        PushLightingToDaemon();
    }

    partial void OnStaticGreenChanged(byte value)
    {
        if (!_isLoading) StaticHexColor = new RgbColor(StaticRed, StaticGreen, StaticBlue).ToHex();
        PushLightingToDaemon();
    }

    partial void OnStaticBlueChanged(byte value)
    {
        if (!_isLoading) StaticHexColor = new RgbColor(StaticRed, StaticGreen, StaticBlue).ToHex();
        PushLightingToDaemon();
    }

    partial void OnSelectedPlayerLedPresetChanged(PlayerLedPreset value)
    {
        NotifyVisibilityHelpers();
        if (!_isLoading && value != PlayerLedPreset.Custom)
        {
            _isLoading = true;
            _ipc.ActiveProfile.Lighting.PlayerLedPreset = value;
            ApplyMaskToLedBooleans(_ipc.ActiveProfile.Lighting.ResolvePlayerLedMask());
            _isLoading = false;
        }
        PushLightingToDaemon();
    }

    partial void OnPlayerLed1Changed(bool value) => OnCustomPlayerLedBitToggled();
    partial void OnPlayerLed2Changed(bool value) => OnCustomPlayerLedBitToggled();
    partial void OnPlayerLed3Changed(bool value) => OnCustomPlayerLedBitToggled();
    partial void OnPlayerLed4Changed(bool value) => OnCustomPlayerLedBitToggled();
    partial void OnPlayerLed5Changed(bool value) => OnCustomPlayerLedBitToggled();

    private void OnCustomPlayerLedBitToggled()
    {
        if (_isLoading) return;
        if (SelectedPlayerLedPreset != PlayerLedPreset.Custom)
        {
            _isLoading = true;
            SelectedPlayerLedPreset = PlayerLedPreset.Custom;
            _isLoading = false;
            NotifyVisibilityHelpers();
        }
        PushLightingToDaemon();
    }

    partial void OnSelectedPlayerLedBrightnessChanged(LedBrightnessLevel value) => PushLightingToDaemon();
    partial void OnPlayerLedsInstantChanged(bool value) => PushLightingToDaemon();
    partial void OnSelectedMuteLedModeChanged(MuteLedMode value) => PushLightingToDaemon();

    private void ApplyMaskToLedBooleans(byte mask)
    {
        PlayerLed1 = (mask & (1 << 0)) != 0;
        PlayerLed2 = (mask & (1 << 1)) != 0;
        PlayerLed3 = (mask & (1 << 2)) != 0;
        PlayerLed4 = (mask & (1 << 3)) != 0;
        PlayerLed5 = (mask & (1 << 4)) != 0;
    }

    private byte BuildCustomLedMask()
    {
        byte mask = 0;
        if (PlayerLed1) mask |= 1 << 0;
        if (PlayerLed2) mask |= 1 << 1;
        if (PlayerLed3) mask |= 1 << 2;
        if (PlayerLed4) mask |= 1 << 3;
        if (PlayerLed5) mask |= 1 << 4;
        return mask;
    }

    [RelayCommand]
    private void TogglePauseRgb()
    {
        IsRgbPaused = _ipc.ToggleRgbPause();
    }

    [RelayCommand]
    private void ApplyColorSwatch(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;
        string clean = hex.TrimStart('#');
        if (clean.Length != 6) return;

        if (byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
            byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
            byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out byte b))
        {
            _isLoading = true;
            StaticRed = r;
            StaticGreen = g;
            StaticBlue = b;
            StaticHexColor = $"#{clean.ToUpperInvariant()}";
            if (SelectedLedMode is not (LedMode.Static or LedMode.Breathing))
            {
                SelectedLedMode = LedMode.Static;
            }
            _isLoading = false;
            NotifyVisibilityHelpers();
            PushLightingToDaemon();
        }
    }

    [RelayCommand]
    private void ActivateRainbowCycle()
    {
        if (IsRgbPaused)
            IsRgbPaused = _ipc.ToggleRgbPause();
        SelectedLedMode = LedMode.RainbowCycle;
    }
}
