using AxisTune.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace AxisTune
{
    public partial class MainWindow
    {
        readonly DispatcherTimer tuneDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        readonly HashSet<TextBox> incomplete = new HashSet<TextBox>();
        readonly int[] extents = { 20, 50, 100, 200 };
        int section, extent = 1;
        bool verticalAxis, reverseView;
        Tuning editTune;
        ResponseSampler sampler;
        CurveSamples samples;
        PlotMetric metric;
        string tuneHash, tuneId, sourceStamp, previewError;
        bool InTune => TunePage.Visibility == Visibility.Visible;
        bool TuneConnected => state.Ready && device?.Tune != null && device.Id == tuneId && tuneHash == state.Fingerprint;
        bool ValidPreview => samples != null && string.IsNullOrEmpty(previewError) && !tuneDelay.IsEnabled && incomplete.Count == 0;

        void InitTuning()
        {
            tuneDelay.Tick += (_, __) => PreviewTuning();
            ResponseChart.Readout += message => TuneReadout.Text = message;
        }
        void DisposeTuning()
        {
            tuneDelay.Stop();
            sampler?.Dispose();
            sampler = null;
        }
        void OpenTuning(object sender, RoutedEventArgs e)
        {
            if (recording || busy || HasPanel || InTune)
                return;
            if (state.State == DriverState.MissingRuntime || state.State == DriverState.BrokenFiles || backend == null)
            {
                Report("无法载入计算组件", state.Advice);
                return;
            }
            try
            {
                sampler ??= new ResponseSampler();
            }
            catch (Exception ex) { Report("无法生成预览", ex.GetBaseException().Message); return; }
            bool resumeEdit = editTune != null && tuneId == device?.Id && tuneHash == state.Fingerprint;
            tuneId = device?.Id;
            tuneHash = state.Fingerprint;
            Main.Visibility = Visibility.Collapsed;
            TunePage.Visibility = Visibility.Visible;
            DriverButton.IsEnabled = SettingsButton.IsEnabled = false;
            TuneTarget.Text = TuneConnected ? device.Label + "   ·   " + Angles.CurrentLabel(device.Angle) : "离线预览";
            TuneTarget.ToolTip = TuneConnected ? device.Id : "预览和保存无需安装驱动";
            var initial = TuneConnected ? device.Tune : new Tuning();
            sourceStamp = initial.Stamp();
            if (!resumeEdit)
            {
                section = 0;
                verticalAxis = false;
                LoadTuning(initial);
            }
            else
                PreviewTuning();
            TuneBack.Focus();
        }
        void CloseTuning(object sender, RoutedEventArgs e)
        {
            if (!InTune || busy || HasPanel)
                return;
            tuneDelay.Stop();
            TunePage.Visibility = Visibility.Collapsed;
            Main.Visibility = Visibility.Visible;
            UpdateView();
            AdvancedButton.Focus();
            if (staleDevices)
            {
                change.Stop();
                change.Start();
            }
        }
        void LoadTuning(Tuning value)
        {
            editTune = value.Copy();
            verticalAxis = false;
            incomplete.Clear();
            BuildFields();
            PreviewTuning();
        }
        void ResetTuning(object sender, RoutedEventArgs e)
        {
            LoadTuning(new Tuning());
            TuneMessage("已在预览中恢复默认调校。角度保持不变。");
        }
        void PickMetric(object sender, RoutedEventArgs e)
        {
            metric = (PlotMetric)int.Parse((string)((RadioButton)sender).Tag, CultureInfo.InvariantCulture);
            PaintResponse();
        }
        void NextExtent(object sender, RoutedEventArgs e)
        {
            extent = (extent + 1) % extents.Length;
            ChartExtent.Content = "范围 " + extents[extent] + " ↻";
            PreviewTuning();
        }
        void FlipPreview(object sender, RoutedEventArgs e)
        {
            reverseView = !reverseView;
            PaintResponse();
        }
        void QueuePreview()
        {
            tuneDelay.Stop();
            TuneSave.IsEnabled = TuneApply.IsEnabled = false;
            tuneDelay.Start();
        }
        void PreviewTuning()
        {
            tuneDelay.Stop();
            if (!InTune || editTune == null)
                return;
            samples = null;
            previewError = null;
            try
            {
                if (incomplete.Count > 0)
                    throw new InvalidOperationException("请先修正标红的数值，再切换参数或保存。");
                samples = sampler.Sample(editTune, extents[extent]);
            }
            catch (Exception ex) { previewError = ex.GetBaseException().Message; }
            PaintResponse();
            RefreshTuneStatus();
        }
        void PaintResponse()
        {
            ResponseChart.Set(samples, metric, reverseView);
            bool split = ResponseChart.Split;
            AxisX.Text = split ? (reverseView ? "向左" : "向右") : (reverseView ? "向左 / 向上" : "向右 / 向下");
            AxisY.Text = reverseView ? "向上" : "向下";
            AxisYLegend.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
            FlipAxis.Content = reverseView ? "查看右 / 下" : "查看左 / 上";
            string y = metric == PlotMetric.Gain ? "增益为输出速度对输入速度的斜率。" : metric == PlotMetric.Velocity ?
                "纵轴为输出速度，单位 counts/ms。" : "纵轴为输出与输入的速度比。";
            PreviewNote.Text = editTune?.Bypass == true ? "已暂停此设备的 Raw Accel 处理。预览按原始移动显示，包括角度在内的配置暂不生效。" :
                y + "横轴为输入速度。稳态预览不含旋转和时间平滑。";
        }
        void TuneMessage(string message, bool warning = false)
        {
            TuneStatus.Text = message;
            TuneStatus.SetResourceReference(ForegroundProperty, warning ? "Danger" : "Subtle");
        }
        void RefreshTuneStatus()
        {
            TuneSave.IsEnabled = ValidPreview;
            bool changed = ValidPreview && editTune.Canonical().Stamp() != sourceStamp;
            TuneApply.IsEnabled = changed && TuneConnected && !staleDevices && !previewOnly && backend is ITuningBackend && Angles.Valid(device.Angle);
            if (!ValidPreview)
                TuneMessage(previewError ?? "正在更新预览…", true);
            else if (staleDevices)
                TuneMessage("鼠标连接发生了变化。可先保存方案，再返回首页刷新。", true);
            else if (previewOnly || !state.Ready)
                TuneMessage("仅预览，可在本机保存方案。调校方案不包含旋转角度。");
            else if (!TuneConnected)
                TuneMessage("可离线预览。应用前请先返回首页选择鼠标。");
            else if (!Angles.Valid(device.Angle))
                TuneMessage("当前角度超出 ±45°，请先在原工具中恢复。", true);
            else if (editTune.Bypass)
                TuneMessage("暂停处理会同时停用这只鼠标的角度校正。", true);
            else if (!changed)
                TuneMessage("已读取生效参数。修改后可预览，确认应用后生效。");
            else
                TuneMessage("正在预览。应用调校将保留当前生效角度 " + Angles.CurrentLabel(device.Angle) + "。");
        }

        void TuneTab(object sender, RoutedEventArgs e)
        {
            var b = (RadioButton)sender;
            int next = int.Parse((string)b.Tag, CultureInfo.InvariantCulture);
            if (next == section)
                return;
            if (incomplete.Count > 0)
            {
                RestoreSelection();
                PreviewTuning();
                return;
            }
            section = next;
            BuildFields();
        }
        void RestoreSelection() => ((RadioButton)TuneTabs.Children[section]).IsChecked = true;
        void BuildFields()
        {
            RestoreSelection();
            TuneFields.Children.Clear();
            TuneScroll.ScrollToTop();
            switch (section)
            {
                case 0:
                    CurveFields();
                    break;
                case 1:
                    SensitivityFields();
                    break;
                case 2:
                    DirectionFields();
                    break;
                default:
                    DeviceFields();
                    break;
            }
        }


        void Hint(string text)
        {
            var p = Paragraph(text, 9, "Subtle", 13);
            p.Margin = new Thickness(0, 3, 0, 10);
            TuneFields.Children.Add(p);
        }
        void Rule()
        {
            var line = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 14) };
            line.SetResourceReference(BackgroundProperty, "Line");
            TuneFields.Children.Add(line);
        }
        void Field(string name, FrameworkElement control, string hint = null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
            var label = Paragraph(name, 0, "Text");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 10, 0);
            if (!string.IsNullOrEmpty(hint))
                row.ToolTip = label.ToolTip = control.ToolTip = hint;
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            row.Children.Add(label);
            TuneFields.Children.Add(row);
        }
        void Number(string name, double initial, Action<double> set, string unit = "", string help = null, bool integer = false)
        {
            var input = new TextBox
            {
                Style = (Style)FindResource("Entry"),
                Text = initial.ToString("G15", CultureInfo.InvariantCulture),
                Width = 119,
                Height = 34,
                MaxLength = 24,
                TextAlignment = TextAlignment.Right,
                Padding = new Thickness(9, 0, 9, 0)
            };
            AutomationProperties.SetName(input, name);
            input.GotKeyboardFocus += (_, __) => input.SelectAll();
            input.TextChanged += (_, __) =>
            {
                bool valid = double.TryParse(input.Text.Trim().Replace('，', '.').Replace(',', '.'), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double parsed) && !double.IsNaN(parsed) && !double.IsInfinity(parsed) &&
                    (!integer || (parsed == Math.Truncate(parsed) && parsed <= int.MaxValue && parsed >= int.MinValue));
                if (valid)
                {
                    set(parsed);
                    incomplete.Remove(input);
                }
                else
                    incomplete.Add(input);
                input.SetResourceReference(ForegroundProperty, valid ? "Text" : "Danger");
                input.SetResourceReference(BorderBrushProperty, valid ? "Line" : "Danger");
                QueuePreview();
            };
            var group = new StackPanel { Orientation = Orientation.Horizontal };
            group.Children.Add(input);
            var suffix = Paragraph(unit, 0, "Subtle", 12);
            suffix.VerticalAlignment = VerticalAlignment.Center;
            suffix.Width = 40;
            suffix.Margin = new Thickness(9, 0, 0, 0);
            group.Children.Add(suffix);
            Field(name, group, help);
        }
        void Choice(string name, string[] options, int selected, Action<int> changeValue, int columns = 0, string help = null)
        {
            bool full = columns > 0;
            var choices = new UniformGrid { Columns = full ? columns : options.Length };
            var frame = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = choices };
            frame.SetResourceReference(BackgroundProperty, "Hover");
            if (!full)
                frame.Width = options.Length == 3 ? 232 : 198;
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                var button = new RadioButton
                {
                    Content = options[i],
                    Style = (Style)FindResource("Segment"),
                    IsChecked = i == selected,
                    Height = full ? 33 : 30,
                    Padding = new Thickness(4, 0, 4, 0)
                };
                AutomationProperties.SetName(button, name + " " + options[i]);
                button.Click += (_, __) =>
                {
                    if (selected == index)
                        return;
                    if (incomplete.Count > 0)
                    {
                        ((RadioButton)choices.Children[selected]).IsChecked = true;
                        PreviewTuning();
                        return;
                    }
                    changeValue(index);
                    BuildFields();
                    PreviewTuning();
                };
                choices.Children.Add(button);
            }
            if (full)
            {
                frame.Margin = new Thickness(0, 1, 0, 15);
                TuneFields.Children.Add(frame);
            }
            else
                Field(name, frame, help);
        }
        void CurveFields()
        {
            var t = editTune;
            Choice("计算方式", new[] { "整体", "分开 X / Y" }, t.Separate ? 1 : 0, i => { t.Separate = i == 1; verticalAxis = false; },
                help: "整体模式按合成速度计算。分开模式下每个方向单独计算加速。");
            if (t.Separate)
                Choice("编辑轴", new[] { "水平 X", "垂直 Y" }, verticalAxis ? 1 : 0, i => verticalAxis = i == 1);
            var c = t.Separate && verticalAxis ? t.Y : t.X;
            Choice("曲线", ResponseCurve.Names, (int)c.Kind, i =>
            {
                var kind = (CurveKind)i;
                if (kind == CurveKind.Classic && c.ClassicPower == 2)
                    c.ClassicPower = 2.5;
                if (kind == CurveKind.Linear)
                    c.ClassicPower = 2;
                if (kind == CurveKind.Table && string.IsNullOrWhiteSpace(c.Points))
                {
                    c.Gain = false;
                    c.Points = "1,1; 5,1.05; 10,1.2; 25,1.5";
                }
                c.Kind = kind;
            }, 4);
            if (c.Kind == CurveKind.Off)
            {
                Hint("当前未启用加速。只调整鼠标角度时，保留此选项即可。");
                Rule();
                Hint("想试试速度变化，可以从「自然」开始。切换曲线或修改参数后，右侧会显示快慢移动时的响应。");
                return;
            }
            if (c.Kind == CurveKind.Table)
            {
                Choice("纵轴含义", new[] { "灵敏度", "输出速度" }, c.Gain ? 1 : 0, i => c.Gain = i == 1);
                var box = new TextBox
                {
                    Style = (Style)FindResource("Entry"),
                    Height = 84,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalContentAlignment = VerticalAlignment.Top,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Padding = new Thickness(10, 7, 10, 7),
                    MaxLength = 16384,
                    Text = c.Points
                };
                AutomationProperties.SetName(box, "查找表数据");
                box.TextChanged += (_, __) => { c.Points = box.Text; QueuePreview(); };
                TuneFields.Children.Add(box);
                Hint("每行一组「输入速度," + (c.Gain ? "输出速度" : "灵敏度倍率") + "」，也可用分号分隔。支持 2 至 257 个点，输入速度须大于 0 且递增。");
                return;
            }
            Choice("曲线定义", new[] { "灵敏度", "增益" }, c.Gain ? 1 : 0, i => c.Gain = i == 1,
                help: "增益指输出速度随输入速度变化的斜率。切换后按新含义解释参数。");
            string speed = t.Dpi > 0 ? "in/s" : "c/ms";
            void Threshold() => Number("起始速度", c.Threshold, v => c.Threshold = v, speed, "低于该速度时不加速。");
            if (c.Kind == CurveKind.Linear || c.Kind == CurveKind.Classic || c.Kind == CurveKind.Power)
            {
                Choice("限制方式", new[] { "输出", "输入", "双限" }, (int)c.Cap, i => c.Cap = (LimitKind)i);
                if (c.Kind == CurveKind.Power)
                {
                    if (c.Cap != LimitKind.Both)
                        Number("缩放", c.Scale, v => c.Scale = v);
                    Number("幂指数", c.Power, v => c.Power = v);
                    Number("起始倍率", c.OutputOffset, v => c.OutputOffset = v, "×");
                }
                else
                {
                    if (c.Cap != LimitKind.Both)
                        Number("加速度", c.Rate, v => c.Rate = v);
                    if (c.Kind == CurveKind.Classic)
                        Number("经典指数", c.ClassicPower, v => c.ClassicPower = v, "", "指数为 2 时等同于线性。");
                    Threshold();
                }
                if (c.Cap != LimitKind.Output)
                    Number("输入上限", c.CapX, v => c.CapX = v, speed);
                if (c.Cap != LimitKind.Input)
                    Number("输出上限", c.CapY, v => c.CapY = v, "×");
                Hint(c.Cap == LimitKind.Both ? "双限模式根据两个上限反算曲线强度。" : "单个上限设为 0 表示不限制。");
            }
            else if (c.Kind == CurveKind.Natural)
            {
                Number("衰减率", c.Decay, v => c.Decay = v);
                Threshold();
                Number("渐近倍率", c.Limit, v => c.Limit = v, "×");
                Hint("速度越快，曲线越接近设定倍率。衰减率决定接近的快慢。");
            }
            else
            {
                if (c.Kind == CurveKind.Jump)
                {
                    Number("跳变速度", c.CapX, v => c.CapX = v, speed);
                    Number("跳变倍率", c.CapY, v => c.CapY = v, "×");
                }
                else
                {
                    Number("同步速度", c.SyncSpeed, v => c.SyncSpeed = v, speed);
                    Number("伽马", c.Gamma, v => c.Gamma = v);
                    Number("动力系数", c.Motivity, v => c.Motivity = v);
                }
                Number("平滑度", c.Smooth, v => c.Smooth = v);
                Hint("平滑度可设为 0 至 1，控制曲线过渡形状。");
            }
        }


        void SensitivityFields()
        {
            var t = editTune;
            Number("灵敏度倍率", t.Multiplier, v => t.Multiplier = v, "×", "输出 DPI 除以 1000。");
            Number("纵横比   Y / X", t.Yx, v => t.Yx = v, "×", "垂直灵敏度相对于水平灵敏度。");
            Number("向左倍率   L / R", t.Lr, v => t.Lr = v, "×", "仅改变向左移动时的水平分量。");
            Number("向上倍率   U / D", t.Ud, v => t.Ud = v, "×", "仅改变向上移动时的垂直分量。");
            Hint(t.Dpi > 0 ? "设备 DPI 归一化已开启。实际基础倍率等于灵敏度倍率 × 1000 ÷ 设备 DPI。" : "方向倍率均为 1 时，四个方向保持一致。");
            Rule();
            Number("角度吸附", t.Snap, v => t.Snap = v, "°", "0 至 45 度。将接近水平或垂直的移动吸附到该方向。");
            Number("输入速度上限", t.MaxSpeed, v => t.MaxSpeed = v, t.Dpi > 0 ? "in/s" : "c/ms", "0 表示不限制。");
            Hint("吸附会拉直接近轴线的轨迹。测量传感器角度前，请将吸附设为 0，方向倍率设为 1。");
        }
        void DirectionFields()
        {
            var t = editTune;
            Number("X 输入权重", t.DomainX, v => t.DomainX = v, "×");
            Number("Y 输入权重", t.DomainY, v => t.DomainY = v, "×");
            Number("X 输出权重", t.RangeX, v => t.RangeX = v, "×");
            Number("Y 输出权重", t.RangeY, v => t.RangeY = v, "×");
            if (!t.Separate)
                Number("距离范数   Lp", t.Norm, v => t.Norm = v, "", "2 代表欧氏距离，1 代表曼哈顿距离。");
            Hint("输入权重影响曲线取样的速度，输出权重改变加速幅度。");
            Rule();
            Number("输入平滑", t.InputMs, v => t.InputMs = v, "ms");
            Number("倍率平滑", t.ScaleMs, v => t.ScaleMs = v, "ms");
            Number("输出平滑", t.OutputMs, v => t.OutputMs = v, "ms");
            Hint("按半衰期设置，0 代表关闭。较长的平滑时间可能使快速变向的响应变慢。");
        }
        void DeviceFields()
        {
            var t = editTune;
            Choice("Raw Accel 处理", new[] { "启用", "暂停" }, t.Bypass ? 1 : 0, i => t.Bypass = i == 1);
            Hint("暂停时设备仍可正常移动，驱动会跳过此设备的角度校正和调校。");
            Rule();
            Number("设备 DPI", t.Dpi, v => t.Dpi = (int)v, "DPI", integer: true);
            Number("回报率", t.Hz, v => t.Hz = (int)v, "Hz", integer: true);
            Hint("填写鼠标的实际值。DPI 为 0 时不归一化，回报率为 0 时自动估算。这里不会修改鼠标硬件。");
            Choice("采样间隔", new[] { "动态", "固定" }, t.FixedInterval ? 1 : 0, i => t.FixedInterval = i == 1);
            if (!t.FixedInterval)
            {
                Number("最短间隔", t.MinMs, v => t.MinMs = v, "ms");
                Number("最长间隔", t.MaxMs, v => t.MaxMs = v, "ms");
            }
            Hint(t.FixedInterval ? "固定间隔按回报率计算，请填写非零回报率。" : "动态间隔用于限制极端采样时间对速度的影响。通常无需更改。");
        }
        void SaveTuning(object sender, RoutedEventArgs e)
        {
            PreviewTuning();
            if (!ValidPreview)
                return;
            var library = TuneLibrary.Load(home);
            Panel("保存调校方案");
            var saved = editTune.Canonical();
            BodyText(saved.Summary(), 12, "Text");
            BodyText("包含加速、灵敏度、方向与平滑和设备参数。不会保存旋转角度或设备标识。");
            string name = "调校 " + (library.Items.Count + 1);
            var entry = new TextBox { Style = (Style)FindResource("Entry"), MaxLength = 28, Text = name };
            AutomationProperties.SetName(entry, "调校方案名");
            Body.Children.Add(entry);
            var prompt = Paragraph("", 0, "Danger", 13);
            Body.Children.Add(prompt);
            void Save()
            {
                string title = entry.Text.Trim();
                if (title.Length == 0 || title.Any(char.IsControl))
                {
                    prompt.Text = "请输入有效名称。";
                    return;
                }
                if (library.Items.Count >= 16)
                {
                    prompt.Text = "已达 16 个方案，请先删除一个。";
                    return;
                }
                if (library.Items.Any(p => string.Equals(p.Name, title, StringComparison.OrdinalIgnoreCase)))
                {
                    prompt.Text = "已有同名调校方案，请换个名字。";
                    return;
                }
                var item = new TunePreset { Name = title, Values = saved };
                library.Items.Insert(0, item);
                try
                {
                    library.Save(home);
                    Dismiss();
                    TuneMessage("已保存调校方案「" + title + "」。");
                }
                catch (Exception ex) { library.Items.Remove(item); prompt.Text = ex.Message; }
            }
            entry.KeyDown += (_, ev) => { if (ev.Key == Key.Enter) { ev.Handled = true; Save(); } };
            Actions(ActionButton("取消", Dismiss), ActionButton("保存调校", Save, "Primary"));
            entry.Focus();
            entry.SelectAll();
        }
        void ShowTuningLibrary(object sender, RoutedEventArgs e)
        {
            Panel("我的调校方案");
            var library = TuneLibrary.Load(home);
            BodyText("载入仅替换当前预览。请在应用前核对设备 DPI、回报率和处理状态。");
            if (TuneConnected)
            {
                Actions(ActionButton("重新载入生效参数", () => { Dismiss(); LoadTuning(device.Tune); }));
            }
            if (library.Items.Count == 0)
                BodyText("还没有保存的方案。调好参数后，点击页面右下方的「保存方案」。", 0, "Muted");
            foreach (var item in library.Items)
            {
                Divider();
                Subtitle(item.Name);
                BodyText(item.Values.Summary(), 0);
                Actions(ActionButton("删除", () => Confirm("删除调校方案", "确定删除「" + item.Name + "」吗？当前生效参数将保持不变。", "删除", () =>
                {
                    try
                    {
                        library.Items.Remove(item);
                        library.Save(home);
                        ShowTuningLibrary(null, null);
                    }
                    catch (Exception ex) { Report("无法删除", ex.Message); }
                }), "Tool"), ActionButton("载入预览", () =>
                {
                    Dismiss();
                    section = 0;
                    LoadTuning(item.Values);
                    if (ValidPreview && !staleDevices)
                        TuneMessage("已载入「" + item.Name + "」，请核对设备设置后再应用。");
                }));
            }
        }
        void ConfirmTuning(object sender, RoutedEventArgs e)
        {
            if (!InTune || busy || HasPanel || previewOnly)
                return;
            PreviewTuning();
            if (!TuneApply.IsEnabled)
                return;
            var settings = editTune.Canonical();
            string id = tuneId, hash = tuneHash;
            var angle = device.Angle;
            string note = settings.Bypass ? "此设备将暂停所有 Raw Accel 处理，包含角度校正。" :
                (device.Disabled ? "这只鼠标将重新启用 Raw Accel 处理。" : "");
            if (device.Shared)
                note += "将复制当前配置，单独给这只鼠标使用。";
            if (prefs.RestoreEnabled && prefs.RestoreId == id)
                note += "登录恢复仅包含角度。";
            string message = device.Label + "\n" + id + "\n\n" + settings.Summary() + "\n\n" +
                "当前旋转角度 " + Angles.CurrentLabel(angle) + " 保持不变。" + note +
                "调校会影响桌面和游戏中使用相同硬件 ID 的鼠标。将先备份并核对写入结果。\n\n参数变化\n" + settings.DescribeChanges(device.Tune);
            Confirm("将调校应用到鼠标", message, "确认调校", async () =>
            {
                CloseTuning(null, null);
                await ExecuteChange(id, hash, angle, null, settings);
            });
        }
    }
}
