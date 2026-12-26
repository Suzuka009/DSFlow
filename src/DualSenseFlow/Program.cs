using System.Runtime.CompilerServices;

namespace DSFlow;

/// <summary>
/// Custom single-executable dual-mode entry point (<StartupObject>DSFlow.Program</StartupObject>).
/// - Default / --minimized: runs strictly zero-WPF DaemonHost (~4-8 MB RAM).
/// - --ui: runs disposable WPF UI process connected via Named Pipe IPC (exits completely on close/minimize).
/// </summary>
public static class Program
{
    public const string UiMutexName = @"Local\DSFlow_Ui_Mutex";
    public const string UiActivateEventName = @"Local\DSFlow_Ui_Activate_Event";

    [STAThread]
    public static int Main(string[] args)
    {
        bool isUiMode = args.Any(a => a.Equals("--ui", StringComparison.OrdinalIgnoreCase));
        if (isUiMode)
        {
            return RunUiProcess(args);
        }

        return DaemonHost.Run(args);
    }

    /// <summary>
    /// Isolated NoInlining method so the JIT NEVER loads PresentationCore/PresentationFramework/WPF-UI
    /// when DSFlow.exe runs in background Daemon mode.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunUiProcess(string[] args)
    {
        return DualSenseFlow.App.RunDisposableUi(args);
    }
}
