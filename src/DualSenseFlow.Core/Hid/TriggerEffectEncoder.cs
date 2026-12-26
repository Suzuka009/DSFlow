using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Encodes <see cref="TriggerConfig"/> parameters into the native 11-byte Sony DualSense
/// Adaptive Trigger HID motor command format (mode byte + 10 parameter bytes).
/// Uses official 10-zone bit-packed formats (0x05, 0x21, 0x22, 0x23, 0x25, 0x26, 0x27).
/// </summary>
public static class TriggerEffectEncoder
{
    public const byte ModeOff = 0x05;
    public const byte ModeFeedback = 0x21;
    public const byte ModeBow = 0x22;
    public const byte ModeGalloping = 0x23;
    public const byte ModeWeapon = 0x25;
    public const byte ModeVibration = 0x26;
    public const byte ModeMachine = 0x27;

    /// <summary>
    /// Encodes any <see cref="TriggerConfig"/> safely with automatic hardware range clamping
    /// into a freshly allocated 11-byte array.
    /// </summary>
    public static byte[] Encode(TriggerConfig config)
    {
        var buffer = new byte[11];
        Encode(config, buffer);
        return buffer;
    }

    /// <summary>
    /// Encodes a <see cref="TriggerConfig"/> into an 11-byte destination span.
    /// </summary>
    public static void Encode(TriggerConfig config, Span<byte> dest)
    {
        if (dest.Length < 11)
            throw new ArgumentException("Trigger effect buffer must be at least 11 bytes.", nameof(dest));

        dest[..11].Clear();

        switch (config.Mode)
        {
            case AdaptiveTriggerMode.Off:
                WriteOff(dest);
                break;

            case AdaptiveTriggerMode.Rigid:
                WriteFeedback(
                    dest,
                    (byte)Math.Clamp(config.StartPosition, 0, 9),
                    (byte)Math.Clamp(config.Strength, 0, 8));
                break;

            case AdaptiveTriggerMode.Slope:
            {
                byte start = (byte)Math.Clamp(config.StartPosition, 0, 8);
                byte end = (byte)Math.Clamp(config.EndPosition, start + 1, 9);
                byte startStr = (byte)Math.Clamp(config.Strength, 1, 8);
                byte endStr = (byte)Math.Clamp(config.SecondaryStrength, 1, 8);
                WriteSlopeFeedback(dest, start, end, startStr, endStr);
                break;
            }

            case AdaptiveTriggerMode.Sectional:
            {
                byte start = (byte)Math.Clamp(config.StartPosition, 2, 7);
                byte end = (byte)Math.Clamp(config.EndPosition, start + 1, 8);
                byte strength = (byte)Math.Clamp(config.Strength, 0, 8);
                WriteWeapon(dest, start, end, strength);
                break;
            }

            case AdaptiveTriggerMode.Bow:
            {
                byte start = (byte)Math.Clamp(config.StartPosition, 1, 7);
                byte end = (byte)Math.Clamp(config.EndPosition, start + 1, 8);
                byte strength = (byte)Math.Clamp(config.Strength, 1, 8);
                byte snap = (byte)Math.Clamp(config.SecondaryStrength, 1, 8);
                WriteBow(dest, start, end, strength, snap);
                break;
            }

            case AdaptiveTriggerMode.AutomaticGun:
            {
                byte start = (byte)Math.Clamp(config.StartPosition, 0, 9);
                byte amp = (byte)Math.Clamp(config.Strength, 0, 8);
                byte freq = (byte)Math.Clamp(config.Frequency, 0, 255);
                WriteVibration(dest, start, amp, freq);
                break;
            }

            case AdaptiveTriggerMode.Machine:
            {
                byte start = (byte)Math.Clamp(config.StartPosition, 1, 8);
                byte end = (byte)Math.Clamp(config.EndPosition, start + 1, 9);
                byte ampA = (byte)Math.Clamp(config.Strength - 1, 0, 7);
                byte ampB = (byte)Math.Clamp(config.SecondaryStrength - 1, 0, 7);
                byte freq = (byte)Math.Clamp(config.Frequency, 0, 255);
                byte period = (byte)Math.Clamp(config.Period, 0, 255);
                WriteMachine(dest, start, end, ampA, ampB, freq, period);
                break;
            }

            case AdaptiveTriggerMode.Galloping:
            {
                byte start = (byte)Math.Clamp(config.StartPosition, 0, 8);
                byte end = (byte)Math.Clamp(config.EndPosition, start + 1, 9);
                byte firstFoot = (byte)Math.Clamp(config.FirstFoot, 0, 6);
                byte secondFoot = (byte)Math.Clamp(config.SecondFoot, firstFoot + 1, 7);
                byte freq = (byte)Math.Clamp(config.Frequency, 0, 255);
                WriteGalloping(dest, start, end, firstFoot, secondFoot, freq);
                break;
            }

            default:
                WriteOff(dest);
                break;
        }
    }

