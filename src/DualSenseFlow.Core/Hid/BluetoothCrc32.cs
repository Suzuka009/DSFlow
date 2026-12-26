using System.Buffers.Binary;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// IEEE 802.3 CRC-32 calculator for PlayStation DualSense Bluetooth HID reports.
/// DualSense Bluetooth Output Report 0x31 requires CRC-32 seeded with byte 0xA2
/// prepended virtually before bytes 0..73, written little-endian into bytes 74..77.
/// </summary>
public static class BluetoothCrc32
{
    private const uint Polynomial = 0xEDB88320u;
    private static readonly uint[] LookupTable = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint crc = i;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ Polynomial : crc >> 1;
            }
            table[i] = crc;
        }
        return table;
    }

    /// <summary>
    /// Computes standard IEEE 802.3 CRC-32 over raw data (no extra seed byte).
    /// </summary>
    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            crc = LookupTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return ~crc;
    }

    /// <summary>
    /// Computes IEEE 802.3 CRC-32 with a virtual leading seed byte (e.g. 0xA2 for BT Output Reports).
    /// </summary>
    public static uint ComputeWithSeed(byte seedByte, ReadOnlySpan<byte> payload)
    {
        uint crc = 0xFFFFFFFFu;
        crc = LookupTable[(crc ^ seedByte) & 0xFF] ^ (crc >> 8);
        foreach (byte b in payload)
        {
            crc = LookupTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return ~crc;
    }

    /// <summary>
    /// Computes and writes the DualSense Bluetooth Output Report CRC-32 (seed 0xA2)
    /// into the last 4 bytes (bytes 74..77) of a 78-byte report buffer.
    /// </summary>
    public static uint SignBluetoothOutputReport(Span<byte> report78)
    {
        if (report78.Length < DualSenseConstants.OutputReportSizeBt)
        {
            throw new ArgumentException(
                $"Bluetooth output report must be at least {DualSenseConstants.OutputReportSizeBt} bytes.",
                nameof(report78));
        }

        uint crc = ComputeWithSeed(DualSenseConstants.BtOutputCrcSeed, report78[..74]);
        BinaryPrimitives.WriteUInt32LittleEndian(report78[74..78], crc);
        return crc;
    }

    /// <summary>
    /// Verifies the CRC-32 trailing 4 bytes of a Bluetooth report using the specified seed byte.
    /// </summary>
    public static bool VerifyReport(byte seedByte, ReadOnlySpan<byte> report)
    {
        if (report.Length < 5)
            return false;

        int payloadLen = report.Length - 4;
        uint expected = ComputeWithSeed(seedByte, report[..payloadLen]);
        uint actual = BinaryPrimitives.ReadUInt32LittleEndian(report[payloadLen..]);
        return expected == actual;
    }
}
