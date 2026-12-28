using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ModManager.Models;
using ModManager.ViewModels;

namespace ModManager.Views
{
    public partial class CharacterView : UserControl
    {
        // 内部拖拽排序的起始状态（鼠标按下时记录，超过拖拽阈值才真正发起拖拽）
        private Point? _dragOrigin;
        private Character? _dragPayload;
        private DragInsertionAdorner? _insertionAdorner;

        public CharacterView()
        {
            InitializeComponent();
        }

        private void ListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragOrigin = null;
            _dragPayload = null;
            if (sender is not ListBox listBox) return;
            if (ItemsControl.ContainerFromElement(listBox, e.OriginalSource as DependencyObject) is not ListBoxItem container) return;
            // “新增角色”占位项不参与拖拽
            if (container.DataContext is not Character character || character.IsAddPlaceholder) return;
            _dragOrigin = e.GetPosition(listBox);
            _dragPayload = character;
        }

        private void ListBox_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragOrigin == null || _dragPayload == null || e.LeftButton != MouseButtonState.Pressed) return;
            if (sender is not ListBox listBox) return;

            var pos = e.GetPosition(listBox);
            if (Math.Abs(pos.X - _dragOrigin.Value.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(pos.Y - _dragOrigin.Value.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            var character = _dragPayload;
            _dragOrigin = null;
            _dragPayload = null;
            DragDrop.DoDragDrop(listBox, new DataObject(DragReorderHelper.CharacterFormat, character), DragDropEffects.Move);
        }

        private void ListBox_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragReorderHelper.CharacterFormat))
            {
                e.Effects = DragDropEffects.Move;
                if (sender is ListBox listBox)
                {
                    // 角色网格是横向 WrapPanel，指示线为竖线
                    DragReorderHelper.TryGetInsertionLine(listBox, e.GetPosition(listBox),
                        horizontalFlow: true, out var lineRect);
                    GetAdorner(listBox).Update(lineRect);
                }
            }
            else
            {
                e.Effects = DragDropEffects.None;
                HideAdorner(sender as ListBox);
            }
            e.Handled = true;
        }

        private void ListBox_PreviewDragLeave(object sender, DragEventArgs e)
        {
            HideAdorner(sender as ListBox);
        }

        private void ListBox_Drop(object sender, DragEventArgs e)
        {
            HideAdorner(sender as ListBox);

            if (!e.Data.GetDataPresent(DragReorderHelper.CharacterFormat)) return;
            if (sender is ListBox listBox
                && e.Data.GetData(DragReorderHelper.CharacterFormat) is Character character
                && DataContext is MainViewModel vm)
            {
                // 角色网格是横向 WrapPanel，按左右半区决定插到目标之前/之后
                int index = DragReorderHelper.GetInsertionIndex(listBox, e.GetPosition(listBox), horizontalFlow: true);
                vm.MoveCharacterToVisibleIndex(character, index);
            }
            e.Handled = true;
        }

        private DragInsertionAdorner GetAdorner(ListBox listBox)
        {
            if (_insertionAdorner == null || !ReferenceEquals(_insertionAdorner.AdornedElement, listBox))
            {
                _insertionAdorner = new DragInsertionAdorner(listBox);
                AdornerLayer.GetAdornerLayer(listBox).Add(_insertionAdorner);
            }
            return _insertionAdorner;
        }

        private void HideAdorner(ListBox? listBox)
        {
            if (listBox == null) return;
            GetAdorner(listBox).Update(Rect.Empty);
        }

        private void ChangeCharacterIcon_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not MainViewModel vm) return;
            if (sender is MenuItem menuItem && menuItem.Parent is ContextMenu contextMenu
                && contextMenu.PlacementTarget is FrameworkElement target
                && target.DataContext is Character character)
            {
                vm.ChangeCharacterIcon(character);
            }
        }

        private void RenameCharacter_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not MainViewModel vm) return;
            if (sender is MenuItem menuItem && menuItem.Parent is ContextMenu contextMenu
                && contextMenu.PlacementTarget is FrameworkElement target
                && target.DataContext is Character character)
            {
                vm.RenameCharacter(character);
            }
        }

        private void ToggleCharacterHidden_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not MainViewModel vm) return;
            if (sender is MenuItem menuItem && menuItem.Parent is ContextMenu contextMenu
                && contextMenu.PlacementTarget is FrameworkElement target
                && target.DataContext is Character character)
            {
                vm.ToggleCharacterHidden(character);
            }
        }

        private void DeleteCharacter_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not MainViewModel vm) return;
            if (sender is MenuItem menuItem && menuItem.Parent is ContextMenu contextMenu
                && contextMenu.PlacementTarget is FrameworkElement target
                && target.DataContext is Character character)
            {
                vm.DeleteCharacterCommand.Execute(character);
            }
        }
    }
}
