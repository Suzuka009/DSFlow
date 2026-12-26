using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DualSenseFlow.ViewModels;

namespace DualSenseFlow.Views.Pages;

public partial class SettingsView : UserControl
{
    private Point _dragStartPoint;
    private AccentSwatchViewModel? _draggedSwatch;
    private bool _didDrag;

    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnAccentSwatchMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AccentSwatchViewModel item })
        {
            _dragStartPoint = e.GetPosition(this);
            _draggedSwatch = item;
            _didDrag = false;
        }
    }

    private void OnAccentSwatchMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedSwatch is null)
            return;

        Point pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(pos.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            _didDrag = true;
            DragDrop.DoDragDrop((DependencyObject)sender, _draggedSwatch, DragDropEffects.Move);
            _draggedSwatch = null;
        }
    }

    private void OnAccentSwatchMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_didDrag && sender is FrameworkElement { DataContext: AccentSwatchViewModel item } &&
            DataContext is SettingsViewModel vm)
        {
            vm.ApplyAccentSwatchCommand.Execute(item);
        }
        _draggedSwatch = null;
        _didDrag = false;
    }

    private void OnAccentSwatchDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(AccentSwatchViewModel)))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private void OnAccentSwatchDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(AccentSwatchViewModel)) is AccentSwatchViewModel source &&
            sender is FrameworkElement { DataContext: AccentSwatchViewModel target } &&
            DataContext is SettingsViewModel vm)
        {
            vm.ReorderAccentSwatch(source, target);
            e.Handled = true;
        }
    }

    private void OnContextApplyAccentClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: AccentSwatchViewModel item } && DataContext is SettingsViewModel vm)
            vm.ApplyAccentSwatchCommand.Execute(item);
    }

    private void OnContextEditAccentClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: AccentSwatchViewModel item } && DataContext is SettingsViewModel vm)
            vm.EditAccentSwatchCommand.Execute(item);
    }

    private void OnContextDeleteAccentClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: AccentSwatchViewModel item } && DataContext is SettingsViewModel vm)
            vm.DeleteAccentSwatchCommand.Execute(item);
    }
}
