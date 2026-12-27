using Xunit;
using DualSenseFlow.Core.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Profiles;

namespace DualSenseFlow.Tests;

public sealed class V141BugfixTests
{
    [Fact]
    public void DesktopCouchPreset_DoesNotSpawnAVirtualPad()
    {
        var preset = ProfilePresets.CreateDefaults().Single(p => p.Id == "desktop-couch");

        Assert.Equal(EmulationTargetMode.Off, preset.EmulationTarget);
    }

    [Fact]
    public void ReleaseAndReset_ReleasesAHeldTouchpadClickOnce()
    {
        var touchpad = new TouchpadProcessor();
        var pressed = DualSenseInputState.Neutral with { TouchpadClick = true, IsFullReport = true };
        var down = touchpad.Process(pressed, new TouchpadSettings { EnableTouchpadMouse = true }, nowMs: 0);
        Assert.True(down.LeftDown);

        Assert.True(touchpad.ReleaseAndReset().LeftUp);
        Assert.False(touchpad.ReleaseAndReset().HasAction);
    }

    [Fact]
    public void AppSettings_DefaultsToTaskbarMinimizeAndCloseToTray()
    {
        var settings = new AppSettings();
        Assert.False(settings.MinimizeToTray);
        Assert.True(settings.CloseToTray);
    }
}
