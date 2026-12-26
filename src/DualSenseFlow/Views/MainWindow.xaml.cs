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
    private readonly ControllerCoordinatorService _coordinator;
    private bool _allowClose;

    public MainWindow(MainWindowViewModel viewModel, ControllerCoordinatorService coordinator)
    {
        _viewModel = viewModel;
        _coordinator = coordinator;
        DataContext = viewModel;

        InitializeComponent();

        IsVisibleChanged += (_, _) => _viewModel.SetUiActive(IsVisible && WindowState != WindowState.Minimized);
        StateChanged += OnWindowStateChanged;
        Closing += OnWindowClosing;
    }

    public void AllowCloseForExit()
    {
        _allowClose = true;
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
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        ToggleMaximizeRestore();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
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
            _viewModel.SetUiActive(false);
            if (_coordinator.Settings.MinimizeToTray)
            {
                Hide();
            }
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
        if (_allowClose)
        {
            _viewModel.SetUiActive(false);
            return;
        }

        if (_coordinator.Settings.CloseToTray)
        {
            e.Cancel = true;
            _viewModel.SetUiActive(false);
            Hide();
            return;
        }

        _viewModel.SetUiActive(false);
        if (System.Windows.Application.Current is App app)
        {
            e.Cancel = true;
            app.ExitApplication();
        }
    }
}
