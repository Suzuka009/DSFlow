using System.Buffers.Binary;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Builds Sony DualSense HID output packets for both USB (Report ID 0x02)
/// and Bluetooth (Report ID 0x31, 78 bytes with sequence nibble, tag 0x10, and 0xA2-seeded CRC-32).
/// </summary>
public static class DualSenseReportBuilder
{
    /// <summary>
    /// Builds an output report from the cached <see cref="DualSenseOutputState"/> applying ONLY
    /// the specified <paramref name="dirtyFlags"/> in the controller's valid_flag bitfields.
    /// Cached payload bytes are always populated cleanly so combined updates never drop state.
    /// </summary>
    public static byte[] BuildOutputReport(
        ConnectionType connectionType,
        DualSenseOutputState state,
        OutputDirtyFlags dirtyFlags,
        ref byte bluetoothSequenceNumber,
        int usbReportLength = DualSenseConstants.OutputReportMinSizeUsb)
    {
        int size = connectionType == ConnectionType.Bluetooth
            ? DualSenseConstants.OutputReportSizeBt
            : Math.Max(DualSenseConstants.OutputReportMinSizeUsb, usbReportLength);

        var packet = new byte[size];
        WriteOutputReport(packet, connectionType, state, dirtyFlags, ref bluetoothSequenceNumber, usbReportLength);
        return packet;
    }

    /// <summary>
    /// Zero-allocation report writer that encodes directly into a caller-owned reusable buffer.
    /// Returns the exact number of bytes to write to the HID stream.
    /// </summary>
    public static int WriteOutputReport(
        Span<byte> destination,
        ConnectionType connectionType,
        DualSenseOutputState state,
        OutputDirtyFlags dirtyFlags,
        ref byte bluetoothSequenceNumber,
        int usbReportLength = DualSenseConstants.OutputReportMinSizeUsb)
    {
        if (connectionType == ConnectionType.Bluetooth)
        {
            const int size = DualSenseConstants.OutputReportSizeBt;
            var packet = destination[..size];
            packet.Clear();
            packet[0] = DualSenseConstants.OutputReportIdBt;
            packet[1] = (byte)((bluetoothSequenceNumber & 0x0F) << 4);
            bluetoothSequenceNumber = (byte)((bluetoothSequenceNumber + 1) & 0x0F);
            packet[2] = DualSenseConstants.BtOutputTag;

            WriteCommonPayload(packet.Slice(3, DualSenseConstants.CommonOutputPayloadSize), state, dirtyFlags);
            BluetoothCrc32.SignBluetoothOutputReport(packet);
            return size;
        }
        else
        {
            int size = Math.Max(DualSenseConstants.OutputReportMinSizeUsb, usbReportLength);
            var packet = destination[..size];
            packet.Clear();
            packet[0] = DualSenseConstants.OutputReportIdUsb;

            WriteCommonPayload(packet.Slice(1, DualSenseConstants.CommonOutputPayloadSize), state, dirtyFlags);
            return size;
        }
    }

