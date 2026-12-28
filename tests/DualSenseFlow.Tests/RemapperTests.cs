using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Profiles;
using DualSenseFlow.Core.Remapping;
using Xunit;

namespace DualSenseFlow.Tests;

public sealed class RemapperTests
{
    private sealed class MockRemapSink : IRemapOutputSink
    {
        public List<string> Events { get; } = [];
        public int TotalMouseDx { get; private set; }
        public int TotalMouseDy { get; private set; }
        public int TotalWheelV { get; private set; }
        public int TotalWheelH { get; private set; }

        public void PressAction(string action) => Events.Add($"+{action}");
        public void ReleaseAction(string action) => Events.Add($"-{action}");
        public void SetKeyState(string keyName, bool isDown) => Events.Add(isDown ? $"+K:{keyName}" : $"-K:{keyName}");
        public void MoveMouse(int dx, int dy) { TotalMouseDx += dx; TotalMouseDy += dy; }
        public void ScrollWheel(int notches, bool horizontal)
        {
            if (horizontal) TotalWheelH += notches;
            else TotalWheelV += notches;
        }
    }

    [Fact]
    public void ActionCatalog_ParsesCombosFormatsModifierOrderAndDetectsWheel()
    {
        Assert.Equal(["Ctrl", "Shift", "Esc"], RemapActionCatalog.ParseAction("Ctrl+Shift+Esc"));
        Assert.Equal(["Mouse Left"], RemapActionCatalog.ParseAction("Mouse Left"));
        Assert.Equal(["Volume Up"], RemapActionCatalog.ParseAction("Volume Up"));
        Assert.Equal(["W"], RemapActionCatalog.ParseAction("W+UnknownFakeToken"));

        Assert.Equal("Ctrl+Shift+S", RemapActionCatalog.FormatCombo(["S", "Shift", "Ctrl"]));
        Assert.Equal("Win+Shift+S", RemapActionCatalog.FormatCombo(["S", "Win", "Shift"]));

        Assert.True(RemapActionCatalog.HasWheel("Wheel Up"));
        Assert.True(RemapActionCatalog.HasWheel("Ctrl+Wheel Down"));
        Assert.False(RemapActionCatalog.HasWheel("Ctrl+C"));

        Assert.Equal(RemapControlIds.Cross, RemapControlIds.NormalizeAlias("A"));
        Assert.Equal(RemapControlIds.Create, RemapControlIds.NormalizeAlias("Back"));
        Assert.Equal(RemapControlIds.Ps, RemapControlIds.NormalizeAlias("Home"));
    }

    [Fact]
    public void RemapperProcessor_PressesReleasesButtonsCombosTriggersAndTurbo()
    {
        var sink = new MockRemapSink();
        var proc = new RemapperProcessor(sink);
        var cfg = new RemapperProfileConfig
        {
            Buttons =
            {
                [RemapControlIds.Cross] = "Mouse Left",
                [RemapControlIds.L2] = "Ctrl+C",
                [RemapControlIds.Circle] = "Space"
            },
            Turbo =
            {
                [RemapControlIds.Circle] = true
            }
        };

        // Press Cross & pull L2 past 50% threshold
        var st1 = DualSenseInputState.Neutral with { Cross = true, L2Trigger = 160 };
        proc.ProcessFrame(in st1, cfg, remappingEnabled: true, toggleComboEnabled: true, triggerThreshold: 0.5, turboRateHz: 10, timestampSec: 1.00);
        Assert.Contains("+Mouse Left", sink.Events);
        Assert.Contains("+Ctrl+C", sink.Events);

        // Release both -> cleanly releases actions
        var neutral = DualSenseInputState.Neutral;
        proc.ProcessFrame(in neutral, cfg, remappingEnabled: true, toggleComboEnabled: true, triggerThreshold: 0.5, turboRateHz: 10, timestampSec: 1.05);
        Assert.Contains("-Mouse Left", sink.Events);
        Assert.Contains("-Ctrl+C", sink.Events);

        // Turbo at 10 Hz toggles every 0.05s while held
        sink.Events.Clear();
        var holdCircle = DualSenseInputState.Neutral with { Circle = true };
        proc.ProcessFrame(in holdCircle, cfg, true, true, 0.5, 10, 2.00);
        proc.ProcessFrame(in holdCircle, cfg, true, true, 0.5, 10, 2.06);
        proc.ProcessFrame(in holdCircle, cfg, true, true, 0.5, 10, 2.12);
        Assert.Equal(["+Space", "-Space", "+Space"], sink.Events);

        // ReleaseAll cleanly releases currently held Space
        proc.ReleaseAll();
        Assert.Equal("-Space", sink.Events[^1]);
    }

    [Fact]
    public void RemapperProcessor_HomePlusBackComboTogglesWithReleaseLatch()
    {
        var sink = new MockRemapSink();
        var proc = new RemapperProcessor(sink);
        var cfg = new RemapperProfileConfig
        {
            Buttons =
            {
                [RemapControlIds.Create] = "Esc",
                [RemapControlIds.Ps] = "Win"
            }
        };

        // Press PS + Create together while remapping is OFF -> returns toggled=true, no stray Esc/Win pressed
        var combo = DualSenseInputState.Neutral with { PsButton = true, Create = true };
        bool toggled = proc.ProcessFrame(in combo, cfg, remappingEnabled: false, toggleComboEnabled: true, 0.5, 12, 1.00);
        Assert.True(toggled);
        Assert.Empty(sink.Events);

        // Release PS first while Create is still briefly held -> latch MUST prevent Esc from firing!
        var stillHoldingCreate = DualSenseInputState.Neutral with { PsButton = false, Create = true };
        bool toggled2 = proc.ProcessFrame(in stillHoldingCreate, cfg, remappingEnabled: true, toggleComboEnabled: true, 0.5, 12, 1.04);
        Assert.False(toggled2);
        Assert.Empty(sink.Events);

        // Release both -> latch clears
        var neutral = DualSenseInputState.Neutral;
        proc.ProcessFrame(in neutral, cfg, remappingEnabled: true, toggleComboEnabled: true, 0.5, 12, 1.08);

        // Now pressing Create alone fires Esc cleanly
        proc.ProcessFrame(in stillHoldingCreate, cfg, remappingEnabled: true, toggleComboEnabled: true, 0.5, 12, 1.12);
        Assert.Equal(["+Esc"], sink.Events);
    }

