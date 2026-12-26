using System.Buffers.Binary;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Parses DualSense HID input reports for USB (0x01, 64 bytes),
/// Bluetooth Enhanced (0x31, 78 bytes), and Bluetooth Short fallback (0x01, 10 bytes).
/// </summary>
public static class DualSenseInputParser
{
    public static bool TryParse(
        ReadOnlySpan<byte> report,
        ConnectionType connectionType,
        ImuCalibration? calibration,
        long timestampTicks,
        out DualSenseInputState state)
    {
        state = DualSenseInputState.Neutral;
        if (report.Length < 10)
            return false;

        byte reportId = report[0];

        // USB Full Report: Report ID 0x01, 64 bytes, common state starts at offset 1
        if (connectionType == ConnectionType.Usb && reportId == DualSenseConstants.InputReportIdUsb && report.Length >= 55)
        {
            state = ParseFullCommon(report[1..], calibration, timestampTicks);
            return true;
        }

        // Bluetooth Enhanced Report: Report ID 0x31, 78 bytes, common state starts at offset 2
        if (connectionType == ConnectionType.Bluetooth && reportId == DualSenseConstants.InputReportIdBt && report.Length >= 56)
        {
            state = ParseFullCommon(report[2..], calibration, timestampTicks);
            return true;
        }

        // Bluetooth Short Report (before Feature Report 0x05 switches to 0x31)
        if (connectionType == ConnectionType.Bluetooth && reportId == DualSenseConstants.InputReportIdBtShort && report.Length >= 10)
        {
            byte b0 = report[5];
            byte b1 = report[6];
            byte b2 = report[7];
            byte dpadRaw = (byte)(b0 & 0x0F);

            state = new DualSenseInputState
            {
                LeftStickX = report[1],
                LeftStickY = report[2],
                RightStickX = report[3],
                RightStickY = report[4],
                L2Trigger = report[8],
                R2Trigger = report[9],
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
                MuteButton = (b2 & 0x04) != 0,
                ChargingState = BatteryChargingState.Unknown,
                IsFullReport = false,
                ReceivedTimestampTicks = timestampTicks
            };
            return true;
        }

        return false;
    }

    private static DualSenseInputState ParseFullCommon(
        ReadOnlySpan<byte> c,
        ImuCalibration? calibration,
        long timestampTicks)
    {
        byte b0 = c[7];
        byte b1 = c[8];
        byte b2 = c[9];
        byte dpadRaw = (byte)(b0 & 0x0F);

        short rawGyroPitch = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(15, 2));
        short rawGyroYaw = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(17, 2));
        short rawGyroRoll = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(19, 2));
        short rawAccelX = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(21, 2));
        short rawAccelY = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(23, 2));
        short rawAccelZ = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(25, 2));
        uint sensorTimestamp = BinaryPrimitives.ReadUInt32LittleEndian(c.Slice(27, 4));

        var cal = calibration ?? ImuCalibration.CreateDefault();
        var (gPitch, gYaw, gRoll) = cal.CalibrateGyro(rawGyroPitch, rawGyroYaw, rawGyroRoll);
        var (aX, aY, aZ) = cal.CalibrateAccel(rawAccelX, rawAccelY, rawAccelZ);

        var touch0 = ParseTouchPoint(c.Slice(32, 4));
        var touch1 = ParseTouchPoint(c.Slice(36, 4));

        byte status0 = c[52];
        byte status1 = c.Length > 53 ? c[53] : (byte)0;
        var (batteryPercent, chargingState) = ParseBattery(status0);

        return new DualSenseInputState
        {
            LeftStickX = c[0],
            LeftStickY = c[1],
            RightStickX = c[2],
            RightStickY = c[3],
            L2Trigger = c[4],
            R2Trigger = c[5],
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
            MuteButton = (b2 & 0x04) != 0,
            EdgeFnLeft = (b2 & 0x10) != 0,
            EdgeFnRight = (b2 & 0x20) != 0,
            EdgeBackLeft = (b2 & 0x40) != 0,
            EdgeBackRight = (b2 & 0x80) != 0,
            RawGyroPitch = rawGyroPitch,
            RawGyroYaw = rawGyroYaw,
            RawGyroRoll = rawGyroRoll,
            RawAccelX = rawAccelX,
            RawAccelY = rawAccelY,
            RawAccelZ = rawAccelZ,
            GyroPitchDps = gPitch,
            GyroYawDps = gYaw,
            GyroRollDps = gRoll,
            AccelXG = aX,
            AccelYG = aY,
            AccelZG = aZ,
            SensorTimestamp = sensorTimestamp,
            Touch0 = touch0,
            Touch1 = touch1,
            BatteryPercent = batteryPercent,
            ChargingState = chargingState,
            HeadphonesConnected = (status1 & 0x01) != 0,
            MicrophoneConnected = (status1 & 0x02) != 0,
            IsFullReport = true,
            ReceivedTimestampTicks = timestampTicks
        };
    }

    private static TouchPointState ParseTouchPoint(ReadOnlySpan<byte> p)
    {
        bool isActive = (p[0] & 0x80) == 0;
        byte id = (byte)(p[0] & 0x7F);
        ushort x = (ushort)(p[1] | ((p[2] & 0x0F) << 8));
        ushort y = (ushort)(((p[2] & 0xF0) >> 4) | (p[3] << 4));
        return new TouchPointState(isActive, id, x, y);
    }

    public static (int Percent, BatteryChargingState State) ParseBattery(byte statusByte)
    {
        int rawLevel = statusByte & 0x0F;
        int chargingNibble = (statusByte & 0xF0) >> 4;

        return chargingNibble switch
        {
            0x0 => (Math.Min(rawLevel * 10 + 5, 100), BatteryChargingState.Discharging),
            0x1 => (Math.Min(rawLevel * 10 + 5, 100), BatteryChargingState.Charging),
            0x2 => (100, BatteryChargingState.Full),
            0xA or 0xB => (0, BatteryChargingState.NotCharging),
            0xF => (0, BatteryChargingState.Error),
            _ => (0, BatteryChargingState.Unknown)
        };
    }
}
