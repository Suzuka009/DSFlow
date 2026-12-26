using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Services;

namespace DualSenseFlow.ViewModels;

/// <summary>
/// Per-trigger reactive editor bound independently for L2 or R2.
/// </summary>
public sealed partial class TriggerEditorViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private bool _isLoading;

    public string Title { get; }
    public IReadOnlyList<AdaptiveTriggerMode> AvailableModes { get; } = Enum.GetValues<AdaptiveTriggerMode>();

    [ObservableProperty] private AdaptiveTriggerMode _mode = AdaptiveTriggerMode.Off;
    [ObservableProperty] private int _startPosition = 2;
    [ObservableProperty] private int _endPosition = 6;
    [ObservableProperty] private int _strength = 6;
    [ObservableProperty] private int _secondaryStrength = 5;
    [ObservableProperty] private int _frequency = 20;
    [ObservableProperty] private int _period = 2;
    [ObservableProperty] private int _firstFoot = 2;
    [ObservableProperty] private int _secondFoot = 5;

    public bool ShowStartPosition => Mode != AdaptiveTriggerMode.Off;
    public bool ShowEndPosition => Mode is AdaptiveTriggerMode.Slope or AdaptiveTriggerMode.Sectional or AdaptiveTriggerMode.Bow or AdaptiveTriggerMode.Machine or AdaptiveTriggerMode.Galloping;
    public bool ShowStrength => Mode is AdaptiveTriggerMode.Rigid or AdaptiveTriggerMode.Slope or AdaptiveTriggerMode.Sectional or AdaptiveTriggerMode.Bow or AdaptiveTriggerMode.AutomaticGun or AdaptiveTriggerMode.Machine;
    public bool ShowSecondaryStrength => Mode is AdaptiveTriggerMode.Slope or AdaptiveTriggerMode.Bow or AdaptiveTriggerMode.Machine;
    public bool ShowFrequency => Mode is AdaptiveTriggerMode.AutomaticGun or AdaptiveTriggerMode.Machine or AdaptiveTriggerMode.Galloping;
    public bool ShowPeriod => Mode == AdaptiveTriggerMode.Machine;
    public bool ShowGallopFeet => Mode == AdaptiveTriggerMode.Galloping;

    public string StrengthLabel => Mode switch
    {
        AdaptiveTriggerMode.Slope => "Start Strength",
        AdaptiveTriggerMode.AutomaticGun => "Vibration Amplitude",
        AdaptiveTriggerMode.Machine => "Amplitude A",
        _ => "Resistance Force"
    };

    public string SecondaryStrengthLabel => Mode switch
    {
        AdaptiveTriggerMode.Slope => "End Strength",
        AdaptiveTriggerMode.Bow => "Snap-Back Force",
        AdaptiveTriggerMode.Machine => "Amplitude B",
        _ => "Secondary Force"
    };

    public TriggerEditorViewModel(string title, Action onChanged)
    {
        Title = title;
        _onChanged = onChanged;
    }

    public void LoadFrom(TriggerConfig config)
    {
        _isLoading = true;
        try
        {
            Mode = config.Mode;
            StartPosition = config.StartPosition;
            EndPosition = config.EndPosition;
            Strength = config.Strength;
            SecondaryStrength = config.SecondaryStrength;
            Frequency = config.Frequency;
            Period = config.Period;
            FirstFoot = config.FirstFoot;
            SecondFoot = config.SecondFoot;
            NotifyModeDependents();
        }
        finally
        {
            _isLoading = false;
        }
    }

    public void WriteTo(TriggerConfig target)
    {
        target.Mode = Mode;
        target.StartPosition = StartPosition;
        target.EndPosition = EndPosition;
        target.Strength = Strength;
        target.SecondaryStrength = SecondaryStrength;
        target.Frequency = Frequency;
        target.Period = Period;
        target.FirstFoot = FirstFoot;
        target.SecondFoot = SecondFoot;
    }

    private void NotifyModeDependents()
    {
        OnPropertyChanged(nameof(ShowStartPosition));
        OnPropertyChanged(nameof(ShowEndPosition));
        OnPropertyChanged(nameof(ShowStrength));
        OnPropertyChanged(nameof(ShowSecondaryStrength));
        OnPropertyChanged(nameof(ShowFrequency));
        OnPropertyChanged(nameof(ShowPeriod));
        OnPropertyChanged(nameof(ShowGallopFeet));
        OnPropertyChanged(nameof(StrengthLabel));
        OnPropertyChanged(nameof(SecondaryStrengthLabel));
    }

    partial void OnModeChanged(AdaptiveTriggerMode value)
    {
        NotifyModeDependents();
        if (!_isLoading) _onChanged();
    }

    partial void OnStartPositionChanged(int value)
    {
        if (!_isLoading)
        {
            if (EndPosition <= value && value < 9) EndPosition = value + 1;
            _onChanged();
        }
    }

    partial void OnEndPositionChanged(int value) { if (!_isLoading) _onChanged(); }
    partial void OnStrengthChanged(int value) { if (!_isLoading) _onChanged(); }
    partial void OnSecondaryStrengthChanged(int value) { if (!_isLoading) _onChanged(); }
    partial void OnFrequencyChanged(int value) { if (!_isLoading) _onChanged(); }
    partial void OnPeriodChanged(int value) { if (!_isLoading) _onChanged(); }
    partial void OnFirstFootChanged(int value) { if (!_isLoading) _onChanged(); }
    partial void OnSecondFootChanged(int value) { if (!_isLoading) _onChanged(); }
}

