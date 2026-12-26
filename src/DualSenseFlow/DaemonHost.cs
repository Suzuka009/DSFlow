using System.Diagnostics;
using DualSenseFlow.Services;

namespace DSFlow;

/// <summary>
/// Strict Zero-WPF background daemon host.
/// References ZERO System.Windows.* or Wpf.Ui.* types so WPF/DirectX assemblies are NEVER loaded
/// into the resident background process, keeping idle RAM at ~4–8 MB.
/// </summary>
internal static class DaemonHost
{
    public const string DaemonMutexName = @"Local\DSFlow_Daemon_Mutex";
    public const string OpenUiEventName = @"Local\DSFlow_OpenUi_Event";

    public static int Run(string[] args)
    {
        bool startMinimized = args.Any(a =>
            a.Equals(StartupRegistryService.MinimizedArgument, StringComparison.OrdinalIgnoreCase) ||
            a.Equals("-m", StringComparison.OrdinalIgnoreCase));

        using var daemonMutex = new Mutex(initiallyOwned: true, DaemonMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Daemon is already running! If user double-clicked DSFlow.exe (not --minimized),
            // signal the daemon to launch/focus the disposable --ui process.
            if (!startMinimized)
            {
                SignalExistingDaemonToOpenUi();
            }
            return 0;
        }

        using var openUiEvent = new EventWaitHandle(false, EventResetMode.AutoReset, OpenUiEventName);
        using var shutdownCts = new CancellationTokenSource();

        // Construct ultra-lightweight pure-C# hardware & tray services (ZERO WPF, ZERO WinForms)
        using var hidService = new DualSenseHidService();
        using var rgbService = new RgbAnimationService(hidService);
        using var viGEmService = new ViGEmService();
        var touchpadGyroService = new TouchpadGyroService();
        var profileStorage = new ProfileStorageService();
        var startupRegistry = new StartupRegistryService();

        using var coordinator = new ControllerCoordinatorService(
            hidService,
            rgbService,
            viGEmService,
            touchpadGyroService,
            profileStorage,
            startupRegistry);

        NativeTrayService? trayService = null;
        void RequestExit() => trayService?.RequestQuit();

        using var updater = new GitHubUpdateService(profileStorage, RequestExit);
        using var ipcServer = new IpcServerService(coordinator, updater, RequestExit);

        trayService = new NativeTrayService(
            coordinator,
            updater,
            openUiAction: LaunchOrFocusUiProcess,
            exitAction: RequestExit);

        // Start background engine immediately (HID auto-detect + Continuous RGB Rainbow Cycle + ViGEm)
        coordinator.Start();
        ipcServer.Start();
        updater.ScheduleStartupCheckIfEnabled();

        // Background listener for second-instance DSFlow.exe launches -> spawns --ui
        var listenerTask = Task.Run(() =>
        {
            var handles = new WaitHandle[] { openUiEvent, shutdownCts.Token.WaitHandle };
            while (!shutdownCts.IsCancellationRequested)
            {
                int idx = WaitHandle.WaitAny(handles);
                if (idx == 0)
                {
                    LaunchOrFocusUiProcess();
                }
                else
                {
                    break;
                }
            }
        });

        // If user double-clicked DSFlow.exe normally (not --minimized and not configured to start minimized),
        // launch the disposable --ui window immediately alongside the daemon.
        bool shouldOpenUi = !startMinimized && !profileStorage.Settings.StartMinimizedToTray;
        if (shouldOpenUi)
        {
            LaunchOrFocusUiProcess();
        }

        // Aggressively compact heap & trim OS working set right after startup initialization
        _ = Task.Run(async () =>
        {
            await Task.Delay(1500).ConfigureAwait(false);
            MemoryTrimHelper.CompactAndTrimWorkingSet();
        });

        // Enter native Win32 Shell_NotifyIconW message loop (blocks until Tray -> Exit or Auto-Update)
        try
        {
            trayService.RunMessageLoop();
        }
        finally
        {
            shutdownCts.Cancel();
            try { listenerTask.Wait(500); } catch { /* ignore */ }
            trayService.Dispose();
            ipcServer.Dispose();
            updater.Dispose();
            coordinator.ShutdownCleanly();
        }

        return 0;
    }

    public static void LaunchOrFocusUiProcess()
    {
        try
        {
            // If a --ui instance is already open, signal it to come to foreground instead of spawning a second window
            if (TrySignalExistingUiWindow())
                return;

            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return;

            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--ui",
                UseShellExecute = false
            });
        }
        catch
        {
            // Ignore launch failures
        }
    }

    private static bool TrySignalExistingUiWindow()
    {
        try
        {
            using var uiEvent = EventWaitHandle.OpenExisting(Program.UiActivateEventName);
            uiEvent.Set();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void SignalExistingDaemonToOpenUi()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(OpenUiEventName);
            ev.Set();
        }
        catch
        {
            // Ignore if daemon is still initializing
        }
    }
}
