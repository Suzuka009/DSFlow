using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DualSenseFlow.ViewModels;

namespace DualSenseFlow.Views.Pages;

public partial class EmulationView : UserControl
{
    private Point _dragStartPoint;
    private PlayerEmulationRowItem? _draggedRow;

    public EmulationView()
    {
        InitializeComponent();
    }

    private void OnPlayerRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Do not hijack clicks on interactive ComboBoxes or Buttons inside the row
        if (IsInsideInteractiveChild(e.OriginalSource as DependencyObject))
        {
            _draggedRow = null;
            return;
        }

        if (sender is FrameworkElement { DataContext: PlayerEmulationRowItem row })
        {
            _dragStartPoint = e.GetPosition(this);
            _draggedRow = row;
        }
    }

    private void OnPlayerRowMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedRow is null)
            return;

        Point pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(pos.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            var rowToDrag = _draggedRow;
            _draggedRow = null;

            DragDrop.DoDragDrop((DependencyObject)sender, rowToDrag, DragDropEffects.Move);

            if (DataContext is EmulationViewModel vm)
                vm.SetDropTargetSlot(null);
        }
    }

    private void OnPlayerRowDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(PlayerEmulationRowItem)) &&
            sender is FrameworkElement { DataContext: PlayerEmulationRowItem target } &&
            DataContext is EmulationViewModel vm)
        {
            var source = e.Data.GetData(typeof(PlayerEmulationRowItem)) as PlayerEmulationRowItem;
            if (source is not null && source.SlotNumber != target.SlotNumber)
            {
                e.Effects = DragDropEffects.Move;
                vm.SetDropTargetSlot(target.SlotNumber);
            }
            else
            {
                e.Effects = DragDropEffects.None;
                vm.SetDropTargetSlot(null);
            }
            e.Handled = true;
        }
    }

    private void OnPlayerRowDragLeave(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PlayerEmulationRowItem target })
        {
            target.IsDropTarget = false;
        }
    }

    private void OnPlayerRowDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(PlayerEmulationRowItem)) is PlayerEmulationRowItem source &&
            sender is FrameworkElement { DataContext: PlayerEmulationRowItem target } &&
            DataContext is EmulationViewModel vm)
        {
            vm.ReorderPlayerSlots(source.SlotNumber, target.SlotNumber);
            e.Handled = true;
        }
    }

    private static bool IsInsideInteractiveChild(DependencyObject? source)
    {
        DependencyObject? cur = source;
        while (cur is not null)
        {
            if (cur is ComboBox or Button or System.Windows.Controls.Primitives.ToggleButton or TextBox)
                return true;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return false;
    }
}