    public static void WriteOff(Span<byte> dest)
    {
        dest[..11].Clear();
        dest[0] = ModeOff;
    }

    public static void WriteFeedback(Span<byte> dest, byte position, byte strength)
    {
        if (strength == 0 || position > 9)
        {
            WriteOff(dest);
            return;
        }

        byte forceVal = (byte)((Math.Min(strength, (byte)8) - 1) & 0x07);
        uint forceZones = 0;
        ushort activeZones = 0;

        for (int i = position; i < 10; i++)
        {
            forceZones |= (uint)forceVal << (3 * i);
            activeZones |= (ushort)(1 << i);
        }

        dest[0] = ModeFeedback;
        dest[1] = (byte)(activeZones & 0xFF);
        dest[2] = (byte)((activeZones >> 8) & 0xFF);
        dest[3] = (byte)(forceZones & 0xFF);
        dest[4] = (byte)((forceZones >> 8) & 0xFF);
        dest[5] = (byte)((forceZones >> 16) & 0xFF);
        dest[6] = (byte)((forceZones >> 24) & 0xFF);
    }

    public static void WriteSlopeFeedback(
        Span<byte> dest,
        byte startPosition,
        byte endPosition,
        byte startStrength,
        byte endStrength)
    {
        if (startPosition > 8 || endPosition > 9 || endPosition <= startPosition ||
            startStrength < 1 || startStrength > 8 || endStrength < 1 || endStrength > 8)
        {
            WriteOff(dest);
            return;
        }

        Span<byte> zoneStrengths = stackalloc byte[10];
        float slope = (float)(endStrength - startStrength) / (endPosition - startPosition);
        for (int i = startPosition; i < 10; i++)
        {
            zoneStrengths[i] = i <= endPosition
                ? (byte)Math.Clamp((int)Math.Round(startStrength + slope * (i - startPosition)), 1, 8)
                : endStrength;
        }

        WriteMultiZone(dest, ModeFeedback, zoneStrengths, 0);
    }

    public static void WriteWeapon(Span<byte> dest, byte startPosition, byte endPosition, byte strength)
    {
        if (strength == 0 || startPosition < 2 || startPosition > 7 || endPosition <= startPosition || endPosition > 8)
        {
            WriteOff(dest);
            return;
        }

        ushort startAndStop = (ushort)((1 << startPosition) | (1 << endPosition));
        dest[0] = ModeWeapon;
        dest[1] = (byte)(startAndStop & 0xFF);
        dest[2] = (byte)((startAndStop >> 8) & 0xFF);
        dest[3] = (byte)((Math.Min(strength, (byte)8) - 1) & 0x07);
    }