public sealed partial class TriggersViewModel : ObservableObject
{
    private readonly ControllerCoordinatorService _coordinator;
    private bool _isLoading;

    public TriggerEditorViewModel LeftTrigger { get; }
    public TriggerEditorViewModel RightTrigger { get; }
    public IReadOnlyList<TriggerPreset> Presets => TriggerPresets.All;

    [ObservableProperty] private bool _linkTriggers;

    // Haptics & Rumble controls
    [ObservableProperty] private double _masterIntensityPercent = 100;
    [ObservableProperty] private int _rumbleAttenuation;
    [ObservableProperty] private int _triggerAttenuation;
    [ObservableProperty] private bool _useImprovedRumble = true;
    [ObservableProperty] private bool _forwardEmulatedRumble = true;

    [ObservableProperty] private int _testLeftMotor;
    [ObservableProperty] private int _testRightMotor;

    public TriggersViewModel(ControllerCoordinatorService coordinator)
    {
        _coordinator = coordinator;
        LeftTrigger = new TriggerEditorViewModel("Left Trigger (L2)", OnLeftTriggerEdited);
        RightTrigger = new TriggerEditorViewModel("Right Trigger (R2)", OnRightTriggerEdited);
        LoadFromActiveProfile();
    }

    public void LoadFromActiveProfile()
    {
        _isLoading = true;
        try
        {
            var p = _coordinator.ActiveProfile;
            LeftTrigger.LoadFrom(p.LeftTrigger);
            RightTrigger.LoadFrom(p.RightTrigger);

            MasterIntensityPercent = p.Haptics.MasterIntensityPercent;
            RumbleAttenuation = p.Haptics.RumbleAttenuation;
            TriggerAttenuation = p.Haptics.TriggerAttenuation;
            UseImprovedRumble = p.Haptics.UseImprovedRumble;
            ForwardEmulatedRumble = p.Haptics.ForwardEmulatedRumble;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OnLeftTriggerEdited()
    {
        if (_isLoading) return;
        LeftTrigger.WriteTo(_coordinator.ActiveProfile.LeftTrigger);
        if (LinkTriggers)
        {
            RightTrigger.LoadFrom(_coordinator.ActiveProfile.LeftTrigger);
            RightTrigger.WriteTo(_coordinator.ActiveProfile.RightTrigger);
            _coordinator.ApplyBothTriggers(persist: true);
        }
        else
        {
            _coordinator.ApplyLeftTrigger(persist: true);
        }
    }

    private void OnRightTriggerEdited()
    {
        if (_isLoading) return;
        RightTrigger.WriteTo(_coordinator.ActiveProfile.RightTrigger);
        if (LinkTriggers)
        {
            LeftTrigger.LoadFrom(_coordinator.ActiveProfile.RightTrigger);
            LeftTrigger.WriteTo(_coordinator.ActiveProfile.LeftTrigger);
            _coordinator.ApplyBothTriggers(persist: true);
        }
        else
        {
            _coordinator.ApplyRightTrigger(persist: true);
        }
    }

    [RelayCommand]
    private void ApplyPresetToLeft(TriggerPreset? preset)
    {
        if (preset is null) return;
        LeftTrigger.LoadFrom(preset.Config);
        OnLeftTriggerEdited();
    }

    [RelayCommand]
    private void ApplyPresetToRight(TriggerPreset? preset)
    {
        if (preset is null) return;
        RightTrigger.LoadFrom(preset.Config);
        OnRightTriggerEdited();
    }

    [RelayCommand]
    private void ApplyPresetToBoth(TriggerPreset? preset)
    {
        if (preset is null) return;
        LeftTrigger.LoadFrom(preset.Config);
        RightTrigger.LoadFrom(preset.Config);
        LeftTrigger.WriteTo(_coordinator.ActiveProfile.LeftTrigger);
        RightTrigger.WriteTo(_coordinator.ActiveProfile.RightTrigger);
        _coordinator.ApplyBothTriggers(persist: true);
    }

    [RelayCommand]
    private void ResetBothTriggers()
    {
        var off = new TriggerConfig { Mode = AdaptiveTriggerMode.Off };
        LeftTrigger.LoadFrom(off);
        RightTrigger.LoadFrom(off);
        LeftTrigger.WriteTo(_coordinator.ActiveProfile.LeftTrigger);
        RightTrigger.WriteTo(_coordinator.ActiveProfile.RightTrigger);
        _coordinator.ApplyBothTriggers(persist: true);
    }

    partial void OnMasterIntensityPercentChanged(double value) => SaveHaptics();
    partial void OnRumbleAttenuationChanged(int value) => SaveHaptics();
    partial void OnTriggerAttenuationChanged(int value) => SaveHaptics();
    partial void OnUseImprovedRumbleChanged(bool value) => SaveHaptics();
    partial void OnForwardEmulatedRumbleChanged(bool value) => SaveHaptics();

    private void SaveHaptics()
    {
        if (_isLoading) return;
        var h = _coordinator.ActiveProfile.Haptics;
        h.MasterIntensityPercent = Math.Clamp(MasterIntensityPercent, 0, 100);
        h.RumbleAttenuation = Math.Clamp(RumbleAttenuation, 0, 7);
        h.TriggerAttenuation = Math.Clamp(TriggerAttenuation, 0, 7);
        h.UseImprovedRumble = UseImprovedRumble;
        h.ForwardEmulatedRumble = ForwardEmulatedRumble;
        _coordinator.ApplyHapticsSettings(persist: true);
    }

    partial void OnTestLeftMotorChanged(int value)
    {
        _coordinator.SetManualTestRumble((byte)Math.Clamp(value, 0, 255), (byte)Math.Clamp(TestRightMotor, 0, 255));
    }

    partial void OnTestRightMotorChanged(int value)
    {
        _coordinator.SetManualTestRumble((byte)Math.Clamp(TestLeftMotor, 0, 255), (byte)Math.Clamp(value, 0, 255));
    }

    [RelayCommand]
    private async Task PulseTestRumbleAsync()
    {
        _coordinator.SetManualTestRumble(210, 180);
        await Task.Delay(350);
        _coordinator.SetManualTestRumble((byte)TestLeftMotor, (byte)TestRightMotor);
    }

    [RelayCommand]
    private void StopRumble()
    {
        TestLeftMotor = 0;
        TestRightMotor = 0;
        _coordinator.StopManualTestRumble();
    }
}
