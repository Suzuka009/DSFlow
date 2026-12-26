using System.Buffers.Binary;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class DualSenseReportTests
{
    [Fact]
    public void UsbOutputReport_RgbTick_NeverSetsTriggerOrRumbleValidFlags()
    {
        var state = new DualSenseOutputState
        {
            MotorLeft = 180,
            MotorRight = 95,
            LightbarRed = 12,
            LightbarGreen = 210,
            LightbarBlue = 255,
            PlayerLedsMask = DualSenseConstants.PlayerLedMask2,
            MuteLed = MuteLedMode.Solid
        };
        state.SetRightTrigger(TriggerEffectEncoder.Encode(new TriggerConfig
        {
            Mode = AdaptiveTriggerMode.Sectional,
            StartPosition = 3,
            EndPosition = 6,
            Strength = 7
        }));

        byte btSeq = 0;
        byte[] packet = DualSenseReportBuilder.BuildOutputReport(
            ConnectionType.Usb, state, OutputDirtyFlags.Lightbar, ref btSeq);

        Assert.Equal(48, packet.Length);
        Assert.Equal(DualSenseConstants.OutputReportIdUsb, packet[0]);

        // CRITICAL stability invariant: flag0 must be 0 so triggers & rumble are NEVER reset during RGB ticks!
        Assert.Equal(0x00, packet[1 + DualSenseConstants.OffsetValidFlag0]);
        Assert.Equal(DualSenseConstants.ValidFlag1LightbarControlEnable, packet[1 + DualSenseConstants.OffsetValidFlag1]);
        Assert.Equal(0x00, packet[1 + DualSenseConstants.OffsetValidFlag2]);

        // RGB channels written at exact USB offsets (45, 46, 47)
        Assert.Equal(12, packet[1 + DualSenseConstants.OffsetLightbarRed]);
        Assert.Equal(210, packet[1 + DualSenseConstants.OffsetLightbarGreen]);
        Assert.Equal(255, packet[1 + DualSenseConstants.OffsetLightbarBlue]);

        // Cached trigger & motor payload bytes remain intact in buffer
        Assert.Equal(TriggerEffectEncoder.ModeWeapon, packet[1 + DualSenseConstants.OffsetRightTrigger]);
        Assert.Equal(180, packet[1 + DualSenseConstants.OffsetMotorLeft]);
        Assert.Equal(95, packet[1 + DualSenseConstants.OffsetMotorRight]);
    }

    [Fact]
    public void BluetoothOutputReport_78Bytes_HasRollingSeqTag0x10AndValidCrc32()
    {
        var state = new DualSenseOutputState
        {
            LightbarRed = 255,
            LightbarGreen = 64,
            LightbarBlue = 128
        };

        byte btSeq = 5;
        byte[] packet = DualSenseReportBuilder.BuildOutputReport(
            ConnectionType.Bluetooth, state, OutputDirtyFlags.Lightbar, ref btSeq);

        Assert.Equal(78, packet.Length);
        Assert.Equal(DualSenseConstants.OutputReportIdBt, packet[0]);
        Assert.Equal((byte)(5 << 4), packet[1]);
        Assert.Equal(DualSenseConstants.BtOutputTag, packet[2]);
        Assert.Equal((byte)6, btSeq); // Incremented modulo 16

        // Common payload starts at offset 3 on BT
        Assert.Equal(0x00, packet[3 + DualSenseConstants.OffsetValidFlag0]);
        Assert.Equal(DualSenseConstants.ValidFlag1LightbarControlEnable, packet[3 + DualSenseConstants.OffsetValidFlag1]);
        Assert.Equal(255, packet[3 + DualSenseConstants.OffsetLightbarRed]);
        Assert.Equal(64, packet[3 + DualSenseConstants.OffsetLightbarGreen]);
        Assert.Equal(128, packet[3 + DualSenseConstants.OffsetLightbarBlue]);

        Assert.True(BluetoothCrc32.VerifyReport(DualSenseConstants.BtOutputCrcSeed, packet));
    }

    [Theory]
    [InlineData(ConnectionType.Usb, 0x01, 64, 1)]
    [InlineData(ConnectionType.Bluetooth, 0x31, 78, 2)]
    public void InputParser_ParsesFullUsbAndBluetoothReportsAccurately(
        ConnectionType conn, byte reportId, int length, int baseOffset)
    {
        byte[] report = new byte[length];
        report[0] = reportId;
        report[baseOffset + 0] = 200; // LX
        report[baseOffset + 1] = 50;  // LY
        report[baseOffset + 2] = 10;  // RX
        report[baseOffset + 3] = 240; // RY
        report[baseOffset + 4] = 120; // L2
        report[baseOffset + 5] = 255; // R2
        report[baseOffset + 7] = 0x20 | 0x02; // Cross + DPad East
        report[baseOffset + 8] = 0x01 | 0x20; // L1 + Options
        report[baseOffset + 9] = 0x01 | 0x02; // PS + TouchpadClick

        // Gyro Pitch = 500, Accel Z = 8192 (1.0g nominal)
        BinaryPrimitives.WriteInt16LittleEndian(report.AsSpan(baseOffset + 15, 2), 500);
        BinaryPrimitives.WriteInt16LittleEndian(report.AsSpan(baseOffset + 25, 2), 8192);

        // Touch0 active at X=960 (0x3C0), Y=540 (0x21C)
        report[baseOffset + 32] = 0x07; // active (bit7=0), trackingId=7
        report[baseOffset + 33] = 0xC0; // x_lo
        report[baseOffset + 34] = (byte)(0x03 | ((0x21C & 0x0F) << 4)); // x_hi | y_lo
        report[baseOffset + 35] = (byte)(0x21C >> 4); // y_hi

        // Battery: Charging (0x1 << 4) | level 7 => min(7*10+5, 100) = 75%
        report[baseOffset + 52] = 0x17;

        bool parsed = DualSenseInputParser.TryParse(report, conn, ImuCalibration.CreateDefault(), 12345, out var state);

        Assert.True(parsed);
        Assert.True(state.IsFullReport);
        Assert.Equal(200, state.LeftStickX);
        Assert.Equal(50, state.LeftStickY);
        Assert.Equal(120, state.L2Trigger);
        Assert.Equal(255, state.R2Trigger);
        Assert.Equal(DPadDirection.East, state.DPad);
        Assert.True(state.Cross);
        Assert.True(state.L1);
        Assert.True(state.Options);
        Assert.True(state.PsButton);
        Assert.True(state.TouchpadClick);
        Assert.True(state.Touch0.IsActive);
        Assert.Equal((byte)7, state.Touch0.TrackingId);
        Assert.Equal((ushort)960, state.Touch0.X);
        Assert.Equal((ushort)540, state.Touch0.Y);
        Assert.Equal(75, state.BatteryPercent);
        Assert.Equal(BatteryChargingState.Charging, state.ChargingState);
        Assert.InRange(state.AccelZG, 0.99f, 1.01f);
    }
}
