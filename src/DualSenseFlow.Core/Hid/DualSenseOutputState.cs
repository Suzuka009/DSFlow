namespace DualSenseFlow.Core.Hid;

public enum ConnectionType
{
    Disconnected = 0,
    Usb = 1,
    Bluetooth = 2
}

public enum MuteLedMode : byte
{
    Off = 0,
    Solid = 1,
    Pulsing = 2
}

public enum LedBrightnessLevel : byte
{
    High = 0,
    Medium = 1,
    Low = 2
}

/// <summary>
/// Selective update flags indicating which controller hardware subsystems should be committed
/// in a given HID output report. Leaving trigger and rumble flags unset during periodic RGB
/// ticks ensures DualSense firmware preserves active adaptive trigger effects and motor states.
/// </summary>
[Flags]
public enum OutputDirtyFlags : uint
{
    None = 0,
    Rumble = 1 << 0,
    RightTrigger = 1 << 1,
    LeftTrigger = 1 << 2,
    Lightbar = 1 << 3,
    PlayerLeds = 1 << 4,
    MuteLed = 1 << 5,
    LedBrightness = 1 << 6,
    LightbarSetup = 1 << 7,
    Attenuation = 1 << 8,
    ReleaseLeds = 1 << 9,

    Triggers = LeftTrigger | RightTrigger,
    AllProfileFeatures = Rumble | LeftTrigger | RightTrigger | Lightbar | PlayerLeds | MuteLed | LedBrightness | Attenuation
}

/// <summary>
/// Full cached hardware output state for a DualSense controller.
/// Preserves every subsystem's last configured values so independent RGB ticks,
/// rumble callbacks, and adaptive trigger edits never clobber one another.
/// </summary>
public sealed class DualSenseOutputState
{
    public byte MotorLeft { get; set; }
    public byte MotorRight { get; set; }
    public bool UseImprovedRumble { get; set; } = true;
    public byte RumbleAttenuation { get; set; }     // 0 (max) .. 7 (min)
    public byte TriggerAttenuation { get; set; }    // 0 (max) .. 7 (min)

    public byte LightbarRed { get; set; }
    public byte LightbarGreen { get; set; }
    public byte LightbarBlue { get; set; }

    public byte PlayerLedsMask { get; set; } = DualSenseConstants.PlayerLedMask1;
    public bool PlayerLedsInstant { get; set; } = true;
    public LedBrightnessLevel LedBrightness { get; set; } = LedBrightnessLevel.High;
    public MuteLedMode MuteLed { get; set; } = MuteLedMode.Off;
    public byte LightbarSetup { get; set; } = DualSenseConstants.LightbarSetupLightOut;

    /// <summary>
    /// Cached 11-byte native adaptive trigger command for L2 (mode + 10 parameter bytes).
    /// </summary>
    public byte[] LeftTriggerData { get; } = CreateOffTrigger();

    /// <summary>
    /// Cached 11-byte native adaptive trigger command for R2 (mode + 10 parameter bytes).
    /// </summary>
    public byte[] RightTriggerData { get; } = CreateOffTrigger();

    public uint HostTimestamp { get; set; }

    private static byte[] CreateOffTrigger()
    {
        var data = new byte[11];
        data[0] = 0x05; // TriggerEffectType.Off
        return data;
    }

    public void SetLeftTrigger(ReadOnlySpan<byte> data11)
    {
        if (data11.Length != 11)
            throw new ArgumentException("Trigger data must be 11 bytes.", nameof(data11));
        data11.CopyTo(LeftTriggerData);
    }

    public void SetRightTrigger(ReadOnlySpan<byte> data11)
    {
        if (data11.Length != 11)
            throw new ArgumentException("Trigger data must be 11 bytes.", nameof(data11));
        data11.CopyTo(RightTriggerData);
    }

    public DualSenseOutputState Clone()
    {
        var copy = new DualSenseOutputState
        {
            MotorLeft = MotorLeft,
            MotorRight = MotorRight,
            UseImprovedRumble = UseImprovedRumble,
            RumbleAttenuation = RumbleAttenuation,
            TriggerAttenuation = TriggerAttenuation,
            LightbarRed = LightbarRed,
            LightbarGreen = LightbarGreen,
            LightbarBlue = LightbarBlue,
            PlayerLedsMask = PlayerLedsMask,
            PlayerLedsInstant = PlayerLedsInstant,
            LedBrightness = LedBrightness,
            MuteLed = MuteLed,
            LightbarSetup = LightbarSetup,
            HostTimestamp = HostTimestamp
        };
        LeftTriggerData.CopyTo(copy.LeftTriggerData, 0);
        RightTriggerData.CopyTo(copy.RightTriggerData, 0);
        return copy;
    }
}
