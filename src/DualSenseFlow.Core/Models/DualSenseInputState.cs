namespace DualSenseFlow.Core.Models;

public enum DPadDirection : byte
{
    North = 0,
    NorthEast = 1,
    East = 2,
    SouthEast = 3,
    South = 4,
    SouthWest = 5,
    West = 6,
    NorthWest = 7,
    Neutral = 8
}

public enum BatteryChargingState : byte
{
    Discharging = 0,
    Charging = 1,
    Full = 2,
    NotCharging = 3,
    Error = 4,
    Unknown = 5
}

public readonly record struct TouchPointState(
    bool IsActive,
    byte TrackingId,
    ushort X,
    ushort Y);

/// <summary>
/// Immutable live input snapshot parsed from a DualSense USB (0x01) or Bluetooth (0x31) HID report.
/// </summary>
public readonly record struct DualSenseInputState
{
    // Raw 0..255 analog sticks (128 = center)
    public byte LeftStickX { get; init; }
    public byte LeftStickY { get; init; }
    public byte RightStickX { get; init; }
    public byte RightStickY { get; init; }

    // Analog triggers 0..255
    public byte L2Trigger { get; init; }
    public byte R2Trigger { get; init; }

    // D-Pad & Buttons
    public DPadDirection DPad { get; init; }
    public bool Square { get; init; }
    public bool Cross { get; init; }
    public bool Circle { get; init; }
    public bool Triangle { get; init; }

    public bool L1 { get; init; }
    public bool R1 { get; init; }
    public bool L2Button { get; init; }
    public bool R2Button { get; init; }
    public bool Create { get; init; }
    public bool Options { get; init; }
    public bool L3 { get; init; }
    public bool R3 { get; init; }

    public bool PsButton { get; init; }
    public bool TouchpadClick { get; init; }
    public bool MuteButton { get; init; }

    // DualSense Edge extra buttons
    public bool EdgeFnLeft { get; init; }
    public bool EdgeFnRight { get; init; }
    public bool EdgeBackLeft { get; init; }
    public bool EdgeBackRight { get; init; }

    // Raw signed 16-bit IMU sensors
    public short RawGyroPitch { get; init; }
    public short RawGyroYaw { get; init; }
    public short RawGyroRoll { get; init; }
    public short RawAccelX { get; init; }
    public short RawAccelY { get; init; }
    public short RawAccelZ { get; init; }

    // Calibrated IMU values (degrees/sec for gyro, g for accel)
    public float GyroPitchDps { get; init; }
    public float GyroYawDps { get; init; }
    public float GyroRollDps { get; init; }
    public float AccelXG { get; init; }
    public float AccelYG { get; init; }
    public float AccelZG { get; init; }

    public uint SensorTimestamp { get; init; }

    // Dual-point touchpad (1920 x 1080)
    public TouchPointState Touch0 { get; init; }
    public TouchPointState Touch1 { get; init; }

    // Battery & audio jack status
    public int BatteryPercent { get; init; }
    public BatteryChargingState ChargingState { get; init; }
    public bool HeadphonesConnected { get; init; }
    public bool MicrophoneConnected { get; init; }

    // Metadata
    public bool IsFullReport { get; init; }
    public long ReceivedTimestampTicks { get; init; }

    public bool DPadUp => DPad is DPadDirection.North or DPadDirection.NorthEast or DPadDirection.NorthWest;
    public bool DPadDown => DPad is DPadDirection.South or DPadDirection.SouthEast or DPadDirection.SouthWest;
    public bool DPadLeft => DPad is DPadDirection.West or DPadDirection.NorthWest or DPadDirection.SouthWest;
    public bool DPadRight => DPad is DPadDirection.East or DPadDirection.NorthEast or DPadDirection.SouthEast;

    public static DualSenseInputState Neutral => new()
    {
        LeftStickX = 128,
        LeftStickY = 128,
        RightStickX = 128,
        RightStickY = 128,
        DPad = DPadDirection.Neutral,
        ChargingState = BatteryChargingState.Unknown
    };
}
