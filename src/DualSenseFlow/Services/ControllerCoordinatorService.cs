using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Lighting;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Services;

/// <summary>
/// Central application orchestrator tying together HID, RGB cycling, Adaptive Triggers,
/// ViGEm virtual controller emulation, Touchpad/Gyro injection, Profiles, and Low-Battery alerts.
/// </summary>
public sealed class ControllerCoordinatorService : IDisposable
{
    private readonly object _rumbleLock = new();
    private bool _manualRumbleActive;
    private byte _manualLeft;
    private byte _manualRight;
    private bool _lowBatteryNotified;
    private int _lastBatteryPercent = -1;
    private BatteryChargingState _lastChargingState = BatteryChargingState.Unknown;
    private bool _disposed;

    public DualSenseHidService HidService { get; }
    public RgbAnimationService RgbAnimation { get; }
    public ViGEmService ViGEm { get; }
    public TouchpadGyroService TouchpadGyro { get; }
    public ProfileStorageService ProfileStorage { get; }
    public StartupRegistryService StartupRegistry { get; }

    public ControllerProfile ActiveProfile => ProfileStorage.ActiveProfile;
    public AppSettings Settings => ProfileStorage.Settings;

    public event Action<ControllerConnectionInfo>? ConnectionStateChanged;
    public event Action<int, BatteryChargingState>? BatteryUpdated;
    public event Action<int>? LowBatteryAlertTriggered;
    public event Action<ControllerProfile>? ActiveProfileApplied;

    public ControllerCoordinatorService(
        DualSenseHidService hidService,
        RgbAnimationService rgbAnimation,
        ViGEmService viGEm,
        TouchpadGyroService touchpadGyro,
        ProfileStorageService profileStorage,
        StartupRegistryService startupRegistry)
    {
        HidService = hidService;
        RgbAnimation = rgbAnimation;
        ViGEm = viGEm;
        TouchpadGyro = touchpadGyro;
        ProfileStorage = profileStorage;
        StartupRegistry = startupRegistry;

        HidService.ConnectionChanged += OnHidConnectionChanged;
        HidService.InputReceived += OnHidInputReceived;
        ViGEm.GameRumbleReceived += OnViGEmGameRumbleReceived;
    }

    public void Start()
    {
        // Migrate any legacy "DualSenseFlow" startup entry to "DSFlow" and sync state cleanly
        StartupRegistry.MigrateLegacyEntryIfNeeded();
        Settings.StartWithWindows = StartupRegistry.IsStartWithWindowsEnabled();

        // Prime RGB engine with active profile (defaults to Continuous Rainbow Cycle!)
        RgbAnimation.ApplySettings(ActiveProfile.Lighting, forceImmediate: false);
        ViGEm.SetEmulationMode(ActiveProfile.EmulationMode);

        // Start background RGB timer & HID auto-detection immediately (works even when --minimized)
        RgbAnimation.Start();
        HidService.Start();
    }

    private void OnHidConnectionChanged(ControllerConnectionInfo info)
    {
        if (info.IsConnected)
        {
            _lowBatteryNotified = false;
            _lastBatteryPercent = -1;
            _lastChargingState = BatteryChargingState.Unknown;
            TouchpadGyro.Reset();

            if (Settings.AutoApplyProfileOnConnect)
            {
                ApplyActiveProfileToHardware();
            }
            else
            {
                // Still ensure Continuous RGB Rainbow Cycle resumes immediately on reconnect
                RgbAnimation.ApplySettings(ActiveProfile.Lighting, forceImmediate: true);
            }

            ViGEm.SetPhysicalControllerConnected(true);
            ViGEm.SetEmulationMode(ActiveProfile.EmulationMode);
        }
        else
        {
            TouchpadGyro.Reset();
            ViGEm.SetPhysicalControllerConnected(false);
        }

        ConnectionStateChanged?.Invoke(info);
    }

    private void OnHidInputReceived(DualSenseInputState input)
    {
        var profile = ActiveProfile;

        // 1. Touchpad Mouse + Gyro Aiming
        var (gyroStickX, gyroStickY) = TouchpadGyro.ProcessFrame(input, profile.Touchpad, profile.Gyro);

        // 2. Virtual Controller Emulation (Xbox 360 / DS4)
        if (ViGEm.IsVirtualControllerConnected)
        {
            ViGEm.SubmitInput(
                input,
                profile.Sticks,
                gyroStickX,
                gyroStickY,
                suppressTouchpadButton: profile.Touchpad.EnableTouchpadMouse);
        }

        // 3. Battery monitoring & low-battery Windows alert
        if (input.IsFullReport &&
            (input.BatteryPercent != _lastBatteryPercent || input.ChargingState != _lastChargingState))
        {
            _lastBatteryPercent = input.BatteryPercent;
            _lastChargingState = input.ChargingState;

            RgbAnimation.UpdateBatteryInfo(input.BatteryPercent, input.ChargingState);
            BatteryUpdated?.Invoke(input.BatteryPercent, input.ChargingState);

            if (input.ChargingState == BatteryChargingState.Discharging)
            {
                if (Settings.EnableLowBatteryNotifications &&
                    !_lowBatteryNotified &&
                    input.BatteryPercent > 0 &&
                    input.BatteryPercent <= Settings.LowBatteryThresholdPercent)
                {
                    _lowBatteryNotified = true;
                    LowBatteryAlertTriggered?.Invoke(input.BatteryPercent);
                }
            }
            else if (input.ChargingState is BatteryChargingState.Charging or BatteryChargingState.Full ||
                     input.BatteryPercent > Settings.LowBatteryThresholdPercent + 5)
            {
                _lowBatteryNotified = false;
            }
        }
    }

