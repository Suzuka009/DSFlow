using System.Threading;
using System.Windows;
using DualSenseFlow.Services;
using DualSenseFlow.ViewModels;
using DualSenseFlow.Views;
using Microsoft.Extensions.DependencyInjection;

namespace DualSenseFlow;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\DualSenseFlow_SingleInstance_Mutex";
    private const string ActivateEventName = @"Local\DualSenseFlow_ActivateWindow_Event";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;
    private CancellationTokenSource? _activationListenerCts;

    private ServiceProvider? _services;
    private ControllerCoordinatorService? _coordinator;
    private TrayIconService? _trayIcon;
    private MainWindow? _mainWindow;
    private bool _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Enforce single instance: if already running in tray, signal it to open Dashboard and exit
        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            SignalExistingInstanceToActivate();
            Shutdown(0);
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        StartActivationListener();

        // Build DI service graph
        var sc = new ServiceCollection();
        ConfigureServices(sc);
        _services = sc.BuildServiceProvider();

        // Apply saved eye-comfort Theme & subtle Accent before any UI initializes
        var themeService = _services.GetRequiredService<ThemeService>();
        themeService.InitializeFromSettings();

        // Start core background engine immediately (HID + Continuous RGB Rainbow Cycle + ViGEm)
        _coordinator = _services.GetRequiredService<ControllerCoordinatorService>();
        _coordinator.Start();

        // Initialize System Tray icon before any window so --minimized has ZERO flash or taskbar flicker
        _trayIcon = new TrayIconService(
            _coordinator,
            openDashboardAction: () => Dispatcher.BeginInvoke(ShowOrActivateDashboard),
            exitApplicationAction: () => Dispatcher.BeginInvoke(ExitApplication));
        _trayIcon.Initialize();

        bool hasMinimizedArg = e.Args.Any(arg =>
            arg.Equals(StartupRegistryService.MinimizedArgument, StringComparison.OrdinalIgnoreCase) ||
            arg.Equals("-m", StringComparison.OrdinalIgnoreCase));

        bool startHidden = hasMinimizedArg || _coordinator.Settings.StartMinimizedToTray;

        if (!startHidden)
        {
            // Normal foreground launch: lazily construct and show MainWindow
            ShowOrActivateDashboard();
        }
        // When startHidden == true: NO Window is instantiated or shown!
        // App runs silently in the System Tray with Continuous RGB Cycling active.
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ProfileStorageService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<StartupRegistryService>();
        services.AddSingleton<DualSenseHidService>();
        services.AddSingleton<RgbAnimationService>();
        services.AddSingleton<ViGEmService>();
        services.AddSingleton<TouchpadGyroService>();
        services.AddSingleton<ControllerCoordinatorService>();

        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<LightingViewModel>();
        services.AddSingleton<TriggersViewModel>();
        services.AddSingleton<TouchpadGyroViewModel>();
        services.AddSingleton<EmulationViewModel>();
        services.AddSingleton<ProfilesViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainWindowViewModel>();
    }

    public void ShowOrActivateDashboard()
    {
        if (_isExiting || _services is null || _coordinator is null)
            return;

        if (_mainWindow is null)
        {
            var vm = _services.GetRequiredService<MainWindowViewModel>();
            _mainWindow = new MainWindow(vm, _coordinator);
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
    }

    public void ExitApplication()
    {
        if (_isExiting)
            return;
        _isExiting = true;

        try { _activationListenerCts?.Cancel(); } catch { /* ignore */ }

        if (_mainWindow is not null)
        {
            _mainWindow.AllowCloseForExit();
            try { _mainWindow.Close(); } catch { /* ignore */ }
            _mainWindow = null;
        }

        try { _trayIcon?.Dispose(); } catch { /* ignore */ }
        _trayIcon = null;

        try { _coordinator?.ShutdownCleanly(); } catch { /* ignore */ }
        try { _services?.Dispose(); } catch { /* ignore */ }
        _services = null;

        try { _activateEvent?.Dispose(); } catch { /* ignore */ }
        try { _instanceMutex?.ReleaseMutex(); } catch { /* ignore */ }
        try { _instanceMutex?.Dispose(); } catch { /* ignore */ }

        Shutdown(0);
    }

    private void StartActivationListener()
    {
        _activationListenerCts = new CancellationTokenSource();
        var token = _activationListenerCts.Token;

        _ = Task.Run(() =>
        {
            var handles = new WaitHandle[] { _activateEvent!, token.WaitHandle };
            while (!token.IsCancellationRequested)
            {
                int idx = WaitHandle.WaitAny(handles);
                if (idx == 0)
                {
                    Dispatcher.BeginInvoke(ShowOrActivateDashboard);
                }
                else
                {
                    break;
                }
            }
        }, token);
    }

    private static void SignalExistingInstanceToActivate()
    {
        try
        {
            using var existing = EventWaitHandle.OpenExisting(ActivateEventName);
            existing.Set();
        }
        catch
        {
            // Ignore if existing instance is still starting or exiting
        }
    }
}
