using System.Buffers.Binary;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Unified HID input report parser for Sony DualShock 4 (USB 0x01 / BT 0x11) and
/// Nintendo Switch Pro Controller / Joy-Con L / Joy-Con R (Full Standard 0x30 &amp; Simple 0x3F),
/// plus live state merging for a Combined Joy-Con (L + R) Pair.
/// </summary>
public static class UniversalHidInputParser
{
    public const byte SwitchSubcommandSetInputMode = 0x03;
    public const byte SwitchInputModeFullStandard = 0x30;
    public const byte SwitchSubcommandEnableImu = 0x40;

    /// <summary>
    /// Builds a 49-byte Switch HID subcommand packet to switch the controller into Full 60Hz Standard Input Mode (0x30).
    /// </summary>
    public static byte[] BuildSwitchSetFullReportModePacket(byte counter)
    {
        byte[] pkt = new byte[SwitchSpiColorProtocol.OutputPacketSize];
        pkt[0] = SwitchSpiColorProtocol.OutputReportSubcommand;
        pkt[1] = (byte)(counter & 0x0F);
        pkt[2] = 0x00; pkt[3] = 0x01; pkt[4] = 0x40; pkt[5] = 0x40;
        pkt[6] = 0x00; pkt[7] = 0x01; pkt[8] = 0x40; pkt[9] = 0x40;
        pkt[10] = SwitchSubcommandSetInputMode;
        pkt[11] = SwitchInputModeFullStandard;
        return pkt;
    }

    /// <summary>
    /// Builds a 49-byte Switch HID subcommand packet to enable the 6-axis IMU (Gyroscope + Accelerometer).
    /// </summary>
    public static byte[] BuildSwitchEnableImuPacket(byte counter, bool enable = true)
    {
        byte[] pkt = new byte[SwitchSpiColorProtocol.OutputPacketSize];
        pkt[0] = SwitchSpiColorProtocol.OutputReportSubcommand;
        pkt[1] = (byte)(counter & 0x0F);
        pkt[2] = 0x00; pkt[3] = 0x01; pkt[4] = 0x40; pkt[5] = 0x40;
        pkt[6] = 0x00; pkt[7] = 0x01; pkt[8] = 0x40; pkt[9] = 0x40;
        pkt[10] = SwitchSubcommandEnableImu;
        pkt[11] = enable ? (byte)0x01 : (byte)0x00;
        return pkt;
    }