    [Fact]
    public void RemapperProcessor_DrivesStickMouseScrollAndWasdWithCleanRelease()
    {
        var sink = new MockRemapSink();
        var proc = new RemapperProcessor(sink);
        var cfg = new RemapperProfileConfig
        {
            LeftStick = new StickRemapConfig { Mode = StickRemapMode.Mouse, Speed = 5.0, Deadzone = 0.10 },
            RightStick = new StickRemapConfig { Mode = StickRemapMode.Wasd, Speed = 5.0, Deadzone = 0.10 }
        };

        // Push Left Stick full right (255), Right Stick full up (0)
        var pushed = DualSenseInputState.Neutral with { LeftStickX = 255, LeftStickY = 128, RightStickX = 128, RightStickY = 0 };
        proc.ProcessFrame(in pushed, cfg, true, true, 0.5, 12, 1.00);
        proc.ProcessFrame(in pushed, cfg, true, true, 0.5, 12, 1.03);

        Assert.True(sink.TotalMouseDx > 0);
        Assert.Contains("+K:W", sink.Events);

        // Return to center -> releases W
        var center = DualSenseInputState.Neutral;
        proc.ProcessFrame(in center, cfg, true, true, 0.5, 12, 1.06);
        Assert.Contains("-K:W", sink.Events);
    }

    [Fact]
    public void ProfileBackupConverter_RoundTripsDsFlowAndImportsNovaDockConfig()
    {
        var settings = new AppSettings { RemappingEnabled = true, RemapTurboRateHz = 18, RemapTriggerThreshold = 0.35 };
        var profiles = ProfilePresets.CreateDefaults();

        string exported = ProfileBackupConverter.ExportDsFlowBackupJson(settings, profiles);
        var dsFlowParsed = ProfileBackupConverter.ParseBackupJson(exported);

        Assert.True(dsFlowParsed.Success);
        Assert.Equal("DSFlow", dsFlowParsed.SourceFormat);
        Assert.Equal(profiles.Count, dsFlowParsed.Profiles.Count);
        Assert.True(dsFlowParsed.Settings!.RemappingEnabled);
        Assert.Equal(18, dsFlowParsed.Settings.RemapTurboRateHz);

        // Real NovaDock config.json format import
        const string novaDockJson = """
            {
              "version": 1,
              "mapping_enabled": true,
              "active_profile": 1,
              "profiles": [
                {
                  "name": "Default",
                  "buttons": {},
                  "turbo": {},
                  "left_stick": { "mode": "off", "speed": 5, "deadzone": 0.1 },
                  "right_stick": { "mode": "off", "speed": 5, "deadzone": 0.1 },
                  "gyro": { "enabled": false, "sensitivity": 3.0, "activation": "always", "axis": "yaw", "invert_x": false, "invert_y": false }
                },
                {
                  "name": "Desktop mouse",
                  "buttons": { "A": "Mouse Left", "B": "Mouse Right", "Touchpad": "Alt+Tab", "Back": "Esc" },
                  "turbo": { "A": true },
                  "left_stick": { "mode": "mouse", "speed": 6, "deadzone": 0.12 },
                  "right_stick": { "mode": "scroll", "speed": 4, "deadzone": 0.15 },
                  "gyro": { "enabled": true, "sensitivity": 4.5, "activation": "LT", "axis": "yaw", "invert_x": true, "invert_y": false }
                }
              ],
              "settings": {
                "toggle_combo": true,
                "trigger_threshold": 0.4,
                "turbo_rate": 16,
                "low_battery_alert": true,
                "low_battery_level": 25
              }
            }
            """;

        var novaParsed = ProfileBackupConverter.ParseBackupJson(novaDockJson);
        Assert.True(novaParsed.Success);
        Assert.Equal("NovaDock", novaParsed.SourceFormat);
        Assert.Equal(2, novaParsed.Profiles.Count);

        var desktop = novaParsed.Profiles[1];
        Assert.Equal("Desktop mouse", desktop.Name);
        Assert.Equal("Mouse Left", desktop.Remapper.Buttons[RemapControlIds.Cross]);
        Assert.Equal("Mouse Right", desktop.Remapper.Buttons[RemapControlIds.Circle]);
        Assert.Equal("Alt+Tab", desktop.Remapper.Buttons[RemapControlIds.Touchpad]);
        Assert.Equal("Esc", desktop.Remapper.Buttons[RemapControlIds.Create]);
        Assert.True(desktop.Remapper.Turbo[RemapControlIds.Cross]);
        Assert.Equal(StickRemapMode.Mouse, desktop.Remapper.LeftStick.Mode);
        Assert.Equal(StickRemapMode.Scroll, desktop.Remapper.RightStick.Mode);
        Assert.Equal(GyroOutputMode.Mouse, desktop.Gyro.OutputMode);
        Assert.True(desktop.Gyro.InvertX);
        Assert.Equal(16, novaParsed.Settings!.RemapTurboRateHz);
        Assert.Equal(0.4, novaParsed.Settings.RemapTriggerThreshold, precision: 2);
    }
}
