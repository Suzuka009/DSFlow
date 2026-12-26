using System.Text.Json;
using DualSenseFlow.Core.Drivers;
using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.MultiPlayer;
using DualSenseFlow.Core.Packs;
using Xunit;

namespace DualSenseFlow.Tests;

public class MultiControllerAndDiagnosticsTests
{
    [Theory]
    [InlineData(0x054C, 0x0CE6, ControllerHardwareType.DualSense, ControllerFamily.PlayStation)]
    [InlineData(0x054C, 0x0DF2, ControllerHardwareType.DualSenseEdge, ControllerFamily.PlayStation)]
    [InlineData(0x054C, 0x09CC, ControllerHardwareType.DualShock4, ControllerFamily.PlayStation)]
    [InlineData(0x054C, 0x0268, ControllerHardwareType.DualShock3, ControllerFamily.PlayStation)]
    [InlineData(0x045E, 0x0B12, ControllerHardwareType.XboxSeriesXS, ControllerFamily.Xbox)]
    [InlineData(0x045E, 0x02EA, ControllerHardwareType.XboxOne, ControllerFamily.Xbox)]
    [InlineData(0x045E, 0x028E, ControllerHardwareType.Xbox360, ControllerFamily.Xbox)]
    [InlineData(0x045E, 0x0202, ControllerHardwareType.XboxOriginal, ControllerFamily.Xbox)]
    [InlineData(0x057E, 0x2009, ControllerHardwareType.SwitchProController, ControllerFamily.NintendoSwitch)]
    [InlineData(0x057E, 0x2006, ControllerHardwareType.SwitchJoyConLeft, ControllerFamily.NintendoSwitch)]
    [InlineData(0x057E, 0x2007, ControllerHardwareType.SwitchJoyConRight, ControllerFamily.NintendoSwitch)]
    public void ControllerCatalog_IdentifiesAllSupportedBrandsAndFamilies(
        int vid, int pid, ControllerHardwareType expectedHw, ControllerFamily expectedFamily)
    {
        var hw = ControllerCatalog.IdentifyHardware(vid, pid);
        Assert.Equal(expectedHw, hw);
        Assert.Equal(expectedFamily, ControllerCatalog.GetFamily(hw));
    }

    [Fact]
    public void ControllerCatalog_EmulationGroupsCoverPlayStationXboxAndNintendoSwitch()
    {
        Assert.Equal(5, ControllerCatalog.PlayStationTargets.Count);
        Assert.Equal(4, ControllerCatalog.XboxTargets.Count);
        Assert.Equal(4, ControllerCatalog.NintendoSwitchTargets.Count);
        Assert.True(ControllerCatalog.IsNintendoSwapFaceLayout(EmulationTargetMode.SwitchProController));
        Assert.False(ControllerCatalog.IsNintendoSwapFaceLayout(EmulationTargetMode.Xbox360));
    }

    [Fact]
    public void PlayerSlotManager_AssignsStrictConnectionOrderAcrossMixedBrands_AndResetsOnDisconnect()
    {
        var mgr = new PlayerSlotManager();

        // Connect Switch first -> Player 1
        var p1 = mgr.RegisterConnection("dev-switch", ControllerHardwareType.SwitchProController, 0x057E, 0x2009, ConnectionType.Bluetooth);
        // Connect Xbox second -> Player 2
        var p2 = mgr.RegisterConnection("dev-xbox", ControllerHardwareType.XboxSeriesXS, 0x045E, 0x0B12, ConnectionType.Usb);
        // Connect PlayStation third -> Player 3
        var p3 = mgr.RegisterConnection("dev-ps5", ControllerHardwareType.DualSense, 0x054C, 0x0CE6, ConnectionType.Usb);

        Assert.NotNull(p1);
        Assert.NotNull(p2);
        Assert.NotNull(p3);
        Assert.Equal(1, p1!.SlotNumber);
        Assert.Equal(2, p2!.SlotNumber);
        Assert.Equal(3, p3!.SlotNumber);

        // Auto-assigned per-player emulation targets match each controller's brand
        Assert.Equal(EmulationTargetMode.SwitchProController, p1.EmulationTarget);
        Assert.Equal(EmulationTargetMode.XboxSeriesXS, p2.EmulationTarget);
        Assert.Equal(EmulationTargetMode.Ps5DualSense, p3.EmulationTarget);

        // Independent manual override on Player 3 does not affect Player 1 or Player 2
        Assert.True(mgr.SetSlotEmulationTarget(3, EmulationTargetMode.Xbox360, isManualOverride: true));
        Assert.Equal(EmulationTargetMode.SwitchProController, mgr.GetSlot(1)!.EmulationTarget);
        Assert.Equal(EmulationTargetMode.XboxSeriesXS, mgr.GetSlot(2)!.EmulationTarget);
        Assert.Equal(EmulationTargetMode.Xbox360, mgr.GetSlot(3)!.EmulationTarget);

        // Disconnecting Player 2 resets its target strictly to Off (zero ghost virtual pads)
        int removed = mgr.UnregisterConnection("dev-xbox");
        Assert.Equal(2, removed);
        Assert.False(mgr.GetSlot(2)!.IsConnected);
        Assert.Equal(EmulationTargetMode.Off, mgr.GetSlot(2)!.EmulationTarget);

        // Attempting to set emulation target on an empty slot stays Off
        Assert.False(mgr.SetSlotEmulationTarget(2, EmulationTargetMode.Xbox360));
        Assert.Equal(EmulationTargetMode.Off, mgr.GetSlot(2)!.EmulationTarget);
    }