    /// <summary>
    /// Parses a Sony DualShock 4 USB (0x01) or Bluetooth (0x11) input report into unified DualSenseInputState.
    /// </summary>
    public static bool TryParseDualShock4(ReadOnlySpan<byte> report, ConnectionType connType, long timestampTicks, out DualSenseInputState state)
    {
        state = DualSenseInputState.Neutral;
        if (report.Length < 10)
            return false;

        int offset;
        if (report[0] == 0x01)
        {
            offset = 1;
        }
        else if (report[0] == 0x11 && report.Length >= 12)
        {
            offset = 3;
        }
        else
        {
            return false;
        }

        if (report.Length < offset + 9)
            return false;

        var c = report[offset..];
        byte b0 = c[4];
        byte b1 = c[5];
        byte b2 = c[6];
        byte dpadRaw = (byte)(b0 & 0x0F);

        short gPitch = 0, gYaw = 0, gRoll = 0, aX = 0, aY = 0, aZ = 0;
        int battery = 100;
        var charging = BatteryChargingState.Unknown;

        if (c.Length >= 30)
        {
            gPitch = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(12, 2));
            gYaw = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(14, 2));
            gRoll = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(16, 2));
            aX = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(18, 2));
            aY = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(20, 2));
            aZ = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(22, 2));

            byte status = c[29];
            bool cable = (status & 0x10) != 0;
            int rawLvl = status & 0x0F;
            battery = Math.Clamp(cable ? rawLvl * 10 : Math.Min(rawLvl * 10 + 5, 100), 0, 100);
            charging = cable
                ? (battery >= 100 ? BatteryChargingState.Full : BatteryChargingState.Charging)
                : BatteryChargingState.Discharging;
        }

        state = new DualSenseInputState
        {
            LeftStickX = c[0],
            LeftStickY = c[1],
            RightStickX = c[2],
            RightStickY = c[3],
            L2Trigger = c[7],
            R2Trigger = c[8],
            DPad = dpadRaw <= 7 ? (DPadDirection)dpadRaw : DPadDirection.Neutral,
            Square = (b0 & 0x10) != 0,
            Cross = (b0 & 0x20) != 0,
            Circle = (b0 & 0x40) != 0,
            Triangle = (b0 & 0x80) != 0,
            L1 = (b1 & 0x01) != 0,
            R1 = (b1 & 0x02) != 0,
            L2Button = (b1 & 0x04) != 0,
            R2Button = (b1 & 0x08) != 0,
            Create = (b1 & 0x10) != 0,
            Options = (b1 & 0x20) != 0,
            L3 = (b1 & 0x40) != 0,
            R3 = (b1 & 0x80) != 0,
            PsButton = (b2 & 0x01) != 0,
            TouchpadClick = (b2 & 0x02) != 0,
            RawGyroPitch = gPitch,
            RawGyroYaw = gYaw,
            RawGyroRoll = gRoll,
            RawAccelX = aX,
            RawAccelY = aY,
            RawAccelZ = aZ,
            GyroPitchDps = gPitch / 16.0f,
            GyroYawDps = gYaw / 16.0f,
            GyroRollDps = gRoll / 16.0f,
            AccelXG = aX / 8192.0f,
            AccelYG = aY / 8192.0f,
            AccelZG = aZ / 8192.0f,
            BatteryPercent = battery,
            ChargingState = charging,
            IsFullReport = c.Length >= 30,
            ReceivedTimestampTicks = timestampTicks
        };
        return true;
    }

    /// <summary>
    /// Parses Nintendo Switch Pro Controller, Joy-Con (L), or Joy-Con (R) input reports
    /// (Full Standard Mode 0x30 / 0x21 with 12-bit analog sticks + 6-axis IMU, or Simple Mode 0x3F).
    /// </summary>
    public static bool TryParseNintendoSwitch(
        ReadOnlySpan<byte> report,
        ControllerHardwareType hwType,
        long timestampTicks,
        out DualSenseInputState state)
    {
        state = DualSenseInputState.Neutral;
        if (report.Length < 12)
            return false;

        byte reportId = report[0];

        // Full Standard Input Report (0x30) or Subcommand Reply containing standard input (0x21)
        if (reportId is 0x30 or 0x21 && report.Length >= 12)
        {
            byte battByte = report[2];
            int battLevel = (battByte >> 5) & 0x07; // 0=empty, 1=crit, 2=low, 3=med, 4=full
            bool isCharging = ((battByte >> 4) & 0x01) != 0;
            int battPct = battLevel switch
            {
                >= 4 => 100,
                3 => 75,
                2 => 50,
                1 => 20,
                _ => 5
            };
            var chargeState = isCharging
                ? (battPct >= 100 ? BatteryChargingState.Full : BatteryChargingState.Charging)
                : BatteryChargingState.Discharging;

            byte btnRight = report[3];  // Y(0), X(1), B(2), A(3), SR(4), SL(5), R(6), ZR(7)
            byte btnShared = report[4]; // Minus(0), Plus(1), RStick(2), LStick(3), Home(4), Capture(5)
            byte btnLeft = report[5];   // Down(0), Up(1), Right(2), Left(3), SR(4), SL(5), L(6), ZL(7)

            // 12-bit packed analog sticks (bytes 6..8 = Left, bytes 9..11 = Right)
            int rawLx = report[6] | ((report[7] & 0x0F) << 8);
            int rawLy = (report[7] >> 4) | (report[8] << 4);
            int rawRx = report[9] | ((report[10] & 0x0F) << 8);
            int rawRy = (report[10] >> 4) | (report[11] << 4);

            byte lx = hwType == ControllerHardwareType.SwitchJoyConRight ? (byte)128 : ScaleSwitch12BitAxis(rawLx, invert: false);
            byte ly = hwType == ControllerHardwareType.SwitchJoyConRight ? (byte)128 : ScaleSwitch12BitAxis(rawLy, invert: true);
            byte rx = hwType == ControllerHardwareType.SwitchJoyConLeft ? (byte)128 : ScaleSwitch12BitAxis(rawRx, invert: false);
            byte ry = hwType == ControllerHardwareType.SwitchJoyConLeft ? (byte)128 : ScaleSwitch12BitAxis(rawRy, invert: true);

            bool dDown = (btnLeft & 0x01) != 0;
            bool dUp = (btnLeft & 0x02) != 0;
            bool dRight = (btnLeft & 0x04) != 0;
            bool dLeft = (btnLeft & 0x08) != 0;

            // Optional 6-axis IMU sample (starts at byte 13 in 0x30 reports)
            short aX = 0, aY = 0, aZ = 0, gRoll = 0, gPitch = 0, gYaw = 0;
            if (reportId == 0x30 && report.Length >= 25)
            {
                aX = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(13, 2));
                aY = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(15, 2));
                aZ = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(17, 2));
                gRoll = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(19, 2));
                gPitch = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(21, 2));
                gYaw = BinaryPrimitives.ReadInt16LittleEndian(report.Slice(23, 2));
            }

            bool zl = (btnLeft & 0x80) != 0;
            bool zr = (btnRight & 0x80) != 0;

            state = new DualSenseInputState
            {
                LeftStickX = lx,
                LeftStickY = ly,
                RightStickX = rx,
                RightStickY = ry,
                L2Trigger = zl ? (byte)255 : (byte)0,
                R2Trigger = zr ? (byte)255 : (byte)0,
                DPad = ResolveDPad(dUp, dDown, dLeft, dRight),
                // Canonical face button slots: Square=Y, Cross=B, Circle=A, Triangle=X
                Square = (btnRight & 0x01) != 0,
                Triangle = (btnRight & 0x02) != 0,
                Cross = (btnRight & 0x04) != 0,
                Circle = (btnRight & 0x08) != 0,
                L1 = (btnLeft & 0x40) != 0,
                R1 = (btnRight & 0x40) != 0,
                L2Button = zl,
                R2Button = zr,
                Create = (btnShared & 0x01) != 0,   // Minus
                Options = (btnShared & 0x02) != 0,  // Plus
                R3 = (btnShared & 0x04) != 0,
                L3 = (btnShared & 0x08) != 0,
                PsButton = (btnShared & 0x10) != 0, // Home
                MuteButton = (btnShared & 0x20) != 0, // Capture
                RawGyroPitch = gPitch,
                RawGyroYaw = gYaw,
                RawGyroRoll = gRoll,
                RawAccelX = aX,
                RawAccelY = aY,
                RawAccelZ = aZ,
                GyroPitchDps = gPitch * 0.061035f,
                GyroYawDps = gYaw * 0.061035f,
                GyroRollDps = gRoll * 0.061035f,
                AccelXG = aX / 4096.0f,
                AccelYG = aY / 4096.0f,
                AccelZG = aZ / 4096.0f,
                BatteryPercent = battPct,
                ChargingState = chargeState,
                IsFullReport = true,
                ReceivedTimestampTicks = timestampTicks
            };
            return true;
        }

        // Simple HID Mode (0x3F — 12 bytes) before full 0x30 mode activates
        if (reportId == 0x3F && report.Length >= 12)
        {
            byte b0 = report[1];
            byte b1 = report[2];
            byte hat = report[3];
            ushort sx = BinaryPrimitives.ReadUInt16LittleEndian(report.Slice(4, 2));
            ushort sy = BinaryPrimitives.ReadUInt16LittleEndian(report.Slice(6, 2));
            ushort rx16 = BinaryPrimitives.ReadUInt16LittleEndian(report.Slice(8, 2));
            ushort ry16 = BinaryPrimitives.ReadUInt16LittleEndian(report.Slice(10, 2));

            state = new DualSenseInputState
            {
                LeftStickX = hwType == ControllerHardwareType.SwitchJoyConRight ? (byte)128 : (byte)(sx >> 8),
                LeftStickY = hwType == ControllerHardwareType.SwitchJoyConRight ? (byte)128 : (byte)(sy >> 8),
                RightStickX = hwType == ControllerHardwareType.SwitchJoyConLeft ? (byte)128 : (byte)(rx16 >> 8),
                RightStickY = hwType == ControllerHardwareType.SwitchJoyConLeft ? (byte)128 : (byte)(ry16 >> 8),
                DPad = hat <= 7 ? (DPadDirection)hat : DPadDirection.Neutral,
                Cross = (b0 & 0x01) != 0,
                Circle = (b0 & 0x02) != 0,
                Square = (b0 & 0x04) != 0,
                Triangle = (b0 & 0x08) != 0,
                L1 = (b0 & 0x10) != 0,
                R1 = (b0 & 0x20) != 0,
                L2Button = (b0 & 0x40) != 0,
                R2Button = (b0 & 0x80) != 0,
                L2Trigger = (b0 & 0x40) != 0 ? (byte)255 : (byte)0,
                R2Trigger = (b0 & 0x80) != 0 ? (byte)255 : (byte)0,
                Create = (b1 & 0x01) != 0,
                Options = (b1 & 0x02) != 0,
                L3 = (b1 & 0x04) != 0,
                R3 = (b1 & 0x08) != 0,
                PsButton = (b1 & 0x10) != 0,
                MuteButton = (b1 & 0x20) != 0,
                IsFullReport = false,
                ReceivedTimestampTicks = timestampTicks
            };
            return true;
        }

        return false;
    }

    /// <summary>
    /// Combines independent Left Joy-Con and Right Joy-Con states into a single unified dual-stick player input.
    /// </summary>
    public static DualSenseInputState MergeJoyConPair(in DualSenseInputState left, in DualSenseInputState right)
    {
        int batt = left.IsFullReport && right.IsFullReport
            ? Math.Min(left.BatteryPercent, right.BatteryPercent)
            : left.IsFullReport ? left.BatteryPercent : right.BatteryPercent;

        var charge = left.ChargingState == BatteryChargingState.Charging || right.ChargingState == BatteryChargingState.Charging
            ? BatteryChargingState.Charging
            : left.ChargingState != BatteryChargingState.Unknown ? left.ChargingState : right.ChargingState;

        // Prefer Right Joy-Con IMU for aiming when available, falling back to Left
        bool useRightImu = right.IsFullReport && (right.RawGyroPitch != 0 || right.RawGyroYaw != 0 || right.RawAccelZ != 0);

        return new DualSenseInputState
        {
            LeftStickX = left.LeftStickX,
            LeftStickY = left.LeftStickY,
            RightStickX = right.RightStickX,
            RightStickY = right.RightStickY,
            L2Trigger = left.L2Trigger,
            R2Trigger = right.R2Trigger,
            DPad = left.DPad,
            Square = right.Square,
            Cross = right.Cross,
            Circle = right.Circle,
            Triangle = right.Triangle,
            L1 = left.L1,
            R1 = right.R1,
            L2Button = left.L2Button,
            R2Button = right.R2Button,
            Create = left.Create,
            Options = right.Options,
            L3 = left.L3,
            R3 = right.R3,
            PsButton = right.PsButton,
            MuteButton = left.MuteButton,
            RawGyroPitch = useRightImu ? right.RawGyroPitch : left.RawGyroPitch,
            RawGyroYaw = useRightImu ? right.RawGyroYaw : left.RawGyroYaw,
            RawGyroRoll = useRightImu ? right.RawGyroRoll : left.RawGyroRoll,
            RawAccelX = useRightImu ? right.RawAccelX : left.RawAccelX,
            RawAccelY = useRightImu ? right.RawAccelY : left.RawAccelY,
            RawAccelZ = useRightImu ? right.RawAccelZ : left.RawAccelZ,
            GyroPitchDps = useRightImu ? right.GyroPitchDps : left.GyroPitchDps,
            GyroYawDps = useRightImu ? right.GyroYawDps : left.GyroYawDps,
            GyroRollDps = useRightImu ? right.GyroRollDps : left.GyroRollDps,
            AccelXG = useRightImu ? right.AccelXG : left.AccelXG,
            AccelYG = useRightImu ? right.AccelYG : left.AccelYG,
            AccelZG = useRightImu ? right.AccelZG : left.AccelZG,
            BatteryPercent = batt,
            ChargingState = charge,
            IsFullReport = left.IsFullReport || right.IsFullReport,
            ReceivedTimestampTicks = Math.Max(left.ReceivedTimestampTicks, right.ReceivedTimestampTicks)
        };
    }

    private static byte ScaleSwitch12BitAxis(int raw12, bool invert)
    {
        // Typical Nintendo Switch stick range is ~600..3500 centered around ~2048
        double norm = Math.Clamp((raw12 - 2048.0) / 1450.0, -1.0, 1.0);
        if (invert) norm = -norm;
        return (byte)Math.Clamp((int)Math.Round((norm + 1.0) * 127.5), 0, 255);
    }

    public static DPadDirection ResolveDPad(bool up, bool down, bool left, bool right) =>
        (up, down, left, right) switch
        {
            (true, false, false, false) => DPadDirection.North,
            (true, false, false, true) => DPadDirection.NorthEast,
            (false, false, false, true) => DPadDirection.East,
            (false, true, false, true) => DPadDirection.SouthEast,
            (false, true, false, false) => DPadDirection.South,
            (false, true, true, false) => DPadDirection.SouthWest,
            (false, false, true, false) => DPadDirection.West,
            (true, false, true, false) => DPadDirection.NorthWest,
            _ => DPadDirection.Neutral
        };
}
