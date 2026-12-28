using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ModManager.Services;

namespace ModManager.Views
{
    /// <summary>图鉴同步预览确认窗：展示实际将要新增的角色与补下的头像，确认后才执行下载与写盘。</summary>
    public partial class SyncPreviewDialog : Window
    {
        private SyncPreviewDialog() => InitializeComponent();

        public static bool Show(Window? owner, string title, SyncPreview preview)
        {
            var dialog = new SyncPreviewDialog();
            dialog.Init(owner, title, preview);
            return dialog.ShowDialog() == true;
        }

        private void Init(Window? owner, string title, SyncPreview preview)
        {
            Title = string.IsNullOrWhiteSpace(title) ? "图鉴同步预览" : title;
            TitleText.Text = Title;

            var newCharacters = (preview.NewCharacters ?? new List<string>()).ToList();
            var missingAvatars = (preview.MissingAvatarCharacters ?? new List<string>()).ToList();
            SummaryText.Text =
                $"图鉴共 {preview.RemoteCount} 个角色；本次将新增 {newCharacters.Count} 个角色，"
                + $"补全 {missingAvatars.Count} 个头像。"
                + (preview.MissingAvatarUrlCount > 0
                    ? $"\n其中 {preview.MissingAvatarUrlCount} 个角色图鉴未提供头像地址，将只添加角色信息。"
                    : string.Empty)
                + "\n\n确认后才会下载头像并写入 CharacterInfo.json，取消则不做任何改动。";

            NewSection.Visibility = newCharacters.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            NewSectionTitle.Text = $"待新增角色（{newCharacters.Count}）";
            NewItems.ItemsSource = newCharacters;

            IconSection.Visibility = missingAvatars.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            IconSectionTitle.Text = $"待补全头像（{missingAvatars.Count}）";
            IconItems.ItemsSource = missingAvatars;

            if (owner != null && owner.IsLoaded)
            {
                Owner = owner;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