    public static void WriteBow(Span<byte> dest, byte startPosition, byte endPosition, byte strength, byte snapForce)
    {
        if (strength == 0 || snapForce == 0 || startPosition > 7 || endPosition <= startPosition || endPosition > 8)
        {
            WriteOff(dest);
            return;
        }

        ushort startAndStop = (ushort)((1 << startPosition) | (1 << endPosition));
        byte forcePair = (byte)(((Math.Min(strength, (byte)8) - 1) & 0x07) |
                                (((Math.Min(snapForce, (byte)8) - 1) & 0x07) << 3));

        dest[0] = ModeBow;
        dest[1] = (byte)(startAndStop & 0xFF);
        dest[2] = (byte)((startAndStop >> 8) & 0xFF);
        dest[3] = forcePair;
    }

    public static void WriteVibration(Span<byte> dest, byte position, byte amplitude, byte frequency)
    {
        if (amplitude == 0 || frequency == 0 || position > 9)
        {
            WriteOff(dest);
            return;
        }

        Span<byte> zoneAmps = stackalloc byte[10];
        for (int i = position; i < 10; i++)
        {
            zoneAmps[i] = Math.Min(amplitude, (byte)8);
        }

        WriteMultiZone(dest, ModeVibration, zoneAmps, frequency);
    }

    public static void WriteMachine(
        Span<byte> dest,
        byte startPosition,
        byte endPosition,
        byte amplitudeA,
        byte amplitudeB,
        byte frequency,
        byte period)
    {
        if (frequency == 0 || startPosition < 1 || startPosition > 8 || endPosition <= startPosition || endPosition > 9)
        {
            WriteOff(dest);
            return;
        }

        ushort startAndStop = (ushort)((1 << startPosition) | (1 << endPosition));
        byte strengthPair = (byte)((amplitudeA & 0x07) | ((amplitudeB & 0x07) << 3));

        dest[0] = ModeMachine;
        dest[1] = (byte)(startAndStop & 0xFF);
        dest[2] = (byte)((startAndStop >> 8) & 0xFF);
        dest[3] = strengthPair;
        dest[4] = frequency;
        dest[5] = period;
    }

    public static void WriteGalloping(
        Span<byte> dest,
        byte startPosition,
        byte endPosition,
        byte firstFoot,
        byte secondFoot,
        byte frequency)
    {
        if (frequency == 0 || startPosition > 8 || endPosition <= startPosition || endPosition > 9 ||
            firstFoot > 6 || secondFoot <= firstFoot || secondFoot > 7)
        {
            WriteOff(dest);
            return;
        }

        ushort startAndStop = (ushort)((1 << startPosition) | (1 << endPosition));
        byte ratio = (byte)((secondFoot & 0x07) | ((firstFoot & 0x07) << 3));

        dest[0] = ModeGalloping;
        dest[1] = (byte)(startAndStop & 0xFF);
        dest[2] = (byte)((startAndStop >> 8) & 0xFF);
        dest[3] = ratio;
        dest[4] = frequency;
    }

    private static void WriteMultiZone(Span<byte> dest, byte mode, ReadOnlySpan<byte> zoneValues, byte frequency)
    {
        uint packedForces = 0;
        ushort activeZones = 0;

        for (int i = 0; i < 10; i++)
        {
            if (zoneValues[i] > 0)
            {
                byte val = (byte)((Math.Min(zoneValues[i], (byte)8) - 1) & 0x07);
                packedForces |= (uint)val << (3 * i);
                activeZones |= (ushort)(1 << i);
            }
        }

        if (activeZones == 0)
        {
            WriteOff(dest);
            return;
        }

        dest[0] = mode;
        dest[1] = (byte)(activeZones & 0xFF);
        dest[2] = (byte)((activeZones >> 8) & 0xFF);
        dest[3] = (byte)(packedForces & 0xFF);
        dest[4] = (byte)((packedForces >> 8) & 0xFF);
        dest[5] = (byte)((packedForces >> 16) & 0xFF);
        dest[6] = (byte)((packedForces >> 24) & 0xFF);
        dest[9] = frequency;
    }
}