    private void OnViGEmGameRumbleReceived(byte largeMotor, byte smallMotor)
    {
        var haptics = ActiveProfile.Haptics;
        if (!haptics.ForwardEmulatedRumble)
            return;

        lock (_rumbleLock)
        {
            if (_manualRumbleActive)
                return;
        }

        double scale = Math.Clamp(haptics.MasterIntensityPercent / 100.0, 0.0, 1.0);
        byte left = (byte)Math.Clamp((int)Math.Round(largeMotor * scale), 0, 255);
        byte right = (byte)Math.Clamp((int)Math.Round(smallMotor * scale), 0, 255);

        HidService.SetRumble(left, right, haptics.UseImprovedRumble);
    }

    public void SwitchProfile(string profileId)
    {
        if (!ProfileStorage.SetActiveProfile(profileId))
            return;

        ApplyActiveProfileToHardware();
        ViGEm.SetEmulationMode(ActiveProfile.EmulationMode);
        ActiveProfileApplied?.Invoke(ActiveProfile);
    }

    public void ApplyActiveProfileToHardware()
    {
        var profile = ActiveProfile;
        RgbAnimation.ApplySettings(profile.Lighting, forceImmediate: false);
        var initialColor = RgbAnimation.ComputeImmediateColor();

        if (HidService.IsConnected)
        {
            HidService.ApplyProfileHardwareState(profile, initialColor);
        }
    }

    public void ApplyLightingChanges(bool persist = true)
    {
        var lighting = ActiveProfile.Lighting;
        RgbAnimation.ApplySettings(lighting, forceImmediate: true);

        if (HidService.IsConnected)
        {
            HidService.SetPlayerLeds(
                lighting.ResolvePlayerLedMask(),
                lighting.PlayerLedBrightness,
                lighting.PlayerLedsInstant);
            HidService.SetMuteLed(lighting.MuteLedMode);
        }

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyQuickLedPreset(LedMode mode, RgbColor? staticColor = null)
    {
        var lighting = ActiveProfile.Lighting;
        lighting.Mode = mode;
        if (staticColor.HasValue)
        {
            lighting.StaticRed = staticColor.Value.R;
            lighting.StaticGreen = staticColor.Value.G;
            lighting.StaticBlue = staticColor.Value.B;
        }
        if (mode is LedMode.RainbowCycle or LedMode.Breathing)
        {
            RgbAnimation.IsPaused = false;
        }

        ApplyLightingChanges(persist: true);
        ActiveProfileApplied?.Invoke(ActiveProfile);
    }

    public bool ToggleRgbPause() => RgbAnimation.TogglePause();

    public void ApplyLeftTrigger(bool persist = true)
    {
        if (HidService.IsConnected)
            HidService.SetLeftTrigger(ActiveProfile.LeftTrigger);

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyRightTrigger(bool persist = true)
    {
        if (HidService.IsConnected)
            HidService.SetRightTrigger(ActiveProfile.RightTrigger);

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyBothTriggers(bool persist = true)
    {
        if (HidService.IsConnected)
            HidService.SetTriggers(ActiveProfile.LeftTrigger, ActiveProfile.RightTrigger);

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void ApplyHapticsSettings(bool persist = true)
    {
        var h = ActiveProfile.Haptics;
        if (HidService.IsConnected)
        {
            HidService.SetAttenuation(h.RumbleAttenuation, h.TriggerAttenuation);
        }

        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void SetManualTestRumble(byte leftHeavy, byte rightLight)
    {
        lock (_rumbleLock)
        {
            _manualLeft = leftHeavy;
            _manualRight = rightLight;
            _manualRumbleActive = leftHeavy > 0 || rightLight > 0;
        }

        var h = ActiveProfile.Haptics;
        double scale = Math.Clamp(h.MasterIntensityPercent / 100.0, 0.0, 1.0);
        byte scaledL = (byte)Math.Clamp((int)Math.Round(leftHeavy * scale), 0, 255);
        byte scaledR = (byte)Math.Clamp((int)Math.Round(rightLight * scale), 0, 255);
        HidService.SetRumble(scaledL, scaledR, h.UseImprovedRumble, force: true);
    }

    public void StopManualTestRumble()
    {
        lock (_rumbleLock)
        {
            _manualRumbleActive = false;
            _manualLeft = 0;
            _manualRight = 0;
        }
        HidService.SetRumble(0, 0, ActiveProfile.Haptics.UseImprovedRumble, force: true);
    }

    public void SetEmulationMode(VirtualControllerMode mode, bool persist = true)
    {
        ActiveProfile.EmulationMode = mode;
        ViGEm.SetEmulationMode(mode);
        if (persist)
            ProfileStorage.SaveProfile(ActiveProfile);
    }

    public void SaveActiveProfile() => ProfileStorage.SaveProfile(ActiveProfile);

    public void ShutdownCleanly()
    {
        RgbAnimation.Dispose();
        if (Settings.ResetControllerOnExit && HidService.IsConnected)
        {
            HidService.ResetControllerCleanly();
        }
        ViGEm.Dispose();
        HidService.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        HidService.ConnectionChanged -= OnHidConnectionChanged;
        HidService.InputReceived -= OnHidInputReceived;
        ViGEm.GameRumbleReceived -= OnViGEmGameRumbleReceived;
        ShutdownCleanly();
    }
}
