using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using DualSenseFlow.Services;
using DualSenseFlow.ViewModels;

namespace DualSenseFlow.Views;

public partial class MainWindow : Window
{
    private const int SmCxSizeFrame = 32;
    private const int SmCySizeFrame = 33;
    private const int SmCxPaddedBorder = 92;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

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

        Loaded += (_, _) =>
        {
            UpdateWindowChromeLayout();
            UpdateMaximizeRestoreGlyph();
            _viewModel.SetUiActive(true);
        };
        StateChanged += OnWindowStateChanged;
        DpiChanged += (_, _) => UpdateWindowChromeLayout();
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

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        // Standard Windows minimize strictly to the taskbar (never close, hide, or exit --ui)
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        // Route through OnWindowClosing so Close (×) cleanly unloads --ui to System Tray
        Close();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        UpdateWindowChromeLayout();
        UpdateMaximizeRestoreGlyph();

        // Keep minimized windows open on the Windows taskbar; only pause UI telemetry ticks while minimized
        if (WindowState == WindowState.Minimized)
        {
            _viewModel.SetUiActive(false);
        }
        else if (IsVisible)
        {
            _viewModel.SetUiActive(true);
        }
    }

    private void UpdateWindowChromeLayout()
    {
        bool isMaximized = WindowState == WindowState.Maximized;
        Thickness maxMargin = isMaximized ? ComputeMaximizedMargin() : new Thickness(0);

        if (RootBorder is not null)
        {
            RootBorder.Margin = maxMargin;
            RootBorder.BorderThickness = isMaximized ? new Thickness(0) : new Thickness(1);
        }

        if (WindowChrome.GetWindowChrome(this) is { } chrome)
        {
            // Keep the full 40px custom title bar interactive as native HTCAPTION in both Normal & Maximized states
            double topExtra = isMaximized ? Math.Max(0, maxMargin.Top - chrome.ResizeBorderThickness.Top) : 0;
            chrome.CaptionHeight = 40.0 + topExtra;
        }
    }

    private Thickness ComputeMaximizedMargin()
    {
        if (!OperatingSystem.IsWindows())
            return new Thickness(7);

        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            uint dpiX = (uint)Math.Max(96, Math.Round(dpi.PixelsPerInchX));
            uint dpiY = (uint)Math.Max(96, Math.Round(dpi.PixelsPerInchY));
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

            int paddedX = GetSystemMetricsForDpi(SmCxPaddedBorder, dpiX);
            int paddedY = GetSystemMetricsForDpi(SmCxPaddedBorder, dpiY);
            double padX = Math.Clamp((GetSystemMetricsForDpi(SmCxSizeFrame, dpiX) + paddedX) / scaleX, 7.0, 12.0);
            double padY = Math.Clamp((GetSystemMetricsForDpi(SmCySizeFrame, dpiY) + paddedY) / scaleY, 7.0, 12.0);

            return new Thickness(padX, padY, padX, padY);
        }
        catch
        {
            return new Thickness(7);
        }
    }

    private void UpdateMaximizeRestoreGlyph()
    {
        if (MaximizeRestoreIcon is null)
            return;

        bool isMaximized = WindowState == WindowState.Maximized;
        string key = isMaximized ? "IconCaptionRestore" : "IconCaptionMaximize";

        if (System.Windows.Application.Current?.TryFindResource(key) is Geometry geom)
        {
            MaximizeRestoreIcon.Data = geom;
        }

        if (MaximizeRestoreButton is not null)
        {
            MaximizeRestoreButton.ToolTip = isMaximized ? "Restore Down" : "Maximize";
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        // ONLY closing the window (X / Alt+F4) terminates the disposable --ui process to System Tray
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
