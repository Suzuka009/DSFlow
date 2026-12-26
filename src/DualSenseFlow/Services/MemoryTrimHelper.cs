using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DualSenseFlow.Services;

/// <summary>
/// Aggressive memory floor helper that compacts the .NET Workstation GC heap
/// and trims the OS working set via Win32 psapi.dll EmptyWorkingSet so the
/// zero-WPF background daemon stays at ~4–8 MB RAM.
/// </summary>
public static class MemoryTrimHelper
{
    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(nint hProcess);

    public static void CompactAndTrimWorkingSet()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);

            using var proc = Process.GetCurrentProcess();
            EmptyWorkingSet(proc.Handle);
        }
        catch
        {
            // Safe no-op if OS trims are restricted
        }
    }
}
