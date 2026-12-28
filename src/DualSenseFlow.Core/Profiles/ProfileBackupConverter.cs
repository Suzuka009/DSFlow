using System.Text.Json;
using System.Text.Json.Serialization;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Remapping;

namespace DualSenseFlow.Core.Profiles;

public sealed record DsFlowBackupBundle(
    int BackupVersion,
    string AppName,
    DateTimeOffset ExportedAtUtc,
    AppSettings Settings,
    List<ControllerProfile> Profiles);

public sealed record BackupImportResult(
    bool Success,
    string SourceFormat,
    AppSettings? Settings,
    List<ControllerProfile> Profiles,
    string? ActiveProfileId,
    string Message);

/// <summary>
/// Exports and imports DSFlow profiles + settings JSON backups, and transparently imports
/// NovaDock backup files (novadock-profiles.json / config.json) into native DSFlow profiles.
/// </summary>
public static class ProfileBackupConverter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string ExportDsFlowBackupJson(AppSettings settings, IEnumerable<ControllerProfile> profiles)
    {
        var bundle = new DsFlowBackupBundle(
            BackupVersion: 1,
            AppName: "DSFlow",
            ExportedAtUtc: DateTimeOffset.UtcNow,
            Settings: settings,
            Profiles: profiles.Select(p => p.Clone()).ToList());

        return JsonSerializer.Serialize(bundle, JsonOptions);
    }

    public static BackupImportResult ParseBackupJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new BackupImportResult(false, "Unknown", null, [], null, "Backup file is empty.");

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new BackupImportResult(false, "Unknown", null, [], null, "Backup JSON must be an object.");

            // 1. Native DSFlow backup format (has appName == "DSFlow" or backupVersion)
            if (root.TryGetProperty("backupVersion", out _) ||
                (root.TryGetProperty("appName", out var appEl) &&
                 string.Equals(appEl.GetString(), "DSFlow", StringComparison.OrdinalIgnoreCase)))
            {
                var bundle = JsonSerializer.Deserialize<DsFlowBackupBundle>(json, JsonOptions);
                if (bundle?.Profiles is { Count: > 0 })
                {
                    foreach (var p in bundle.Profiles)
                    {
                        p.Remapper ??= new RemapperProfileConfig();
                    }

                    string activeId = bundle.Settings?.ActiveProfileId ?? bundle.Profiles[0].Id;
                    return new BackupImportResult(
                        true,
                        "DSFlow",
                        bundle.Settings,
                        bundle.Profiles,
                        activeId,
                        $"Imported {bundle.Profiles.Count} DSFlow profile(s) and settings.");
                }
            }

            // 2. NovaDock backup format (profiles[] with buttons, turbo, left_stick, right_stick, gyro)
            if (root.TryGetProperty("profiles", out var profilesEl) && profilesEl.ValueKind == JsonValueKind.Array)
            {
                var importedProfiles = new List<ControllerProfile>();
                int activeIndex = root.TryGetProperty("active_profile", out var actEl) && actEl.TryGetInt32(out int ai) ? ai : 0;

                foreach (var item in profilesEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    importedProfiles.Add(ConvertNovaDockProfile(item, importedProfiles.Count + 1));
                }

                if (importedProfiles.Count == 0)
                    return new BackupImportResult(false, "NovaDock", null, [], null, "No valid profiles found in backup.");

                var settings = new AppSettings();
                if (root.TryGetProperty("mapping_enabled", out var mapEl) && mapEl.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    settings.RemappingEnabled = mapEl.GetBoolean();

                if (root.TryGetProperty("settings", out var sEl) && sEl.ValueKind == JsonValueKind.Object)
                {
                    if (sEl.TryGetProperty("toggle_combo", out var tc) && tc.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        settings.ToggleRemappingComboEnabled = tc.GetBoolean();
                    if (sEl.TryGetProperty("trigger_threshold", out var tt) && tt.TryGetDouble(out double tv))
                        settings.RemapTriggerThreshold = Math.Clamp(tv, 0.1, 0.95);
                    if (sEl.TryGetProperty("turbo_rate", out var tr) && tr.TryGetInt32(out int trv))
                        settings.RemapTurboRateHz = Math.Clamp(trv, 2, 30);
                    if (sEl.TryGetProperty("low_battery_alert", out var lba) && lba.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        settings.EnableLowBatteryNotifications = lba.GetBoolean();
                    if (sEl.TryGetProperty("low_battery_level", out var lbl) && lbl.TryGetInt32(out int lbv))
                        settings.LowBatteryThresholdPercent = Math.Clamp(lbv, 5, 50);
                }

                activeIndex = Math.Clamp(activeIndex, 0, importedProfiles.Count - 1);
                settings.ActiveProfileId = importedProfiles[activeIndex].Id;

                return new BackupImportResult(
                    true,
                    "NovaDock",
                    settings,
                    importedProfiles,
                    importedProfiles[activeIndex].Id,
                    $"Imported {importedProfiles.Count} NovaDock profile(s) with button, turbo, stick & gyro mappings.");
            }

            return new BackupImportResult(false, "Unknown", null, [], null, "File is not a valid DSFlow or NovaDock backup.");
        }
        catch (Exception ex)
        {
            return new BackupImportResult(false, "Unknown", null, [], null, $"Couldn't parse backup JSON: {ex.Message}");
        }
    }

    private static ControllerProfile ConvertNovaDockProfile(JsonElement el, int index)
    {
        string name = el.TryGetProperty("name", out var nEl) && !string.IsNullOrWhiteSpace(nEl.GetString())
            ? nEl.GetString()!.Trim()
            : $"Imported Profile {index}";

        var remap = new RemapperProfileConfig();

        if (el.TryGetProperty("buttons", out var btnsEl) && btnsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in btnsEl.EnumerateObject())
            {
                string? canonical = RemapControlIds.NormalizeAlias(prop.Name);
                string? action = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() : null;
                if (canonical is not null && !string.IsNullOrWhiteSpace(action))
                    remap.Buttons[canonical] = action.Trim();
            }
        }

        if (el.TryGetProperty("turbo", out var turboEl) && turboEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in turboEl.EnumerateObject())
            {
                string? canonical = RemapControlIds.NormalizeAlias(prop.Name);
                if (canonical is not null && prop.Value.ValueKind == JsonValueKind.True)
                    remap.Turbo[canonical] = true;
            }
        }

        if (el.TryGetProperty("left_stick", out var lsEl) && lsEl.ValueKind == JsonValueKind.Object)
            remap.LeftStick = ParseStick(lsEl);
        if (el.TryGetProperty("right_stick", out var rsEl) && rsEl.ValueKind == JsonValueKind.Object)
            remap.RightStick = ParseStick(rsEl);

        var gyro = new GyroSettings();
        if (el.TryGetProperty("gyro", out var gEl) && gEl.ValueKind == JsonValueKind.Object)
        {
            bool enabled = gEl.TryGetProperty("enabled", out var ge) && ge.ValueKind == JsonValueKind.True;
            gyro.OutputMode = enabled ? GyroOutputMode.Mouse : GyroOutputMode.Off;
            if (gEl.TryGetProperty("sensitivity", out var gs) && gs.TryGetDouble(out double sv))
            {
                gyro.SensitivityX = Math.Clamp(sv / 3.0, 0.2, 4.0);
                gyro.SensitivityY = gyro.SensitivityX;
            }
            if (gEl.TryGetProperty("invert_x", out var ix) && ix.ValueKind is JsonValueKind.True or JsonValueKind.False)
                gyro.InvertX = ix.GetBoolean();
            if (gEl.TryGetProperty("invert_y", out var iy) && iy.ValueKind is JsonValueKind.True or JsonValueKind.False)
                gyro.InvertY = iy.GetBoolean();
            if (gEl.TryGetProperty("activation", out var act) && act.ValueKind == JsonValueKind.String)
            {
                gyro.ActivationMode = act.GetString()?.ToLowerInvariant() switch
                {
                    "always" => GyroActivationMode.AlwaysOn,
                    "lb" or "l1" => GyroActivationMode.HoldL1,
                    _ => GyroActivationMode.HoldL2
                };
            }
        }

        return new ControllerProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Description = $"Imported from NovaDock ({remap.MappedCount()} mapping(s)).",
            IsBuiltIn = false,
            Remapper = remap,
            Gyro = gyro,
            Sticks = new StickDeadzoneSettings
            {
                LeftDeadzone = remap.LeftStick.Deadzone,
                RightDeadzone = remap.RightStick.Deadzone
            }
        };
    }

    private static StickRemapConfig ParseStick(JsonElement el)
    {
        var cfg = new StickRemapConfig();
        if (el.TryGetProperty("mode", out var mEl) && mEl.ValueKind == JsonValueKind.String)
        {
            cfg.Mode = mEl.GetString()?.ToLowerInvariant() switch
            {
                "mouse" => StickRemapMode.Mouse,
                "wasd" => StickRemapMode.Wasd,
                "arrows" => StickRemapMode.Arrows,
                "scroll" => StickRemapMode.Scroll,
                _ => StickRemapMode.Off
            };
        }
        if (el.TryGetProperty("speed", out var sEl) && sEl.TryGetDouble(out double sp))
            cfg.Speed = Math.Clamp(sp, 1.0, 10.0);
        if (el.TryGetProperty("deadzone", out var dEl) && dEl.TryGetDouble(out double dz))
            cfg.Deadzone = Math.Clamp(dz, 0.0, 0.40);
        return cfg;
    }
}
