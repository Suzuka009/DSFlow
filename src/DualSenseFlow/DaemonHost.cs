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

        Mutex? daemonMutex = null;
        bool createdNew;
        try
        {
            daemonMutex = new Mutex(initiallyOwned: true, @"Global\DSFlow_Daemon_Mutex", out createdNew);
        }
        catch
        {
            daemonMutex = new Mutex(initiallyOwned: true, DaemonMutexName, out createdNew);
        }

        using (daemonMutex)
        {
            if (!createdNew)
            {
                if (!startMinimized)
                {
                    SignalExistingDaemonToOpenUi();
                }
                return 0;
            }

            using var openUiEvent = new EventWaitHandle(false, EventResetMode.AutoReset, OpenUiEventName);
            using var shutdownCts = new CancellationTokenSource();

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

            // Idempotent emergency cleanup invoked on normal exit, ProcessExit, or UnhandledException
            int cleanedUp = 0;
            void CleanupOnce()
            {
                if (Interlocked.Exchange(ref cleanedUp, 1) != 0)
                    return;

                try { shutdownCts.Cancel(); } catch { /* ignore */ }
                try { trayService?.Dispose(); } catch { /* ignore */ }
                try { ipcServer.Dispose(); } catch { /* ignore */ }
                try { updater.Dispose(); } catch { /* ignore */ }
                try { coordinator.ShutdownCleanly(); } catch { /* ignore */ }
            }

            void OnProcessExit(object? s, EventArgs e) => CleanupOnce();
            void OnUnhandledException(object s, UnhandledExceptionEventArgs e) => CleanupOnce();

            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            coordinator.Start();
            ipcServer.Start();
            updater.ScheduleStartupCheckIfEnabled();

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

            bool shouldOpenUi = !startMinimized && !profileStorage.Settings.StartMinimizedToTray;
            if (shouldOpenUi)
            {
                LaunchOrFocusUiProcess();
            }

            _ = Task.Run(async () =>
            {
                await Task.Delay(1500).ConfigureAwait(false);
                MemoryTrimHelper.CompactAndTrimWorkingSet();
            });

            try
            {
                trayService.RunMessageLoop();
            }
            finally
            {
                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
                AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
                CleanupOnce();
                try { listenerTask.Wait(500); } catch { /* ignore */ }
            }

            return 0;
        }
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
