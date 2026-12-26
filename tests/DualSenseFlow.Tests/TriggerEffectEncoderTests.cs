using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Models;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class TriggerEffectEncoderTests
{
    [Fact]
    public void OffMode_Encodes0x05AndZeroParams()
    {
        byte[] data = TriggerEffectEncoder.Encode(new TriggerConfig { Mode = AdaptiveTriggerMode.Off });
        Assert.Equal(11, data.Length);
        Assert.Equal(TriggerEffectEncoder.ModeOff, data[0]);
        Assert.All(data[1..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void RigidFeedback_Encodes10ZoneBitmaskAndStrength()
    {
        byte[] data = TriggerEffectEncoder.Encode(new TriggerConfig
        {
            Mode = AdaptiveTriggerMode.Rigid,
            StartPosition = 3,
            Strength = 8
        });

        Assert.Equal(TriggerEffectEncoder.ModeFeedback, data[0]);
        ushort activeZones = (ushort)(data[1] | (data[2] << 8));
        // Zones 3..9 active => bits 3..9 set = 0x03F8
        Assert.Equal((ushort)0x03F8, activeZones);
    }

    [Fact]
    public void SectionalWeapon_EncodesStartAndStopBitsAndStrength()
    {
        byte[] data = TriggerEffectEncoder.Encode(new TriggerConfig
        {
            Mode = AdaptiveTriggerMode.Sectional,
            StartPosition = 2,
            EndPosition = 6,
            Strength = 7
        });

        Assert.Equal(TriggerEffectEncoder.ModeWeapon, data[0]);
        ushort mask = (ushort)(data[1] | (data[2] << 8));
        Assert.Equal((ushort)((1 << 2) | (1 << 6)), mask);
        Assert.Equal((byte)6, data[3]); // strength - 1
    }

    [Fact]
    public void AutomaticGunVibration_SetsFrequencyAtByte9()
    {
        byte[] data = TriggerEffectEncoder.Encode(new TriggerConfig
        {
            Mode = AdaptiveTriggerMode.AutomaticGun,
            StartPosition = 2,
            Strength = 6,
            Frequency = 25
        });

        Assert.Equal(TriggerEffectEncoder.ModeVibration, data[0]);
        Assert.Equal((byte)25, data[9]);
    }

    [Fact]
    public void AllBuiltInPresets_EncodeCleanlyWithValidModeBytes()
    {
        byte[] validModes = [0x05, 0x21, 0x22, 0x23, 0x25, 0x26, 0x27];
        foreach (var preset in TriggerPresets.All)
        {
            byte[] encoded = TriggerEffectEncoder.Encode(preset.Config);
            Assert.Equal(11, encoded.Length);
            Assert.Contains(encoded[0], validModes);
        }
    }
}
