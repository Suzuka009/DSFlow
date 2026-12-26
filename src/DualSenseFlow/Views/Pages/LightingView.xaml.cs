using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DualSenseFlow.Core.Models;
using DualSenseFlow.ViewModels;

namespace DualSenseFlow.Views.Pages;

public partial class LightingView : UserControl
{
    private Point _dragStartPoint;
    private ColorSwatchItem? _draggedSwatch;
    private bool _didDrag;

    public LightingView()
    {
        InitializeComponent();
    }

    private void OnSwatchMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ColorSwatchItem item })
        {
            _dragStartPoint = e.GetPosition(this);
            _draggedSwatch = item;
            _didDrag = false;
        }
    }

    private void OnSwatchMouseMove(object sender, MouseEventArgs e)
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

    private void OnSwatchMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_didDrag && sender is FrameworkElement { DataContext: ColorSwatchItem item } &&
            DataContext is LightingViewModel vm)
        {
            vm.ApplyColorSwatchCommand.Execute(item.Hex);
        }
        _draggedSwatch = null;
        _didDrag = false;
    }

    private void OnSwatchDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(ColorSwatchItem)))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private void OnSwatchDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(ColorSwatchItem)) is ColorSwatchItem source &&
            sender is FrameworkElement { DataContext: ColorSwatchItem target } &&
            DataContext is LightingViewModel vm)
        {
            vm.ReorderSwatch(source, target);
            e.Handled = true;
        }
    }

    private void OnContextApplySwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: ColorSwatchItem item } && DataContext is LightingViewModel vm)
            vm.ApplyColorSwatchCommand.Execute(item.Hex);
    }

    private void OnContextEditSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: ColorSwatchItem item } && DataContext is LightingViewModel vm)
            vm.EditSwatchCommand.Execute(item);
    }

    private void OnContextDeleteSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: ColorSwatchItem item } && DataContext is LightingViewModel vm)
            vm.DeleteSwatchCommand.Execute(item);
    }
}
