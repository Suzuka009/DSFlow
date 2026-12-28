using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Profiles;

/// <summary>
/// Curated built-in profiles shipped on first launch.
/// The default active profile always starts with Continuous RGB Rainbow Cycle enabled.
/// </summary>
public static class ProfilePresets
{
    public const string DefaultProfileId = "default-rainbow";

    public static List<ControllerProfile> CreateDefaults() =>
    [
        new ControllerProfile
        {
            Id = DefaultProfileId,
            Name = "Default (Rainbow Flow)",
            Description = "Continuous smooth RGB lightbar cycling, Xbox 360 emulation, and natural triggers.",
            IsBuiltIn = true,
            EmulationMode = VirtualControllerMode.Xbox360,
            Lighting = new LightingSettings
            {
                Mode = LedMode.RainbowCycle,
                CycleSpeed = 0.18,
                Brightness = 90,
                Saturation = 100,
                PlayerLedPreset = PlayerLedPreset.Player1,
                PlayerLedBrightness = LedBrightnessLevel.High,
                MuteLedMode = MuteLedMode.Off
            },
            LeftTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Off },
            RightTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Off },
            Haptics = new HapticsSettings { MasterIntensityPercent = 100, ForwardEmulatedRumble = true },
            Sticks = new StickDeadzoneSettings { LeftDeadzone = 0.08, RightDeadzone = 0.08 },
            Touchpad = new TouchpadSettings { EnableTouchpadMouse = false },
            Gyro = new GyroSettings { OutputMode = GyroOutputMode.Off, ActivationMode = GyroActivationMode.HoldL2 }
        },

        new ControllerProfile
        {
            Id = "fps-competitive",
            Name = "FPS Competitive",
            Description = "Hair-trigger R2 snap, Gyro-to-Mouse while aiming (L2), tight stick deadzones, and fast RGB flow.",
            IsBuiltIn = true,
            EmulationMode = VirtualControllerMode.Xbox360,
            Lighting = new LightingSettings
            {
                Mode = LedMode.RainbowCycle,
                CycleSpeed = 0.40,
                Brightness = 85,
                Saturation = 100,
                PlayerLedPreset = PlayerLedPreset.Player1,
                MuteLedMode = MuteLedMode.Off
            },
            LeftTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Rigid, StartPosition = 1, Strength = 3 },
            RightTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Sectional, StartPosition = 2, EndPosition = 4, Strength = 6 },
            Haptics = new HapticsSettings { MasterIntensityPercent = 70, ForwardEmulatedRumble = true },
            Sticks = new StickDeadzoneSettings { LeftDeadzone = 0.05, RightDeadzone = 0.05 },
            Touchpad = new TouchpadSettings { EnableTouchpadMouse = false },
            Gyro = new GyroSettings { OutputMode = GyroOutputMode.Mouse, ActivationMode = GyroActivationMode.HoldL2, SensitivityX = 1.15, SensitivityY = 1.0 }
        },

        new ControllerProfile
        {
            Id = "racing-sim",
            Name = "Racing Sim",
            Description = "Progressive brake resistance on L2, smooth throttle feedback on R2, and battery-aware LEDs.",
            IsBuiltIn = true,
            EmulationMode = VirtualControllerMode.Xbox360,
            Lighting = new LightingSettings
            {
                Mode = LedMode.RainbowCycle,
                CycleSpeed = 0.14,
                Brightness = 85,
                Saturation = 100,
                PlayerLedPreset = PlayerLedPreset.Player2,
                MuteLedMode = MuteLedMode.Off
            },
            LeftTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Slope, StartPosition = 1, EndPosition = 9, Strength = 2, SecondaryStrength = 8 },
            RightTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Rigid, StartPosition = 0, Strength = 3 },
            Haptics = new HapticsSettings { MasterIntensityPercent = 100, ForwardEmulatedRumble = true },
            Sticks = new StickDeadzoneSettings { LeftDeadzone = 0.04, RightDeadzone = 0.08 },
            Touchpad = new TouchpadSettings { EnableTouchpadMouse = false },
            Gyro = new GyroSettings { OutputMode = GyroOutputMode.Off }
        },

        new ControllerProfile
        {
            Id = "desktop-couch",
            Name = "Desktop & Couch",
            Description = "Touchpad Windows mouse enabled with slow ambient rainbow glow and emulation off.",
            IsBuiltIn = true,
            EmulationMode = VirtualControllerMode.Off,
            EmulationTarget = EmulationTargetMode.Off,
            Lighting = new LightingSettings
            {
                Mode = LedMode.RainbowCycle,
                CycleSpeed = 0.07,
                Brightness = 65,
                Saturation = 95,
                PlayerLedPreset = PlayerLedPreset.Off,
                MuteLedMode = MuteLedMode.Off
            },
            LeftTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Off },
            RightTrigger = new TriggerConfig { Mode = AdaptiveTriggerMode.Off },
            Haptics = new HapticsSettings { MasterIntensityPercent = 80, ForwardEmulatedRumble = false },
            Sticks = new StickDeadzoneSettings { LeftDeadzone = 0.10, RightDeadzone = 0.10 },
            Touchpad = new TouchpadSettings
            {
                EnableTouchpadMouse = true,
                Sensitivity = 1.1,
                TapToClick = true,
                TwoFingerTapRightClick = true,
                TwoFingerScroll = true
            },
            Gyro = new GyroSettings { OutputMode = GyroOutputMode.Off },
            Remapper = DualSenseFlow.Core.Remapping.RemapperProfileConfig.CreateDesktopMousePreset()
        }
    ];
}
