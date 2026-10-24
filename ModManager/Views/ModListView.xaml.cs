using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ModManager.Models;
using ModManager.ViewModels;

namespace ModManager.Views
{
    public partial class ModListView : UserControl
    {
        // 内部拖拽排序的起始状态（鼠标按下时记录，超过拖拽阈值才真正发起拖拽）
        private Point? _dragOrigin;
        private Mod? _dragPayload;
        private DragInsertionAdorner? _insertionAdorner;

        public ModListView()
        {
            InitializeComponent();
        }

        private void ListBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragOrigin = null;
            _dragPayload = null;
            if (sender is not ListBox listBox) return;
            if (ItemsControl.ContainerFromElement(listBox, e.OriginalSource as DependencyObject) is not ListBoxItem container) return;
            if (container.DataContext is not Mod mod) return;
            _dragOrigin = e.GetPosition(listBox);
            _dragPayload = mod;
        }

        private void ListBox_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragOrigin == null || _dragPayload == null || e.LeftButton != MouseButtonState.Pressed) return;
            if (sender is not ListBox listBox) return;

            var pos = e.GetPosition(listBox);
            if (Math.Abs(pos.X - _dragOrigin.Value.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(pos.Y - _dragOrigin.Value.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            var mod = _dragPayload;
            _dragOrigin = null;
            _dragPayload = null;
            DragDrop.DoDragDrop(listBox, new DataObject(DragReorderHelper.ModFormat, mod), DragDropEffects.Move);
        }

        private void ListBox_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragReorderHelper.ModFormat))
            {
                e.Effects = DragDropEffects.Move;
                if (sender is ListBox listBox)
                {
                    DragReorderHelper.TryGetInsertionLine(listBox, e.GetPosition(listBox),
                        horizontalFlow: false, out var lineRect);
                    GetAdorner(listBox).Update(lineRect);
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                HideAdorner(sender as ListBox);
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

            // 内部拖拽：按落点插入位置重排
            if (e.Data.GetDataPresent(DragReorderHelper.ModFormat))
            {
                if (sender is ListBox listBox
                    && e.Data.GetData(DragReorderHelper.ModFormat) is Mod mod
                    && DataContext is MainViewModel vm)
                {
                    int index = DragReorderHelper.GetInsertionIndex(listBox, e.GetPosition(listBox), horizontalFlow: false);
                    vm.MoveMod(mod, index);
                }
                e.Handled = true;
                return;
            }

            // 外部文件拖入：导入
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            var fileVm = DataContext as MainViewModel;
            if (fileVm == null) return;
            var target = fileVm.SelectedCharacter;
            if (target == null) return;
            fileVm.ImportFiles(files, target);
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
    }
}
