using DualSenseFlow.Core.Hid;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.MultiPlayer;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class V141FixesAndFeaturesTests
{
    [Theory]
    [InlineData(@"\\?\hid#vid_054c&pid_05c4#vigembus&0001#{4d1e55b2}", "Sony", "Wireless Controller", null)]
    [InlineData(@"\\?\hid#vid_054c&pid_05c4#7&1234&0&0000#{4d1e55b2}", "Nefarius Software Solutions", "Wireless Controller", null)]
    [InlineData(@"\\?\hid#vid_054c&pid_05c4#7&1234&0&0000#{4d1e55b2}", "Sony", "Virtual DualShock 4", null)]
    [InlineData(@"\\?\hid#vid_054c&pid_05c4#7&1234&0&0000#{4d1e55b2}", "Sony", "Wireless Controller", @"ROOT\VIGEMBUS\0000")]
    [InlineData(@"\\?\hid#vid_045e&pid_028e#8&abcd&0&0000#{4d1e55b2}", "Microsoft", "Xbox 360 Controller", @"VIGEM\X360\1")]
    [InlineData(@"\\?\hid#vid_054c&pid_05c4&ig_00#9&1111#{4d1e55b2}", "vJoy", "vJoy Device", null)]
    public void VirtualDeviceFilter_RejectsViGEmAndVirtualDevices(
        string devicePath, string manufacturer, string product, string? pnpParent)
    {
        Assert.True(VirtualDeviceFilter.IsVirtualController(devicePath, manufacturer, product, pnpParent));
    }

    [Theory]
    [InlineData(@"\\?\hid#vid_054c&pid_0ce6&mi_03#8&2a1f3c&0&0000#{4d1e55b2}", "Sony Interactive Entertainment", "DualSense Wireless Controller", @"USB\VID_054C&PID_0CE6\0001")]
    [InlineData(@"\\?\hid#vid_057e&pid_2009#7&223344&0&0000#{4d1e55b2}", "Nintendo", "Pro Controller", @"BTHENUM\{00001124-0000-1000-8000-00805F9B34FB}")]
    [InlineData(@"\\?\hid#vid_057e&pid_2006#7&556677&0&0000#{4d1e55b2}", "Nintendo", "Joy-Con (L)", @"BTHENUM\DEV_98B6E9112233")]
    [InlineData(@"\\?\hid#vid_054c&pid_09cc#7&8899aa&0&0000#{4d1e55b2}", "Sony Interactive Entertainment", "Wireless Controller", @"USB\VID_054C&PID_09CC\0002")]
    public void VirtualDeviceFilter_AllowsRealPhysicalControllers(
        string devicePath, string manufacturer, string product, string? pnpParent)
    {
        Assert.False(VirtualDeviceFilter.IsVirtualController(devicePath, manufacturer, product, pnpParent));
    }

    [Fact]
    public void StickDriftTracker_DoesNotFlagDriftWhileActivelyMovingOrInCircularityTest()
    {
        var tracker = new StickDriftTracker();

        // Start centered -> Healthy
        var r0 = tracker.Update(128, 128, 0.08, 1000, false);
        Assert.Equal(StickHealthStatus.Healthy, r0.Health);

        // User actively pushes stick right -> ActiveMoving (NEVER DriftDetected!)
        var r1 = tracker.Update(220, 128, 0.08, 1100, false);
        Assert.Equal(StickHealthStatus.ActiveMoving, r1.Health);

        var r2 = tracker.Update(245, 130, 0.08, 1200, false);
        Assert.Equal(StickHealthStatus.ActiveMoving, r2.Health);

        // During Circularity Test, even holding still at rim stays ActiveMoving
        var r3 = tracker.Update(245, 130, 0.08, 2500, true);
        Assert.Equal(StickHealthStatus.ActiveMoving, r3.Health);
    }

    [Fact]
    public void StickDriftTracker_FlagsDriftOnlyAfterRestingOffCenterBeyondHoldDuration()
    {
        var tracker = new StickDriftTracker();

        // Off-center resting stick (~20% drift, deadzone 8%)
        var first = tracker.Update(154, 128, 0.08, 1000, false);
        Assert.Equal(StickHealthStatus.ActiveMoving, first.Health);

        // Still under 600ms idle dwell -> not yet confirmed
        var mid = tracker.Update(154, 128, 0.08, 1400, false);
        Assert.Equal(StickHealthStatus.ActiveMoving, mid.Health);

        // After >= 600ms stationary off-center -> confirmed Stick Drift Detected
        var confirmed = tracker.Update(154, 128, 0.08, 1700, false);
        Assert.Equal(StickHealthStatus.DriftDetected, confirmed.Health);

        // Reset clears tracker cleanly (e.g. switching P1 -> P2)
        tracker.Reset();
        var afterReset = tracker.Update(128, 128, 0.08, 1750, false);
        Assert.Equal(StickHealthStatus.Healthy, afterReset.Health);
    }

    [Fact]
    public void PlayerSlotManager_AutoCombinesJoyConPairAndSupportsSplitAndReorder()
    {
        var mgr = new PlayerSlotManager { AutoCombineJoyConPair = true };

        var leftSlot = mgr.RegisterConnection("jc-left", ControllerHardwareType.SwitchJoyConLeft, 0x057E, 0x2006, ConnectionType.Bluetooth);
        Assert.NotNull(leftSlot);
        Assert.Equal(1, leftSlot!.SlotNumber);
        Assert.Equal(ControllerHardwareType.SwitchJoyConLeft, leftSlot.HardwareType);

        // Connecting Right Joy-Con auto-combines into Player 1 Combined Joy-Con Pair!
        var combined = mgr.RegisterConnection("jc-right", ControllerHardwareType.SwitchJoyConRight, 0x057E, 0x2007, ConnectionType.Bluetooth);
        Assert.NotNull(combined);
        Assert.Equal(1, combined!.SlotNumber);
        Assert.Equal(ControllerHardwareType.SwitchJoyConDual, combined.HardwareType);
        Assert.True(combined.IsCombinedJoyConPair);
        Assert.Equal(1, mgr.ConnectedCount);
        Assert.True(mgr.HasSeparableJoyConPair());

        // Merged live inputs from Left & Right Joy-Con halves
        mgr.UpdateDeviceInput("jc-left", new DualSenseInputState { LeftStickX = 255, LeftStickY = 128, L1 = true, DPad = DPadDirection.North, IsFullReport = true }, 10, 60);
        mgr.UpdateDeviceInput("jc-right", new DualSenseInputState { RightStickX = 0, RightStickY = 128, Circle = true, R1 = true, IsFullReport = true }, 12, 60);

        var p1 = mgr.GetSlot(1)!;
        Assert.Equal(255, p1.LatestInput.LeftStickX);
        Assert.Equal(0, p1.LatestInput.RightStickX);
        Assert.True(p1.LatestInput.L1);
        Assert.True(p1.LatestInput.R1);
        Assert.True(p1.LatestInput.Circle);
        Assert.True(p1.LatestInput.DPadUp);

        // Split into 2 independent players (P1 = Left, P2 = Right)
        Assert.True(mgr.SplitJoyConPair(1));
        Assert.Equal(2, mgr.ConnectedCount);
        Assert.Equal(ControllerHardwareType.SwitchJoyConLeft, mgr.GetSlot(1)!.HardwareType);
        Assert.Equal(ControllerHardwareType.SwitchJoyConRight, mgr.GetSlot(2)!.HardwareType);
        Assert.True(mgr.HasCombinableJoyCons());

        // Drag & Drop Reorder P1 <-> P2
        Assert.True(mgr.ReorderSlots(1, 2));
        Assert.Equal(ControllerHardwareType.SwitchJoyConRight, mgr.GetSlot(1)!.HardwareType);
        Assert.Equal(ControllerHardwareType.SwitchJoyConLeft, mgr.GetSlot(2)!.HardwareType);
        Assert.Equal(1, mgr.GetSlot(1)!.SlotNumber);
        Assert.Equal(2, mgr.GetSlot(2)!.SlotNumber);

        // Re-combine back into Player 1
        Assert.True(mgr.CombineJoyConPair());
        Assert.Equal(1, mgr.ConnectedCount);
        Assert.True(mgr.GetSlot(1)!.IsCombinedJoyConPair);
    }

    [Fact]
    public void UniversalHidInputParser_ParsesDs4UsbAndSwitchFullReports()
    {
        // DS4 USB report 0x01
        var ds4 = new byte[64];
        ds4[0] = 0x01;
        ds4[1] = 200; // LX
        ds4[2] = 100; // LY
        ds4[3] = 50;  // RX
        ds4[4] = 220; // RY
        ds4[5] = 0x20 | 0x02; // Cross + DPad East
        ds4[6] = 0x03; // L1 + R1
        ds4[8] = 180; // L2
        ds4[9] = 255; // R2

        Assert.True(UniversalHidInputParser.TryParseDualShock4(ds4, ConnectionType.Usb, 1234, out var ds4State));
        Assert.Equal(200, ds4State.LeftStickX);
        Assert.Equal(220, ds4State.RightStickY);
        Assert.True(ds4State.Cross);
        Assert.True(ds4State.DPadRight);
        Assert.True(ds4State.L1);
        Assert.True(ds4State.R1);
        Assert.Equal(180, ds4State.L2Trigger);
        Assert.Equal(255, ds4State.R2Trigger);

        // Switch Pro full report 0x30
        var sw = new byte[49];
        sw[0] = 0x30;
        sw[2] = 0x80; // Battery high
        sw[3] = 0x08; // A button (Circle)
        sw[4] = 0x02; // + (Options)
        sw[5] = 0x80; // ZL
        // Centered 12-bit left stick: 2048 = 0x800 -> b6=0x00, b7=0x08, b8=0x80
        sw[6] = 0x00;
        sw[7] = 0x08;
        sw[8] = 0x80;
        sw[9] = 0x00;
        sw[10] = 0x08;
        sw[11] = 0x80;

        Assert.True(UniversalHidInputParser.TryParseNintendoSwitch(sw, ControllerHardwareType.SwitchProController, 5678, out var swState));
        Assert.True(swState.Circle);
        Assert.True(swState.Options);
        Assert.Equal(255, swState.L2Trigger);
        Assert.InRange(swState.LeftStickX, 126, 130);
        Assert.InRange(swState.LeftStickY, 126, 130);
    }

    [Fact]
    public void EmulationTargetDescriptor_ToStringReturnsCleanDisplayName()
    {
        foreach (var desc in ControllerCatalog.AllEmulationTargets)
        {
            Assert.Equal(desc.DisplayName, desc.ToString());
            Assert.DoesNotContain("EmulationTargetDescriptor", desc.ToString());
        }
    }

    [Fact]
    public void AppSettings_SeedsDefaultAccentSwatchesAndAutoCombine()
    {
        var settings = new AppSettings();
        Assert.True(settings.AutoCombineJoyConPair);
        Assert.NotNull(settings.CustomAccentSwatches);
        Assert.True(settings.CustomAccentSwatches.Count >= 4);
    }
}
