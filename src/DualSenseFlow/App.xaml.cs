using System.Windows;
using DualSenseFlow.Services;
using DualSenseFlow.ViewModels;
using DualSenseFlow.Views;
using Microsoft.Extensions.DependencyInjection;

namespace DualSenseFlow;

/// <summary>
/// Disposable WPF UI process host (invoked ONLY when DSFlow.exe is launched with --ui).
/// Connects to the zero-WPF background daemon over Named Pipe "DSFlow_IPC" and terminates
/// completely via Environment.Exit(0) on close or minimize so WPF/DirectX RAM returns to 0 MB.
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _uiMutex;
    private EventWaitHandle? _activateEvent;
    private CancellationTokenSource? _activationCts;
    private ServiceProvider? _services;
    private MainWindow? _mainWindow;

    public static int RunDisposableUi(string[] args)
    {
        using var uiMutex = new Mutex(initiallyOwned: true, DSFlow.Program.UiMutexName, out bool createdNew);
        if (!createdNew)
        {
            // UI window is already open — bring it to front and exit this duplicate --ui process
            try
            {
                using var existing = EventWaitHandle.OpenExisting(DSFlow.Program.UiActivateEventName);
                existing.Set();
            }
            catch { /* ignore */ }
            return 0;
        }

        var app = new App { _uiMutex = uiMutex };
        app.InitializeComponent();
        return app.Run();
    }

    private int _cleanedUp;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        Exit += (_, _) => CleanupUiResources();
        DispatcherUnhandledException += (_, args) =>
        {
            CleanupUiResources();
            args.Handled = false;
        };

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, DSFlow.Program.UiActivateEventName);
        StartActivationListener();

        var sc = new ServiceCollection();
        ConfigureUiServices(sc);
        _services = sc.BuildServiceProvider();

        var ipc = _services.GetRequiredService<IpcClientService>();
        ipc.ConnectOrStartDaemon();

        var themeService = _services.GetRequiredService<ThemeService>();
        themeService.InitializeFromSettings();

        var vm = _services.GetRequiredService<MainWindowViewModel>();
        _mainWindow = new MainWindow(vm, ipc);
        MainWindow = _mainWindow;
        _mainWindow.Show();
        _mainWindow.Activate();
    }

    private void OnProcessExit(object? sender, EventArgs e) => CleanupUiResources();

    private void CleanupUiResources()
    {
        if (Interlocked.Exchange(ref _cleanedUp, 1) != 0)
            return;

        try { _activationCts?.Cancel(); } catch { /* ignore */ }
        try { _services?.Dispose(); } catch { /* ignore */ }
        try { _activateEvent?.Dispose(); } catch { /* ignore */ }
        try { _uiMutex?.ReleaseMutex(); } catch { /* ignore */ }
    }

    private static void ConfigureUiServices(IServiceCollection services)
    {
        services.AddSingleton<IpcClientService>();
        services.AddSingleton<ThemeService>();

        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<LightingViewModel>();
        services.AddSingleton<SwitchColorsViewModel>();
        services.AddSingleton<TriggersViewModel>();
        services.AddSingleton<TouchpadGyroViewModel>();
        services.AddSingleton<RemapperViewModel>();
        services.AddSingleton<EmulationViewModel>();
        services.AddSingleton<ProfilesViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainWindowViewModel>();
    }

    public void TerminateUiProcess()
    {
        CleanupUiResources();

        // Immediately drop 100% of WPF/DirectX memory to 0 MB while daemon stays alive in tray
        Environment.Exit(0);
    }

    private void StartActivationListener()
    {
        _activationCts = new CancellationTokenSource();
        var token = _activationCts.Token;

        _ = Task.Run(() =>
        {
            var handles = new WaitHandle[] { _activateEvent!, token.WaitHandle };
            while (!token.IsCancellationRequested)
            {
                int idx = WaitHandle.WaitAny(handles);
                if (idx == 0)
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (_mainWindow is null) return;
                        if (_mainWindow.WindowState == WindowState.Minimized)
                            SystemCommands.RestoreWindow(_mainWindow);
                        _mainWindow.Activate();
                        _mainWindow.Topmost = true;
                        _mainWindow.Topmost = false;
                        _mainWindow.Focus();
                    });
                }
                else
                {
                    break;
                }
            }
        }, token);
    }
}
