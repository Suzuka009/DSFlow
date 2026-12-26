namespace DualSenseFlow.Core.Hid;

/// <summary>
/// Hardware identifiers, HID report IDs, packet sizes, and bitflag definitions
/// for the Sony PlayStation 5 DualSense and DualSense Edge controllers.
/// </summary>
public static class DualSenseConstants
{
    public const int VendorId = 0x054C;
    public const int DualSenseProductId = 0x0CE6;
    public const int DualSenseEdgeProductId = 0x0DF2;

    // Input reports
    public const byte InputReportIdUsb = 0x01;
    public const int InputReportSizeUsb = 64;
    public const byte InputReportIdBtShort = 0x01;
    public const byte InputReportIdBt = 0x31;
    public const int InputReportSizeBt = 78;

    // Output reports
    public const byte OutputReportIdUsb = 0x02;
    public const int OutputReportMinSizeUsb = 48;
    public const byte OutputReportIdBt = 0x31;
    public const int OutputReportSizeBt = 78;
    public const byte BtOutputTag = 0x10;
    public const int CommonOutputPayloadSize = 47;

    // Feature reports
    public const byte FeatureReportCalibration = 0x05;
    public const int FeatureReportCalibrationSize = 41;
    public const byte FeatureReportPairingInfo = 0x09;
    public const int FeatureReportPairingInfoSize = 20;
    public const byte FeatureReportFirmwareInfo = 0x20;
    public const int FeatureReportFirmwareInfoSize = 64;

    // CRC-32 seed bytes for Bluetooth HID reports
    public const byte BtInputCrcSeed = 0xA1;
    public const byte BtOutputCrcSeed = 0xA2;
    public const byte BtFeatureCrcSeed = 0x53;

    // Touchpad resolution
    public const int TouchpadMaxX = 1920;
    public const int TouchpadMaxY = 1080;

    // Valid Flag 0 (common offset +0)
    public const byte ValidFlag0CompatibleVibration = 1 << 0;      // 0x01
    public const byte ValidFlag0HapticsSelect = 1 << 1;            // 0x02
    public const byte ValidFlag0RightTriggerMotorEnable = 1 << 2;  // 0x04
    public const byte ValidFlag0LeftTriggerMotorEnable = 1 << 3;   // 0x08
    public const byte ValidFlag0HeadphoneVolumeEnable = 1 << 4;    // 0x10
    public const byte ValidFlag0SpeakerVolumeEnable = 1 << 5;      // 0x20
    public const byte ValidFlag0MicrophoneVolumeEnable = 1 << 6;   // 0x40
    public const byte ValidFlag0AudioControlEnable = 1 << 7;       // 0x80

    // Valid Flag 1 (common offset +1)
    public const byte ValidFlag1MicMuteLedControlEnable = 1 << 0;         // 0x01
    public const byte ValidFlag1PowerSaveControlEnable = 1 << 1;          // 0x02
    public const byte ValidFlag1LightbarControlEnable = 1 << 2;           // 0x04
    public const byte ValidFlag1ReleaseLeds = 1 << 3;                     // 0x08
    public const byte ValidFlag1PlayerIndicatorControlEnable = 1 << 4;    // 0x10
    public const byte ValidFlag1HapticLowPassFilterControlEnable = 1 << 5;// 0x20
    public const byte ValidFlag1VibrationAttenuationEnable = 1 << 6;      // 0x40
    public const byte ValidFlag1AudioControl2Enable = 1 << 7;             // 0x80

    // Valid Flag 2 (common offset +38)
    public const byte ValidFlag2LedBrightnessControlEnable = 1 << 0;      // 0x01
    public const byte ValidFlag2LightbarSetupControlEnable = 1 << 1;      // 0x02
    public const byte ValidFlag2CompatibleVibration2 = 1 << 2;            // 0x04

    // Lightbar setup values (common offset +41)
    public const byte LightbarSetupLightOn = 0x01;
    public const byte LightbarSetupLightOut = 0x02;

    // Player LED bitmask helpers (common offset +43)
    public const byte PlayerLedInstantBit = 0x20;
    public const byte PlayerLedMaskOff = 0x00;
    public const byte PlayerLedMask1 = 0x04;         // Center LED
    public const byte PlayerLedMask2 = 0x0A;         // LEDs 2 & 4
    public const byte PlayerLedMask3 = 0x15;         // LEDs 1, 3, 5
    public const byte PlayerLedMask4 = 0x1B;         // LEDs 1, 2, 4, 5
    public const byte PlayerLedMaskAll = 0x1F;       // All 5 LEDs

    // Offsets inside the 47-byte common output payload
    public const int OffsetValidFlag0 = 0;
    public const int OffsetValidFlag1 = 1;
    public const int OffsetMotorRight = 2;
    public const int OffsetMotorLeft = 3;
    public const int OffsetHeadphoneVolume = 4;
    public const int OffsetSpeakerVolume = 5;
    public const int OffsetMicrophoneVolume = 6;
    public const int OffsetAudioFlags = 7;
    public const int OffsetMuteButtonLed = 8;
    public const int OffsetPowerSaveControl = 9;
    public const int OffsetRightTrigger = 10;        // 11 bytes (10..20)
    public const int OffsetLeftTrigger = 21;         // 11 bytes (21..31)
    public const int OffsetHostTimestamp = 32;       // 4 bytes (32..35)
    public const int OffsetReduceMotorPower = 36;
    public const int OffsetAudioFlags2 = 37;
    public const int OffsetValidFlag2 = 38;
    public const int OffsetHapticsFlags = 39;
    public const int OffsetLightbarSetup = 41;
    public const int OffsetLedBrightness = 42;
    public const int OffsetPlayerLeds = 43;
    public const int OffsetLightbarRed = 44;
    public const int OffsetLightbarGreen = 45;
    public const int OffsetLightbarBlue = 46;

    // Recommended HID output throttling intervals
    public const int UsbRgbIntervalMs = 33;          // ~30 Hz over USB
    public const int BluetoothRgbIntervalMs = 55;    // ~18 Hz over Bluetooth

    public static bool IsSupportedProductId(int productId) =>
        productId is DualSenseProductId or DualSenseEdgeProductId;

    public static string GetControllerName(int productId) => productId switch
    {
        DualSenseEdgeProductId => "DualSense Edge",
        DualSenseProductId => "DualSense",
        _ => "Unknown Controller"
    };
}
