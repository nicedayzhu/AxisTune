using AxisTune.Core;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AxisTune
{
    public partial class MainWindow
    {
        readonly UpdateChecker updates;
        readonly CancellationTokenSource updateLifetime = new CancellationTokenSource();
        TextBlock checkStatus;
        Button checkButton, releaseButton;

        void DisplayUpdateNotice()
        {
            bool show = !closing && !loading && !recording && !busy && !InTune && !HasPanel && updates?.ShowNotice == true;
            if (show)
            {
                UpdateText.Text = "新版 " + updates.Latest;
                AutomationProperties.SetName(OpenUpdate, "在 GitHub 上查看 AxisTune " + updates.Latest);
            }
            UpdateNotice.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        void OpenRelease(object sender, RoutedEventArgs e)
        {
            if (updates != null && !recording && !busy)
                Launch(updates.ReleaseUrl);
        }

        void IgnoreRelease(object sender, RoutedEventArgs e)
        {
            updates?.Dismiss();
            DisplayUpdateNotice();
        }

        async void CheckForUpdates(bool manual)
        {
            if (updates == null || closing || updates.Busy)
                return;
            var now = System.DateTime.UtcNow;
            if (!manual && (recording || busy || InTune || HasPanel || !updates.Due(now)))
                return;
            var check = updates.CheckAsync(manual, now, updateLifetime.Token);
            UpdateSettingsText();
            await check;
            if (closing)
                return;
            DisplayUpdateNotice();
            UpdateSettingsText();
        }

        void AddUpdateSettings()
        {
            if (updates == null)
                return;
            var row = new DockPanel { LastChildFill = true };
            checkButton = ActionButton("检查更新", () => CheckForUpdates(true));
            checkButton.Height = 34;
            checkButton.MinWidth = 92;
            DockPanel.SetDock(checkButton, Dock.Right);
            row.Children.Add(checkButton);
            releaseButton = ActionButton("查看新版", () => OpenRelease(null, null), "TextAction");
            releaseButton.Height = 34;
            releaseButton.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(releaseButton, Dock.Right);
            row.Children.Add(releaseButton);
            var auto = new CheckBox
            {
                Content = "自动检查更新",
                Style = (Style)FindResource("UpdateSwitch"),
                IsChecked = updates.Automatic,
                VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "启动或返回窗口时，每 24 小时最多检查一次 GitHub 正式版。只提示，不自动下载。"
            };
            auto.SetResourceReference(ForegroundProperty, "Text");
            auto.Click += (_, __) =>
            {
                bool enabled = auto.IsChecked == true;
                updates.SetAutomatic(enabled);
                DisplayUpdateNotice();
                UpdateSettingsText();
            };
            row.Children.Add(auto);
            Body.Children.Add(row);
            checkStatus = Paragraph("", 0, "Muted", 12);
            checkStatus.Margin = new Thickness(0, 6, 0, 0);
            Body.Children.Add(checkStatus);
            UpdateSettingsText();
        }

        void UpdateSettingsText()
        {
            if (updates == null || checkStatus == null || checkStatus.Parent != Body)
                return;
            checkButton.IsEnabled = !updates.Busy;
            checkButton.Content = updates.Busy ? "检查中…" : "检查更新";
            releaseButton.Visibility = updates.Available || updates.Failed ? Visibility.Visible : Visibility.Collapsed;
            releaseButton.Content = updates.Available ? "查看新版" : "打开发行页";
            checkStatus.Text = !updates.Saved ? "无法保存更新设置，当前选择仅本次有效。" :
                updates.Busy ? "正在检查 GitHub 正式版…" :
                updates.Failed ? "暂时无法检查更新，可稍后重试或直接打开发行页。" :
                updates.Available ? "有新版本 " + updates.Latest + "，可在 GitHub 查看更新说明。" :
                updates.Latest != null ? "暂无可用更新。" :
                updates.Automatic ? "每天最多检查一次 GitHub 正式版，不自动下载。" : "已关闭自动检查，仍可手动检查更新。";
        }
    }
}
