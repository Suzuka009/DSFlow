using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DualSenseFlow.Services;
using DualSenseFlow.ViewModels;
using Wpf.Ui.Controls;

namespace DualSenseFlow.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainWindowViewModel _viewModel;
    private readonly IpcClientService _ipc;

    public MainWindow(MainWindowViewModel viewModel, IpcClientService ipc)
    {
        _viewModel = viewModel;
        _ipc = ipc;
        DataContext = viewModel;

        InitializeComponent();

        // Screen readers select sidebar items without clicking them, which skips Command
        AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler(OnNavItemChecked));

        Loaded += (_, _) => _viewModel.SetUiActive(true);
        StateChanged += OnWindowStateChanged;
        Closing += OnWindowClosing;
    }

    private void OnNavItemChecked(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.RadioButton { CommandParameter: NavSection section, Command: { } navigate } &&
            navigate.CanExecute(section))
        {
            navigate.Execute(section);
        }
    }

    private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximizeRestore();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { /* ignore drag cancel */ }
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        // Terminate disposable --ui process immediately so 100% of WPF/DirectX RAM drops to 0 MB
        if (_ipc.Settings.MinimizeToTray)
        {
            DisposeUiImmediately();
            return;
        }

        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        ToggleMaximizeRestore();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        if (!_ipc.Settings.CloseToTray)
            _ipc.ShutdownDaemon();
        DisposeUiImmediately();
    }

    private void ToggleMaximizeRestore()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        UpdateMaximizeRestoreGlyph();

        if (WindowState == WindowState.Minimized)
        {
            if (_ipc.Settings.MinimizeToTray)
            {
                DisposeUiImmediately();
                return;
            }
            _viewModel.SetUiActive(false);
        }
        else if (IsVisible)
        {
            _viewModel.SetUiActive(true);
        }
    }

    private void UpdateMaximizeRestoreGlyph()
    {
        if (MaximizeRestoreIcon is null)
            return;

        string key = WindowState == WindowState.Maximized
            ? "IconCaptionRestore"
            : "IconCaptionMaximize";

        if (System.Windows.Application.Current?.TryFindResource(key) is Geometry geom)
        {
            MaximizeRestoreIcon.Data = geom;
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_ipc.Settings.CloseToTray)
            _ipc.ShutdownDaemon();
        DisposeUiImmediately();
    }

    private void DisposeUiImmediately()
    {
        _viewModel.SetUiActive(false);
        if (System.Windows.Application.Current is App app)
        {
            app.TerminateUiProcess();
        }
        else
        {
            Environment.Exit(0);
        }
    }
}