    /// <summary>
    /// Writes the 47-byte common output payload shared by USB (offset 1) and Bluetooth (offset 3).
    /// </summary>
    public static void WriteCommonPayload(
        Span<byte> common,
        DualSenseOutputState state,
        OutputDirtyFlags dirtyFlags)
    {
        if (common.Length < DualSenseConstants.CommonOutputPayloadSize)
            throw new ArgumentException("Common payload span must be at least 47 bytes.", nameof(common));

        byte flag0 = 0;
        byte flag1 = 0;
        byte flag2 = 0;

        // Rumble / Haptics motors
        if ((dirtyFlags & OutputDirtyFlags.Rumble) != 0)
        {
            flag0 |= DualSenseConstants.ValidFlag0CompatibleVibration | DualSenseConstants.ValidFlag0HapticsSelect;
            if (state.UseImprovedRumble)
            {
                flag2 |= DualSenseConstants.ValidFlag2CompatibleVibration2;
            }
        }
        common[DualSenseConstants.OffsetMotorRight] = state.MotorRight;
        common[DualSenseConstants.OffsetMotorLeft] = state.MotorLeft;

        // Adaptive Triggers: ONLY set enable bits when explicitly dirty so RGB ticks
        // never click, stall, or overwrite active hardware trigger effects.
        if ((dirtyFlags & OutputDirtyFlags.RightTrigger) != 0)
        {
            flag0 |= DualSenseConstants.ValidFlag0RightTriggerMotorEnable;
        }
        state.RightTriggerData.AsSpan().CopyTo(common.Slice(DualSenseConstants.OffsetRightTrigger, 11));

        if ((dirtyFlags & OutputDirtyFlags.LeftTrigger) != 0)
        {
            flag0 |= DualSenseConstants.ValidFlag0LeftTriggerMotorEnable;
        }
        state.LeftTriggerData.AsSpan().CopyTo(common.Slice(DualSenseConstants.OffsetLeftTrigger, 11));

        // Mute button LED
        if ((dirtyFlags & OutputDirtyFlags.MuteLed) != 0)
        {
            flag1 |= DualSenseConstants.ValidFlag1MicMuteLedControlEnable;
        }
        common[DualSenseConstants.OffsetMuteButtonLed] = (byte)state.MuteLed;

        // Host timestamp
        BinaryPrimitives.WriteUInt32LittleEndian(
            common.Slice(DualSenseConstants.OffsetHostTimestamp, 4),
            state.HostTimestamp);

        // Motor / Trigger attenuation
        if ((dirtyFlags & OutputDirtyFlags.Attenuation) != 0)
        {
            flag1 |= DualSenseConstants.ValidFlag1VibrationAttenuationEnable;
        }
        common[DualSenseConstants.OffsetReduceMotorPower] =
            (byte)((state.RumbleAttenuation & 0x07) | ((state.TriggerAttenuation & 0x07) << 4));

        // Lightbar setup (one-shot LightOut on connect cancels default BT startup fade pulse)
        if ((dirtyFlags & OutputDirtyFlags.LightbarSetup) != 0)
        {
            flag2 |= DualSenseConstants.ValidFlag2LightbarSetupControlEnable;
            common[DualSenseConstants.OffsetLightbarSetup] = state.LightbarSetup;
        }

        // Release LEDs (used only on clean exit if user resets LEDs)
        if ((dirtyFlags & OutputDirtyFlags.ReleaseLeds) != 0)
        {
            flag1 |= DualSenseConstants.ValidFlag1ReleaseLeds;
        }

        // Player & Mic LED brightness dimming (0=High, 1=Medium, 2=Low)
        if ((dirtyFlags & OutputDirtyFlags.LedBrightness) != 0)
        {
            flag2 |= DualSenseConstants.ValidFlag2LedBrightnessControlEnable;
        }
        common[DualSenseConstants.OffsetLedBrightness] = (byte)state.LedBrightness;

        // 5 White Player Indicator LEDs under the touchpad
        if ((dirtyFlags & OutputDirtyFlags.PlayerLeds) != 0)
        {
            flag1 |= DualSenseConstants.ValidFlag1PlayerIndicatorControlEnable;
        }
        byte playerMask = (byte)(state.PlayerLedsMask & 0x1F);
        if (state.PlayerLedsInstant)
        {
            playerMask |= DualSenseConstants.PlayerLedInstantBit;
        }
        common[DualSenseConstants.OffsetPlayerLeds] = playerMask;

        // RGB Lightbar
        if ((dirtyFlags & OutputDirtyFlags.Lightbar) != 0)
        {
            flag1 |= DualSenseConstants.ValidFlag1LightbarControlEnable;
        }
        common[DualSenseConstants.OffsetLightbarRed] = state.LightbarRed;
        common[DualSenseConstants.OffsetLightbarGreen] = state.LightbarGreen;
        common[DualSenseConstants.OffsetLightbarBlue] = state.LightbarBlue;

        common[DualSenseConstants.OffsetValidFlag0] = flag0;
        common[DualSenseConstants.OffsetValidFlag1] = flag1;
        common[DualSenseConstants.OffsetValidFlag2] = flag2;
    }
}
