using Microsoft.Win32;

namespace DualSenseFlow.Services;

/// <summary>
/// Manages Windows user startup registration under
/// HKCU\Software\Microsoft\Windows\CurrentVersion\Run for "DSFlow" with --minimized,
/// automatically cleaning up any legacy "DualSenseFlow" startup entry.
/// </summary>
public sealed class StartupRegistryService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValueName = "DSFlow";
    private const string LegacyRegistryValueName = "DualSenseFlow";
    public const string MinimizedArgument = "--minimized";

    /// <summary>
    /// If a legacy "DualSenseFlow" Run entry exists from earlier versions, migrates it cleanly
    /// to "DSFlow" pointing to the current DSFlow.exe --minimized and deletes the legacy key.
    /// </summary>
    public void MigrateLegacyEntryIfNeeded()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null)
                return;

            var legacyVal = key.GetValue(LegacyRegistryValueName) as string;
            if (string.IsNullOrWhiteSpace(legacyVal))
                return;

            var currentVal = key.GetValue(AppRegistryValueName) as string;
            if (string.IsNullOrWhiteSpace(currentVal))
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppRegistryValueName, $"\"{exePath}\" {MinimizedArgument}", RegistryValueKind.String);
                }
            }

            key.DeleteValue(LegacyRegistryValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Ignore registry access issues
        }
    }

    public bool IsStartWithWindowsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var existing = key?.GetValue(AppRegistryValueName) as string;
            return !string.IsNullOrWhiteSpace(existing);
        }
        catch
        {
            return false;
        }
    }

    public bool SetStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
                return false;

            // Always remove legacy "DualSenseFlow" entry so Windows never retains a broken path
            if (key.GetValue(LegacyRegistryValueName) is not null)
            {
                key.DeleteValue(LegacyRegistryValueName, throwOnMissingValue: false);
            }

            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                    return false;

                string command = $"\"{exePath}\" {MinimizedArgument}";
                key.SetValue(AppRegistryValueName, command, RegistryValueKind.String);
            }
            else
            {
                if (key.GetValue(AppRegistryValueName) is not null)
                {
                    key.DeleteValue(AppRegistryValueName, throwOnMissingValue: false);
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
