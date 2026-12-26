using System.Text;
using DualSenseFlow.Core.Hid;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class BluetoothCrc32Tests
{
    [Fact]
    public void StandardIeee8023Vector_MatchesExpectedChecksum()
    {
        byte[] data = Encoding.ASCII.GetBytes("123456789");
        uint crc = BluetoothCrc32.Compute(data);
        Assert.Equal(0xCBF43926u, crc);
    }

    [Fact]
    public void Seeded0xA2Crc_MatchesPrependedSeedBuffer()
    {
        byte[] payload = new byte[74];
        payload[0] = DualSenseConstants.OutputReportIdBt;
        payload[1] = 0x30;
        payload[2] = DualSenseConstants.BtOutputTag;
        payload[47] = 0xFF; // Lightbar Red

        byte[] combined = new byte[75];
        combined[0] = DualSenseConstants.BtOutputCrcSeed; // 0xA2
        Array.Copy(payload, 0, combined, 1, 74);

        uint expected = BluetoothCrc32.Compute(combined);
        uint actual = BluetoothCrc32.ComputeWithSeed(DualSenseConstants.BtOutputCrcSeed, payload);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void SignBluetoothOutputReport_WritesLittleEndianCrcAndVerifies()
    {
        byte[] report = new byte[DualSenseConstants.OutputReportSizeBt];
        report[0] = DualSenseConstants.OutputReportIdBt;
        report[1] = 0x10;
        report[2] = DualSenseConstants.BtOutputTag;

        uint signed = BluetoothCrc32.SignBluetoothOutputReport(report);

        Assert.True(BluetoothCrc32.VerifyReport(DualSenseConstants.BtOutputCrcSeed, report));
        uint readBack = BitConverter.ToUInt32(report, 74);
        Assert.Equal(signed, readBack);

        // Corrupt a single payload byte and verify CRC rejects it
        report[10] ^= 0x01;
        Assert.False(BluetoothCrc32.VerifyReport(DualSenseConstants.BtOutputCrcSeed, report));
    }
}
