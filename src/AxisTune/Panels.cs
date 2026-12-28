using AxisTune.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AxisTune
{
    public partial class MainWindow
    {
        TextBlock Paragraph(string copy, int margin = 12, string brush = "Subtle", double size = 14)
        {
            var t = new TextBlock { Text = copy, TextWrapping = TextWrapping.Wrap, LineHeight = size + 8, FontSize = size, Margin = new Thickness(0, 0, 0, margin) };
            t.SetResourceReference(ForegroundProperty, brush);
            return t;
        }
        void BodyText(string s, int gap = 12, string color = "Subtle", double size = 14) => Body.Children.Add(Paragraph(s, gap, color, size));
        void Subtitle(string text)
        {
            var p = Paragraph(text, 7, "Text", 15);
            p.FontWeight = FontWeights.SemiBold;
            Body.Children.Add(p);
        }
        Button ActionButton(string label, Action handler, string style = "Btn")
        {
            var b = new Button { Style = (Style)FindResource(style), Content = label, Height = 39 };
            b.Click += (_, __) => { if (!busy) handler(); };
            return b;
        }
        void Actions(params Button[] controls)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            foreach (var b in controls)
            {
                b.Margin = new Thickness(9, 0, 0, 0);
                line.Children.Add(b);
            }
            Body.Children.Add(line);
        }
        void Divider()
        {
            var border = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 18) };
            border.SetResourceReference(BackgroundProperty, "Line");
            Body.Children.Add(border);
        }
        void Panel(string name)
        {
            DismissGuide();
            if (recording)
                Stop(false);
            TunePage.IsEnabled = Main.IsEnabled = false;
            Overlay.Visibility = Visibility.Visible;
            DisplayUpdateNotice();
            DialogTitle.Text = name;
            Body.Children.Clear();
            DialogScroll.ScrollToTop();
            ClosePane.Focus();
        }
        void HideDialog(object sender, RoutedEventArgs e)
        {
            Overlay.Visibility = Visibility.Collapsed;
            DisplayUpdateNotice();
            Body.Children.Clear();
            TunePage.IsEnabled = Main.IsEnabled = true;
            Keyboard.ClearFocus();
            if (staleDevices && !busy && !InTune)
            {
                change.Stop();
                change.Start();
            }
        }
        void Dismiss() => HideDialog(null, null);
        void BackdropClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource == Overlay)
                Dismiss();
        }
        void Report(string heading, string message)
        {
            Panel(heading);
            BodyText(message);
            Actions(ActionButton("知道了", Dismiss, "Primary"));
        }
        void Confirm(string title, string copy, string label, Action action)
        {
            Panel(title);
            BodyText(copy, 8, "Text");
            Actions(ActionButton("取消", Dismiss), ActionButton(label, () => { Dismiss(); action(); }, "Primary"));
        }

        void SelectMouse(object sender, RoutedEventArgs e)
        {
            Panel("选择鼠标");
            BodyText("按硬件 ID 区分。型号和接口 ID 完全相同的设备会共用角度。");
            var all = new[] { new Target { Id = "", Name = "自动识别鼠标" } }.Concat(state.Targets);
            foreach (var t in all)
            {
                bool automatic = t.Id.Length == 0;
                bool selected = automatic ? device == null : t.Id == device?.Id;
                string label = t.Label;
                var b = ActionButton(label, () =>
                {
                    device = automatic ? null : t;
                    prefs.LastDevice = t.Id;
                    SavePreferences();
                    Dismiss();
                    ResetForTarget();
                    ReadyText();
                });
                b.Height = 68;
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.Margin = new Thickness(0, 0, 0, 9);
                var stack = new StackPanel();
                var name = Paragraph((selected ? "✓  " : "") + label, 1, selected ? "Blue" : "Text");
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.TextWrapping = TextWrapping.NoWrap;
                name.FontWeight = FontWeights.SemiBold;
                stack.Children.Add(name);
                string desc = automatic ? "开始测量时，选择第一只移动的鼠标" : t.Id + (state.Ready ? "     " + (t.Disabled ? "已禁用" : Angles.CurrentLabel(t.Angle)) : "");
                var info = Paragraph(desc, 0, "Muted", 12);
                info.TextTrimming = TextTrimming.CharacterEllipsis;
                info.TextWrapping = TextWrapping.NoWrap;
                stack.Children.Add(info);
                b.ToolTip = desc;
                b.Content = stack;
                if (selected)
                {
                    b.SetResourceReference(Border.BorderBrushProperty, "Blue");
                    b.SetResourceReference(BackgroundProperty, "Tint");
                }
                Body.Children.Add(b);
            }
            if (state.Targets.Count == 0)
                BodyText("暂未识别到可配置设备。请检查连接后刷新。", 5, "Dot");
            Actions(ActionButton("重新检测", () => { Dismiss(); Reload(null, null); }));
        }
        void ShowHelp(object sender, RoutedEventArgs e)
        {
            Panel("如何测量");
            Subtitle("1   保持自然握姿");
            BodyText("在常用的鼠标垫和坐姿下测量。若鼠标自身已经设定了旋转或直线修正，请先在原驱动中确认，避免重复校准。", 17);
            Subtitle("2   用平时拉枪的动作往返 3 次");
            BodyText("点击轨迹区或按空格。左右各滑 8–15 厘米，不用按住按键。连续模式会暂时锁定指针，右键、空格或 Esc 暂停，再点继续。快速模式在结果稳定后自动停止。", 17);
            Subtitle("3   看轨迹，再微调");
            BodyText("偏移为正，表示向右移动时轨迹向下倾斜。建议值已减去这次偏差。连续模式参考最近 36 次有效横移。点击「采用」可预览蓝色轨迹，输入数字或用方向键以 0.1° 微调。", 17);
            Subtitle("4   应用后复测");
            BodyText("写入后约 1 秒生效。应用会影响桌面和其他使用该鼠标的程序。需要恢复时，点击「撤销应用」或归零后再应用。", 4);
            Actions(ActionButton("知道了", Dismiss, "Primary"));
        }

        void Plans(object sender, RoutedEventArgs e)
        {
            Panel("我的方案");
            BodyText("记录角度，方便换鼠标垫或握姿后比较。载入方案只会改变预览。");
            var entry = new TextBox { MaxLength = 28, Style = (Style)FindResource("Entry"), Text = "横移  " + Angles.Label(draft) };
            System.Windows.Automation.AutomationProperties.SetName(entry, "方案名");
            var layout = new DockPanel();
            var warning = Paragraph("", 0, "Danger", 13);
            void Save()
            {
                string name = entry.Text.Trim();
                if (name.Length == 0 || name.Any(char.IsControl))
                {
                    warning.Text = "请输入有效的方案名称。";
                    return;
                }
                if (prefs.Presets.Count >= 24)
                {
                    warning.Text = "最多可保存 24 个方案，请先删除一个。";
                    return;
                }
                if (prefs.Presets.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    warning.Text = "已有同名方案，请换个名字。";
                    return;
                }
                var p = new Preset { Name = name, Angle = draft };
                prefs.Presets.Insert(0, p);
                try
                {
                    prefs.Save(home);
                    Dismiss();
                    Say("已保存方案「" + name + "」。");
                }
                catch (Exception ex) { prefs.Presets.Remove(p); warning.Text = ex.Message; }
            }
            var save = ActionButton("保存 " + Angles.Label(draft), Save, "Primary");
            save.Margin = new Thickness(10, 0, 0, 0);
            entry.KeyDown += (_, ev) => { if (ev.Key == Key.Enter) { ev.Handled = true; Save(); } };
            DockPanel.SetDock(save, Dock.Right);
            layout.Children.Add(save);
            layout.Children.Add(entry);
            Body.Children.Add(layout);
            Body.Children.Add(warning);
            if (prefs.Presets.Count > 0)
            {
                Divider();
                foreach (var p in prefs.Presets.ToList())
                {
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                    var use = ActionButton("载入", () => { Dismiss(); SetDraft(p.Angle); Say("已载入「" + p.Name + "」。确认应用后才会生效。"); }, "TextAction");
                    var del = ActionButton("删除", () => Confirm("删除方案", "确定要删除「" + p.Name + "」吗？此操作不改变鼠标当前的角度。", "删除", () =>
                    {
                        int index = prefs.Presets.IndexOf(p);
                        prefs.Presets.Remove(p);
                        try
                        {
                            prefs.Save(home);
                            Plans(null, null);
                        }
                        catch (Exception ex) { prefs.Presets.Insert(index, p); Report("无法删除", ex.Message); }
                    }), "Tool");
                    var degree = Paragraph(Angles.Label(p.Angle), 0, "Text");
                    degree.VerticalAlignment = VerticalAlignment.Center;
                    degree.Margin = new Thickness(0, 0, 10, 0);
                    var label = Paragraph(p.Name, 0, "Text");
                    label.TextWrapping = TextWrapping.NoWrap;
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                    label.VerticalAlignment = VerticalAlignment.Center;
                    foreach (var right in new FrameworkElement[] { del, use, degree })
                    {
                        DockPanel.SetDock(right, Dock.Right);
                        row.Children.Add(right);
                    }
                    row.Children.Add(label);
                    Body.Children.Add(row);
                }
            }
            else
                BodyText("还没有保存的方案。", 0, "Muted", 13);
            entry.Focus();
            entry.SelectAll();
        }
        async void OpenDriver(object sender, RoutedEventArgs e)
        {
            if (previewOnly)
            {
                Panel("只读体验");
                BodyText("可使用完整的测量和响应预览功能。本次运行已关闭驱动安装、设备写入、撤销和登录恢复。体验方案单独保存在本机。");
                BodyText("驱动状态   ·   " + state.Status, 4);
                Actions(ActionButton("知道了", Dismiss, "Primary"));
                return;
            }
            if (HasPanel)
                Dismiss();
            await RefreshAsync(true);
            if (closing || busy || recording || HasPanel || InTune)
                return;
            Panel("Raw Accel 驱动");
            Subtitle(state.Status + (state.Ready ? "   ·   接口 " + state.Version : ""));
            BodyText(state.Advice, 14, state.Ready ? "Ok" : "Text");
            if (state.State == DriverState.Removing)
            {
                BodyText("重启前驱动仍可能生效。重启后可在这里确认「未安装驱动」。", 4, "Muted", 13);
                Actions(ActionButton("知道了", Dismiss, "Primary"));
                return;
            }
            if (!string.IsNullOrWhiteSpace(state.Error) && state.State != DriverState.Missing)
                BodyText(state.Error, 12, "Muted", 12);
            Divider();
            Subtitle("安装与卸载");
            BodyText("随包附带 Raw Accel v1.7.1 官方安装文件。需要 Windows 10 / 11 x64、.NET Framework 4.8 和 Visual C++ v14 x64 运行库。", 10);
            BodyText("驱动在系统层处理鼠标输入。请先保存工作，再运行安装或卸载程序，按提示完成后手动重启。若已有其他驱动版本，请先按原版本指引卸载并重启。", 13);
            BodyText("官方驱动文件已签名。安装器未签名，Windows 可能显示未知发布者。使用前请核实来源，并遵守游戏或赛事规则。", 12, "Muted", 13);
            var files = ActionButton("官方发行页", () => Launch(Assets.Site), "TextAction");
            var runtime = ActionButton("微软运行库", () => Launch(Assets.RuntimeUrl), "TextAction");
            var refresh = ActionButton("刷新", () => { Dismiss(); Reload(null, null); });
            var install = ActionButton("安装驱动", () => Setup(false), "Primary");
            var remove = ActionButton("卸载驱动", () => Setup(true));
            if (state.Ready || state.State == DriverState.Restart)
                Actions(files, runtime, refresh, remove);
            else if (state.State != DriverState.Missing)
                Actions(files, runtime, refresh);
            else
                Actions(files, runtime, refresh, install);
        }
        void Launch(string target)
        {
            try
            {
                if (supplied == null)
                    Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
            }
            catch (Exception ex) { Report("无法打开", ex.Message); }
        }
        void Setup(bool remove)
        {
            if (previewOnly)
                return;
            string word = remove ? "卸载" : "安装";
            string note = remove ? "这会移除系统的 Raw Accel 驱动，依赖它的其他程序也会受到影响。" :
                "这会安装一个系统级鼠标过滤驱动，可能影响所有鼠标。可以选择继续离线测量。";
            Confirm(word + "官方驱动", note + "\n\n请在 Windows 提示中自行确认权限。操作完成后需要手动重启。", "继续" + word, () => RunSetup(remove, word));
        }

        async void RunSetup(bool remove, string word)
        {
            if (previewOnly || supplied != null || busy || closing)
                return;
            try
            {
                using var setup = Assets.RequestSetup(remove);
                if (setup == null)
                {
                    Report("请查看官方" + word + "程序", "完成后请关闭官方窗口并刷新状态，再按提示重启电脑。");
                    return;
                }
                SetBusy(true);
                Say("请查看官方" + word + "窗口的结果，按提示关闭窗口后会自动刷新。");
                try
                {
                    // The upstream tools may exit with zero even on errors. Inspect actual state.
                    await Task.Run(() => setup.WaitForExit());
                }
                finally
                {
                    if (!closing)
                        SetBusy(false);
                }
                await RefreshAsync(true);
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { Say("已取消" + word + "。"); }
            catch (Exception ex)
            {
                await RefreshAsync(true);
                if (!closing && !HasPanel)
                {
                    if (state.State == DriverState.Removing || (remove && state.State == DriverState.Missing))
                        Report(state.Status, state.State == DriverState.Removing ? state.Advice : "未检测到驱动，无需再次卸载。");
                    else
                        Report("请检查" + word + "状态", ex.GetBaseException().Message);
                }
            }
        }
        void OpenPreview()
        {
            if (previewOnly || supplied != null)
                return;
            try
            {
                using var preview = Process.Start(Program.PreviewStart());
            }
            catch (Exception ex) { Report("无法打开只读体验", ex.GetBaseException().Message); }
        }

        void Settings(object sender, RoutedEventArgs e)
        {
            Panel("设置与关于");
            if (previewOnly)
            {
                Subtitle(Program.ProductName + "   ·   只读体验");
                BodyText("测量与调校预览都在本地完成。不会安装驱动、写入设备或更改登录启动项。体验方案单独保存，正常版的设置保持不变。");
                Actions(ActionButton("开发者与赞助", ShowAbout, "TextAction"),
                    ActionButton("使用帮助", () => ShowHelp(null, null)),
                    ActionButton("许可与来源", ShowLicenses),
                    ActionButton("打开体验目录", () =>
                    {
                        try { Directory.CreateDirectory(home); Launch(home); }
                        catch (Exception ex) { Report("无法打开", ex.Message); }
                    }));
                return;
            }
            Subtitle("驱动与备份");
            BodyText("每次修改前都在本机备份，可逐步撤销最近 12 次连续修改。关闭程序后角度仍然生效，重启系统后默认清除。", 3);
            Actions(ActionButton("打开备份", () =>
            {
                try
                {
                    string dir = Path.Combine(home, "Backups");
                    Directory.CreateDirectory(dir);
                    Launch(dir);
                }
                catch (Exception ex) { Report("无法打开", ex.Message); }
            }), ActionButton("驱动管理", () => OpenDriver(null, null)));
            Divider();
            Subtitle("登录时恢复角度");
            bool registered = false;
            try
            {
                registered = prefs.RestoreEnabled && supplied == null && Login.IsRegistered();
            }
            catch { }
            bool enabled = registered;
            string text = enabled ? "已启用，仅恢复 " + Angles.Label(prefs.RestoreAngle) + "。如要更换角度，请关闭后重新启用。" :
                "默认关闭。启用后，只在驱动为默认配置且鼠标已连接时恢复角度。高级调校需手动载入和应用。";
            BodyText(text, 3);
            var login = ActionButton(enabled ? "关闭登录恢复" : "记住当前生效角度", () => ConfigureLogin(!enabled));
            login.IsEnabled = enabled || (HasDevice && !InvalidBase && Math.Abs(device.Angle) > .001 && Angles.Round(device.Angle) == device.Angle && !device.Distorted && !device.Accelerated);
            if (!login.IsEnabled)
                BodyText(HasDevice && Angles.Round(device.Angle) != device.Angle ?
                "当前角度精度高于 0.1°，请先手动应用所需角度。" : HasDevice && (device.Distorted || device.Accelerated) ?
                "当前配置另有方向或加速参数，请先在高级调校中检查。" : "先应用一个非零角度，再开启登录恢复。", 0, "Muted", 12);
            Actions(login);
            Divider();
            Subtitle(Program.ProductName);
            AddUpdateSettings();
            var preview = ActionButton("只读体验", OpenPreview);
            preview.ToolTip = "在独立窗口中体验测量。也可按住 Shift 启动 AxisTune。";
            Actions(ActionButton("开发者与赞助", ShowAbout, "TextAction"),
                preview,
                ActionButton("使用帮助", () => ShowHelp(null, null)),
                ActionButton("许可与来源", ShowLicenses));
        }
        void ConfigureLogin(bool enable)
        {
            if (previewOnly)
                return;
            string id = enable ? device.Id : "";
            double a = enable ? device.Angle : 0;
            Confirm(enable ? "启用登录恢复" : "关闭登录恢复", enable ?
                "每次登录当前 Windows 账户后，AxisTune 会尝试为「" + device.Label + "」恢复 " + Angles.Label(a) + "。如果已加载其他驱动设置，将跳过恢复。请保留程序所在路径。" :
                "将移除当前账户的 AxisTune 登录启动项。鼠标当前生效的角度不会改变。", enable ? "启用" : "关闭", () =>
                {
                    if (supplied != null)
                        return;
                    bool old = prefs.RestoreEnabled;
                    string oldId = prefs.RestoreId;
                    double oldAngle = prefs.RestoreAngle;
                    try
                    {
                        prefs.RestoreEnabled = enable;
                        prefs.RestoreId = id;
                        prefs.RestoreAngle = a;
                        prefs.Save(home);
                        Login.Register(enable);
                        Say(enable ? "已记住登录时恢复的角度。" : "已关闭登录恢复。");
                    }
                    catch (Exception ex)
                    {
                        prefs.RestoreEnabled = old;
                        prefs.RestoreAngle = oldAngle;
                        prefs.RestoreId = oldId;
                        SavePreferences();
                        Report("无法修改登录设置", ex.Message);
                    }
                });
        }

        void ApplyClick(object sender, RoutedEventArgs e)
        {
            if (InTune || recording || busy)
                return;
            if (previewOnly)
            {
                if (invalidDraft || !Angles.Valid(draft))
                    return;
                try
                {
                    if (supplied == null)
                        Clipboard.SetText(Angles.Number(draft));
                    Say("已复制预览角度 " + Angles.Label(draft) + "。");
                }
                catch (System.Runtime.InteropServices.ExternalException) { Say("剪贴板正被使用，请稍后再试。", true); }
                return;
            }
            if (!state.Ready)
            {
                OpenDriver(null, null);
                return;
            }
            if (device == null)
            {
                SelectMouse(null, null);
                return;
            }
            if (!HasDevice || busy || recording || InvalidBase || invalidDraft || !Angles.Valid(draft))
                return;
            string name = device.Label;
            string note = device.Shared ? "将复制当前配置供这只鼠标使用。" : "将在当前独立配置中修改角度。";
            if (device.Accelerated)
                note += "已有加速曲线将保留。";
            if (prefs.RestoreEnabled && prefs.RestoreId == device.Id)
                note += "登录恢复仍为 " + Angles.Label(prefs.RestoreAngle) + "，可在设置中更改。";
            string id = device.Id, hash = state.Fingerprint;
            double angle = draft;
            Confirm("应用到这只鼠标", name + "\n" + id + "\n\n" + Angles.CurrentLabel(device.Angle) + "    →    " + Angles.Label(angle) + "\n\n" +
                note + "系统和游戏都会受影响，同一硬件 ID 的设备共享此角度。将先备份原配置。", "确认应用", async () => await ExecuteChange(id, hash, angle, null));
        }
        void Undo(object sender, RoutedEventArgs e)
        {
            var item = undo;
            if (previewOnly || InTune || item == null || busy || state.Fingerprint != item.After)
                return;
            string note = prefs.RestoreEnabled && prefs.RestoreId == item.DeviceId ? "请同时检查设置中的登录恢复角度。" : "";
            if (item.OldTuning != null)
            {
                try
                {
                    item.OldTuning.Check();
                }
                catch (Exception ex) { Report("无法读取调校记录", ex.Message); return; }
                Confirm("撤销上次调校", item.Name + "\n\n" + item.OldTuning.Summary() + "\n\n将恢复原先的配置关联、曲线和设备参数。旋转角度仍为 " + Angles.CurrentLabel(item.OldAngle) + "。" + note,
                    "撤销调校", async () => await ExecuteChange(item.DeviceId, item.After, item.OldAngle, item));
                return;
            }
            Confirm("撤销上次应用", item.Name + "\n\n" + Angles.Label(item.NewAngle) + "    →    " + Angles.CurrentLabel(item.OldAngle) +
                "\n\n将恢复这只鼠标原先的配置关联和旋转角度。" + (item.Previous != null ? "之后还可继续撤销上一项。" : "") + note, "撤销应用", async () => await ExecuteChange(item.DeviceId, item.After, item.OldAngle, item));
        }

        async System.Threading.Tasks.Task ExecuteChange(string id, string fingerprint, double angle, Receipt previous, Tuning tune = null)
        {
            if (previewOnly || InTune || busy || recording || backend == null)
                return;
            bool advanced = tune != null || previous?.OldTuning != null;
            double oldDraft = draft;
            bool keepDraft = advanced && device?.Id == id && !invalidDraft && Angles.Valid(oldDraft);
            writeLock = true;
            SetBusy(true);
            Say("正在备份、写入并核对驱动设置，约需 1 秒…");
            string error = null;
            try
            {
                if (staleDevices)
                    throw RawConfig.Stale();
                var service = backend;
                await Task.Run(() => previous != null ? service.Undo(previous, fingerprint) :
                    tune != null ? ((ITuningBackend)service).ApplyTuning(id, fingerprint, tune) :
                    service.Apply(id, fingerprint, angle));
                prefs.LastDevice = id;
                SavePreferences();
            }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            finally { writeLock = false; SetBusy(false); }
            await RefreshAsync(false);
            if (keepDraft && device?.Id == id)
                SetDraft(oldDraft);
            if (error != null)
            {
                Report("无法确认更改", error + "\n\n已重新读取状态。请核对当前角度后再继续。");
                return;
            }
            if (!state.Ready || device == null || device.Id != id || Math.Abs(device.Angle - angle) > .00001)
            {
                Say("驱动或设备状态发生变化，请刷新检查。", true);
                return;
            }
            if (advanced)
            {
                editTune = null;
                Say((previous == null ? "已应用并核对调校。" : "已恢复并核对原调校。") + (device.Disabled ? "当前已暂停此设备的处理。" : "旋转角度仍为 " + Angles.CurrentLabel(device.Angle) + "。"));
                return;
            }
            Say((previous == null ? "已应用并核对 " : "已恢复并核对 ") + Angles.Label(device.Angle) + "。可以再测一次，观察偏移。");
        }
    }
}
