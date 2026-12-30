using System;
using System.Windows.Controls;
using System.Windows.Input;
using ModManager.ViewModels;

namespace ModManager.Views
{
    public partial class ModDetailView : System.Windows.Controls.UserControl
    {
        public ModDetailView()
        {
            InitializeComponent();
        }

        private void ModNameText_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2 || DataContext is not MainViewModel vm || vm.SelectedMod == null)
                return;

            vm.SelectedMod.OriginalNameDuringEdit = vm.SelectedMod.Name;
            vm.SelectedMod.IsEditingName = true;
            e.Handled = true;
        }

        private void ModNameEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitNameEdit();
        }

        private void ModNameEditor_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitNameEdit();
            Keyboard.ClearFocus();
            e.Handled = true;
        }

        private void SourceText_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2 || DataContext is not MainViewModel vm || vm.SelectedMod == null) return;

            vm.SelectedMod.IsEditingSource = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SourceEditor.Focus();
                SourceEditor.SelectAll();
            }));
            e.Handled = true;
        }

        private void SourceEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitSourceEdit();
        }

        private void VersionText_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2 || DataContext is not MainViewModel vm || vm.SelectedMod == null) return;

            vm.SelectedMod.IsEditingVersion = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                VersionEditor.Focus();
                VersionEditor.SelectAll();
            }));
            e.Handled = true;
        }

        private void VersionEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitVersionEdit();
        }

        private void FieldEditor_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            Keyboard.ClearFocus();
            e.Handled = true;
        }

        private void CommitSourceEdit()
        {
            if (DataContext is not MainViewModel vm || vm.SelectedMod == null) return;
            var mod = vm.SelectedMod;
            if (!mod.IsEditingSource) return;
            mod.IsEditingSource = false;
            vm.SaveModSource(mod);
        }

        private void CommitVersionEdit()
        {
            if (DataContext is not MainViewModel vm || vm.SelectedMod == null) return;
            var mod = vm.SelectedMod;
            if (!mod.IsEditingVersion) return;
            mod.IsEditingVersion = false;
            vm.SaveModVersion(mod);
        }

        private void CommitNameEdit()
        {
            if (DataContext is not MainViewModel vm || vm.SelectedMod == null)
                return;

            vm.SelectedMod.IsEditingName = false;
            vm.CommitModRename(vm.SelectedMod);
        }
    }
}
