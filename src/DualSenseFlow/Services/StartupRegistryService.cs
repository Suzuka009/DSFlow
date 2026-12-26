using Microsoft.Win32;

namespace DualSenseFlow.Services;

/// <summary>
/// Manages Windows user startup registration under
/// HKCU\Software\Microsoft\Windows\CurrentVersion\Run with the --minimized launch argument.
/// </summary>
public sealed class StartupRegistryService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValueName = "DualSenseFlow";
    public const string MinimizedArgument = "--minimized";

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
