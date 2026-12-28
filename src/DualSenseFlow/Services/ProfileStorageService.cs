using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DualSenseFlow.Core.Models;
using DualSenseFlow.Core.Profiles;

namespace DualSenseFlow.Services;

/// <summary>
/// Persists JSON controller profiles and application settings strictly under
/// %LocalAppData%\DSFlow (Environment.SpecialFolder.LocalApplicationData).
/// Automatically migrates legacy %LocalAppData%\DualSenseFlow data on first launch.
/// Never writes any files or folders next to DSFlow.exe.
/// Seeds curated built-in profiles on first run with "Default (Rainbow Flow)" active.
/// </summary>
public sealed class ProfileStorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _baseDirectory;
    private readonly string _profilesDirectory;
    private readonly string _settingsFilePath;
    private readonly List<ControllerProfile> _profiles = [];

    public AppSettings Settings { get; private set; } = new();
    public IReadOnlyList<ControllerProfile> Profiles => _profiles;
    public ControllerProfile ActiveProfile { get; private set; }
    public string StorageDirectory => _baseDirectory;

    public event Action? ProfilesChanged;
    public event Action<ControllerProfile>? ActiveProfileChanged;

    public static string DefaultDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DSFlow");

    /// <summary>
    /// Centralized Roaming AppData folder (%AppData%\DSFlow) for Controller Packs and Driver caches.
    /// </summary>
    public static string DefaultRoamingDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DSFlow");

    public static string LegacyDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DualSenseFlow");

    public ProfileStorageService(string? overrideBaseDirectory = null)
    {
        if (overrideBaseDirectory is null)
        {
            MigrateLegacyDataDirectoryIfNeeded(LegacyDataDirectory, DefaultDataDirectory);
        }

        _baseDirectory = overrideBaseDirectory ?? DefaultDataDirectory;
        _profilesDirectory = Path.Combine(_baseDirectory, "profiles");
        _settingsFilePath = Path.Combine(_baseDirectory, "settings.json");

        Directory.CreateDirectory(_baseDirectory);
        Directory.CreateDirectory(_profilesDirectory);

        LoadSettings();
        LoadOrSeedProfiles();

        ActiveProfile = _profiles.FirstOrDefault(p => p.Id == Settings.ActiveProfileId)
                        ?? _profiles.FirstOrDefault(p => p.Id == ProfilePresets.DefaultProfileId)
                        ?? _profiles[0];

        Settings.ActiveProfileId = ActiveProfile.Id;
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                string json = File.ReadAllText(_settingsFilePath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (parsed is not null)
                {
                    if (parsed.CustomColorSwatches is null || parsed.CustomColorSwatches.Count == 0)
                        parsed.CustomColorSwatches = ColorSwatchItem.CreateDefaults();
                    if (parsed.CustomAccentSwatches is null || parsed.CustomAccentSwatches.Count == 0)
                        parsed.CustomAccentSwatches = ColorSwatchItem.CreateDefaultAccents();
                    Settings = parsed;
                    return;
                }
            }
        }
        catch
        {
            // Recover gracefully with defaults
        }

        Settings = new AppSettings();
        SaveSettings();
    }

    private void LoadOrSeedProfiles()
    {
        _profiles.Clear();

        foreach (string file in Directory.GetFiles(_profilesDirectory, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file);
                var profile = JsonSerializer.Deserialize<ControllerProfile>(json, JsonOptions);
                if (profile is not null && !string.IsNullOrWhiteSpace(profile.Id))
                {
                    // Migrate legacy pre-v1.4.0 profiles that only saved emulationMode
                    if (!json.Contains("\"emulationTarget\"", StringComparison.OrdinalIgnoreCase))
                    {
                        profile.EmulationTarget = ControllerCatalog.FromLegacyViGEmMode(profile.EmulationMode);
                    }
                    // Older builds saved this preset with an Xbox 360 target despite "emulation off"
                    if (profile is { IsBuiltIn: true, Id: "desktop-couch", EmulationMode: VirtualControllerMode.Off })
                    {
                        profile.EmulationTarget = EmulationTargetMode.Off;
                    }
                    profile.Remapper ??= new DualSenseFlow.Core.Remapping.RemapperProfileConfig();
                    if (profile is { IsBuiltIn: true, Id: "desktop-couch" } && profile.Remapper.MappedCount() == 0)
                    {
                        profile.Remapper = DualSenseFlow.Core.Remapping.RemapperProfileConfig.CreateDesktopMousePreset();
                    }
                    _profiles.Add(profile);
                }
            }
            catch
            {
                // Skip corrupted JSON rather than crashing startup
            }
        }

        if (_profiles.Count == 0)
        {
            foreach (var preset in ProfilePresets.CreateDefaults())
            {
                _profiles.Add(preset);
                WriteProfileToDisk(preset);
            }
        }
        else
        {
            // Keep default profile first in list for tidy UX
            _profiles.Sort((a, b) =>
            {
                if (a.Id == ProfilePresets.DefaultProfileId) return -1;
                if (b.Id == ProfilePresets.DefaultProfileId) return 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    public void SaveSettings()
    {
        try
        {
            string json = JsonSerializer.Serialize(Settings, JsonOptions);
            WriteAtomically(_settingsFilePath, json);
        }
        catch
        {
            // Avoid crashing if disk is momentarily locked
        }
    }

    public void SaveProfile(ControllerProfile profile)
    {
        int idx = _profiles.FindIndex(p => p.Id == profile.Id);
        if (idx >= 0)
        {
            _profiles[idx] = profile;
        }
        else
        {
            _profiles.Add(profile);
        }

        WriteProfileToDisk(profile);
        ProfilesChanged?.Invoke();
    }

    public ControllerProfile CreateNewProfile(string name, string? description = null)
    {
        var profile = new ControllerProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? $"Profile {_profiles.Count + 1}" : name.Trim(),
            Description = description ?? "Custom DualSense profile with Rainbow RGB cycling.",
            IsBuiltIn = false
        };

        _profiles.Add(profile);
        WriteProfileToDisk(profile);
        ProfilesChanged?.Invoke();
        return profile;
    }

    public ControllerProfile DuplicateProfile(ControllerProfile source, string? newName = null)
    {
        string targetName = string.IsNullOrWhiteSpace(newName) ? $"{source.Name} (Copy)" : newName.Trim();
        var copy = source.Clone(targetName, clearBuiltIn: true);
        _profiles.Add(copy);
        WriteProfileToDisk(copy);
        ProfilesChanged?.Invoke();
        return copy;
    }

    public bool DeleteProfile(string profileId)
    {
        if (_profiles.Count <= 1)
            return false;

        var target = _profiles.FirstOrDefault(p => p.Id == profileId);
        if (target is null)
            return false;

        _profiles.Remove(target);
        try
        {
            string path = GetProfilePath(profileId);
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { /* ignore */ }

        if (ActiveProfile.Id == profileId)
        {
            SetActiveProfile(_profiles[0].Id);
        }

        ProfilesChanged?.Invoke();
        return true;
    }

    public bool SetActiveProfile(string profileId)
    {
        var match = _profiles.FirstOrDefault(p => p.Id == profileId);
        if (match is null)
            return false;

        ActiveProfile = match;
        Settings.ActiveProfileId = match.Id;
        SaveSettings();
        ActiveProfileChanged?.Invoke(match);
        return true;
    }

    public void ResetBuiltInDefaults()
    {
        foreach (var preset in ProfilePresets.CreateDefaults())
        {
            SaveProfile(preset);
        }
        SetActiveProfile(ProfilePresets.DefaultProfileId);
    }

    public string ExportBackupJson() =>
        ProfileBackupConverter.ExportDsFlowBackupJson(Settings, _profiles);

    public (bool Success, string Message) ImportBackupJson(string json)
    {
        var parsed = ProfileBackupConverter.ParseBackupJson(json);
        if (!parsed.Success)
            return (false, parsed.Message);

        if (string.Equals(parsed.SourceFormat, "DSFlow", StringComparison.OrdinalIgnoreCase))
        {
            // Replace or merge profiles from a native DSFlow backup
            foreach (var profile in parsed.Profiles)
            {
                profile.Remapper ??= new DualSenseFlow.Core.Remapping.RemapperProfileConfig();
                SaveProfile(profile);
            }

            if (parsed.Settings is not null)
            {
                parsed.Settings.CustomColorSwatches = parsed.Settings.CustomColorSwatches is { Count: > 0 }
                    ? parsed.Settings.CustomColorSwatches
                    : ColorSwatchItem.CreateDefaults();
                parsed.Settings.CustomAccentSwatches = parsed.Settings.CustomAccentSwatches is { Count: > 0 }
                    ? parsed.Settings.CustomAccentSwatches
                    : ColorSwatchItem.CreateDefaultAccents();
                Settings = parsed.Settings;
                SaveSettings();
            }
        }
        else
        {
            // NovaDock import: preserve existing DualSense profiles while adding all imported profiles
            foreach (var profile in parsed.Profiles)
            {
                SaveProfile(profile);
            }

            if (parsed.Settings is not null)
            {
                Settings.RemappingEnabled = parsed.Settings.RemappingEnabled;
                Settings.ToggleRemappingComboEnabled = parsed.Settings.ToggleRemappingComboEnabled;
                Settings.RemapTriggerThreshold = parsed.Settings.RemapTriggerThreshold;
                Settings.RemapTurboRateHz = parsed.Settings.RemapTurboRateHz;
                Settings.EnableLowBatteryNotifications = parsed.Settings.EnableLowBatteryNotifications;
                Settings.LowBatteryThresholdPercent = parsed.Settings.LowBatteryThresholdPercent;
                SaveSettings();
            }
        }

        if (!string.IsNullOrWhiteSpace(parsed.ActiveProfileId))
        {
            SetActiveProfile(parsed.ActiveProfileId);
        }

        ProfilesChanged?.Invoke();
        return (true, parsed.Message);
    }

    private string GetProfilePath(string id)
    {
        string safe = string.Concat(id.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
        if (string.IsNullOrEmpty(safe)) safe = "profile";
        return Path.Combine(_profilesDirectory, $"{safe}.json");
    }

    private void WriteProfileToDisk(ControllerProfile profile)
    {
        try
        {
            string json = JsonSerializer.Serialize(profile, JsonOptions);
            WriteAtomically(GetProfilePath(profile.Id), json);
        }
        catch
        {
            // Ignore transient IO failures
        }
    }

    // A crash or power cut mid-write must not leave a truncated JSON file behind
    private static void WriteAtomically(string path, string contents)
    {
        string temp = $"{path}.{Environment.CurrentManagedThreadId}.tmp";
        File.WriteAllText(temp, contents);
        File.Move(temp, path, overwrite: true);
    }

    private static void MigrateLegacyDataDirectoryIfNeeded(string legacyDir, string targetDir)
    {
        try
        {
            if (Directory.Exists(targetDir) || !Directory.Exists(legacyDir))
                return;

            CopyDirectoryRecursive(legacyDir, targetDir);
        }
        catch
        {
            // Never fail app startup if legacy migration encounters a locked file
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        foreach (string file in Directory.GetFiles(sourceDir))
        {
            string destFile = Path.Combine(destDir, Path.GetFileName(file));
            if (!File.Exists(destFile))
            {
                File.Copy(file, destFile, overwrite: false);
            }
        }

        foreach (string subDir in Directory.GetDirectories(sourceDir))
        {
            string destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
            CopyDirectoryRecursive(subDir, destSubDir);
        }
    }
}