    [Fact]
    public void SwitchSpiColorProtocol_EncodesWritePacketAndParsesReadReplyAccurately()
    {
        var custom = new SwitchControllerColors("#112233", "#445566", "#778899", "#AABBCC");
        byte[] writePkt = SwitchSpiColorProtocol.BuildWriteColorsPacket(5, custom);

        Assert.Equal(SwitchSpiColorProtocol.OutputPacketSize, writePkt.Length);
        Assert.Equal(SwitchSpiColorProtocol.OutputReportSubcommand, writePkt[0]);
        Assert.Equal(5, writePkt[1]);
        Assert.Equal(SwitchSpiColorProtocol.SubcommandSpiWrite, writePkt[10]);
        Assert.Equal(0x50, writePkt[11]); // 0x6050 LE low byte
        Assert.Equal(0x60, writePkt[12]); // 0x6050 LE high byte
        Assert.Equal(12, writePkt[15]);
        Assert.Equal(0x11, writePkt[16]);
        Assert.Equal(0x22, writePkt[17]);
        Assert.Equal(0x33, writePkt[18]);
        Assert.Equal(0xCC, writePkt[27]);

        // Synthesize matching Switch SPI read reply (Report ID 0x21)
        byte[] reply = new byte[49];
        reply[0] = SwitchSpiColorProtocol.InputReportSubcommandReply;
        reply[14] = SwitchSpiColorProtocol.SubcommandSpiRead;
        reply[15] = 0x50;
        reply[16] = 0x60;
        reply[19] = 12;
        Buffer.BlockCopy(writePkt, 16, reply, 20, 12);

        Assert.True(SwitchSpiColorProtocol.TryParseReadColorsReply(reply, out var parsed));
        Assert.Equal(custom, parsed);
    }

    [Fact]
    public void StickDiagnosticsMath_DetectsDriftAndComputesCircularityError()
    {
        // Centered healthy stick (128, 128)
        var healthy = StickDiagnosticsMath.EvaluateRestingDrift(128, 128, 0.08);
        Assert.Equal(StickHealthStatus.Healthy, healthy.Health);
        Assert.True(healthy.DriftPercent < 2.0);

        // Severe off-center resting drift (170, 128)
        var drifting = StickDiagnosticsMath.EvaluateRestingDrift(170, 128, 0.08);
        Assert.Equal(StickHealthStatus.DriftDetected, drifting.Health);
        Assert.True(drifting.RecommendedDeadzone >= 0.30);

        // Perfect unit circle sweep across all 72 sectors => ~0.0% error
        var sectors = new double[StickDiagnosticsMath.CircularitySectorCount];
        for (int i = 0; i < 360; i += 5)
        {
            double rad = i * Math.PI / 180.0;
            StickDiagnosticsMath.RecordCircularitySample(sectors, Math.Cos(rad), Math.Sin(rad));
        }

        var (errPct, visited) = StickDiagnosticsMath.ComputeCircularityError(sectors);
        Assert.Equal(72, visited);
        Assert.True(errPct < 0.5);
    }

    [Fact]
    public void PacksDriversAndSettings_CatalogsAndJsonRoundTripAreValid()
    {
        Assert.Equal(3, ControllerPackCatalog.AvailablePacks.Count);
        Assert.True(DriverCatalog.AllDrivers.Count > 2); // Guarantees Drivers UI section requirement
        Assert.NotNull(DriverCatalog.FindById(DriverCatalog.ViGEmBusId));

        var settings = new AppSettings
        {
            Accent = AppAccentId.Custom,
            CustomAccentHex = "#A855F7",
            OverlayPosition = OverlayCornerPosition.BottomRight,
            CriticalBatteryThresholdPercent = 10,
            NotifyOnFullCharge = true
        };
        settings.CustomColorSwatches.Add(new ColorSwatchItem { Name = "Neon Mint", Hex = "#2EFFB2" });

        string json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(json)!;

        Assert.Equal(AppAccentId.Custom, restored.Accent);
        Assert.Equal("#A855F7", restored.CustomAccentHex);
        Assert.Equal(OverlayCornerPosition.BottomRight, restored.OverlayPosition);
        Assert.Equal(9, restored.CustomColorSwatches.Count);
        Assert.Contains(restored.CustomColorSwatches, s => s.Hex == "#2EFFB2");
    }
}
