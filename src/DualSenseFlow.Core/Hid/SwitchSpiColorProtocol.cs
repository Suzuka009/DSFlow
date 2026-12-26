using System.Globalization;
using DualSenseFlow.Core.Models;

namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Nintendo Switch Joy-Con &amp; Pro Controller HID subcommand protocol helpers
/// for reading and writing factory/custom RGB colors in SPI Flash (address 0x6050, 12 bytes)
/// and setting Switch hardware Player LEDs (subcommand 0x30).
/// </summary>
public static class SwitchSpiColorProtocol
{
    public const byte OutputReportSubcommand = 0x01;
    public const byte InputReportSubcommandReply = 0x21;
    public const byte SubcommandSpiRead = 0x10;
    public const byte SubcommandSpiWrite = 0x11;
    public const byte SubcommandSetPlayerLeds = 0x30;

    /// <summary>
    /// SPI Flash address storing 12 bytes: Body RGB (3), Buttons RGB (3), Left Grip RGB (3), Right Grip RGB (3).
    /// </summary>
    public const uint ColorSpiAddress = 0x6050;
    public const byte ColorSpiLength = 12;
    public const int OutputPacketSize = 49;

    // Neutral HD Rumble data (8 bytes) embedded in all subcommand packets so rumble isn't perturbed
    private static readonly byte[] NeutralRumble = [0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40];

    /// <summary>
    /// Builds a 49-byte Switch HID subcommand 0x10 packet to read 12 color bytes from SPI Flash 0x6050.
    /// </summary>
    public static byte[] BuildReadColorsPacket(byte packetCounter)
    {
        byte[] packet = new byte[OutputPacketSize];
        packet[0] = OutputReportSubcommand;
        packet[1] = (byte)(packetCounter & 0x0F);
        Buffer.BlockCopy(NeutralRumble, 0, packet, 2, NeutralRumble.Length);

        packet[10] = SubcommandSpiRead;
        packet[11] = (byte)(ColorSpiAddress & 0xFF);
        packet[12] = (byte)((ColorSpiAddress >> 8) & 0xFF);
        packet[13] = (byte)((ColorSpiAddress >> 16) & 0xFF);
        packet[14] = (byte)((ColorSpiAddress >> 24) & 0xFF);
        packet[15] = ColorSpiLength;
        return packet;
    }

    /// <summary>
    /// Builds a 49-byte Switch HID subcommand 0x11 packet to write Body, Buttons, Left Grip, and Right Grip
    /// RGB colors directly to SPI Flash 0x6050 so they persist and display on an actual Nintendo Switch console.
    /// </summary>
    public static byte[] BuildWriteColorsPacket(byte packetCounter, SwitchControllerColors colors)
    {
        byte[] packet = new byte[OutputPacketSize];
        packet[0] = OutputReportSubcommand;
        packet[1] = (byte)(packetCounter & 0x0F);
        Buffer.BlockCopy(NeutralRumble, 0, packet, 2, NeutralRumble.Length);

        packet[10] = SubcommandSpiWrite;
        packet[11] = (byte)(ColorSpiAddress & 0xFF);
        packet[12] = (byte)((ColorSpiAddress >> 8) & 0xFF);
        packet[13] = (byte)((ColorSpiAddress >> 16) & 0xFF);
        packet[14] = (byte)((ColorSpiAddress >> 24) & 0xFF);
        packet[15] = ColorSpiLength;

        WriteHexRgb(colors.BodyHex, packet.AsSpan(16, 3));
        WriteHexRgb(colors.ButtonsHex, packet.AsSpan(19, 3));
        WriteHexRgb(colors.LeftGripHex, packet.AsSpan(22, 3));
        WriteHexRgb(colors.RightGripHex, packet.AsSpan(25, 3));
        return packet;
    }

    /// <summary>
    /// Builds a 49-byte Switch HID subcommand 0x30 packet to set hardware Player 1..4 LEDs.
    /// </summary>
    public static byte[] BuildSetPlayerLedsPacket(byte packetCounter, byte playerLedBitmask)
    {
        byte[] packet = new byte[OutputPacketSize];
        packet[0] = OutputReportSubcommand;
        packet[1] = (byte)(packetCounter & 0x0F);
        Buffer.BlockCopy(NeutralRumble, 0, packet, 2, NeutralRumble.Length);

        packet[10] = SubcommandSetPlayerLeds;
        packet[11] = (byte)(playerLedBitmask & 0x0F);
        return packet;
    }

    /// <summary>
    /// Parses a Switch subcommand reply (Report ID 0x21) for SPI Flash read 0x10 at address 0x6050.
    /// Payload layout: byte[0]=0x21, byte[14]=0x10 (subcmd), byte[15..18]=addr LE, byte[19]=len, byte[20..31]=12 RGB bytes.
    /// </summary>
    public static bool TryParseReadColorsReply(ReadOnlySpan<byte> report, out SwitchControllerColors colors)
    {
        colors = SwitchControllerColors.DefaultProController;
        if (report.Length < 32 || report[0] != InputReportSubcommandReply || report[14] != SubcommandSpiRead)
            return false;

        uint addr = (uint)(report[15] | (report[16] << 8) | (report[17] << 16) | (report[18] << 24));
        byte len = report[19];
        if (addr != ColorSpiAddress || len < 6)
            return false;

        // 0xFF 0xFF 0xFF across all bytes indicates uninitialized factory grip bytes on Joy-Con
        string body = FormatHex(report[20], report[21], report[22]);
        string buttons = FormatHex(report[23], report[24], report[25]);

        bool hasGrips = len >= 12 &&
                        !(report[26] == 0xFF && report[27] == 0xFF && report[28] == 0xFF &&
                          report[29] == 0xFF && report[30] == 0xFF && report[31] == 0xFF);
        string leftGrip = hasGrips ? FormatHex(report[26], report[27], report[28]) : body;
        string rightGrip = hasGrips ? FormatHex(report[29], report[30], report[31]) : body;

        colors = new SwitchControllerColors(body, buttons, leftGrip, rightGrip);
        return true;
    }

    public static bool TryParseHexRgb(string? hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        string clean = hex.Trim().TrimStart('#');
        if (clean.Length == 8)
            clean = clean[2..]; // Strip AA if #AARRGGBB
        if (clean.Length != 6)
            return false;

        return byte.TryParse(clean[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
               byte.TryParse(clean[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
               byte.TryParse(clean[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    public static string FormatHex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    private static void WriteHexRgb(string hex, Span<byte> dest)
    {
        if (TryParseHexRgb(hex, out byte r, out byte g, out byte b))
        {
            dest[0] = r;
            dest[1] = g;
            dest[2] = b;
        }
        else
        {
            dest[0] = 0x2D;
            dest[1] = 0x2D;
            dest[2] = 0x30;
        }
    }
}
