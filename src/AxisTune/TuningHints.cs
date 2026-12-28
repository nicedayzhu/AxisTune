using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AxisTune.Core;

namespace AxisTune
{
    public partial class MainWindow
    {
        // Keep help inside the existing workspace, in the same scaled coordinates as the inputs.
        // The overlay is transparent to input, so showing it never changes the hovered element.
        sealed class HelpTarget
        {
            public FrameworkElement Owner, Editor;
            public TuneTopic Topic;
            public int Option;
            public TuneTip Copy;
        }
        static readonly DependencyProperty HelpTargetProperty = DependencyProperty.RegisterAttached(
            "ParameterHelp", typeof(HelpTarget), typeof(MainWindow), new PropertyMetadata(null));
        readonly DispatcherTimer helpDelay = new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch recentTip = new Stopwatch();
        readonly List<HelpTarget> helpTargets = new List<HelpTarget>();
        int fixedHelps;
        HelpTarget hovered;
        bool HelpVisible => GuideLayer != null && GuideLayer.Visibility == Visibility.Visible;

        void InitGuides()
        {
            helpDelay.Tick += (_, __) =>
            {
                helpDelay.Stop();
                if (hovered != null)
                    Reveal(hovered);
            };
            // Hit-test the visible control, including the text, unit and empty space in a row.
            TunePage.AddHandler(Mouse.MouseMoveEvent, new MouseEventHandler((_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed)
                    return;
                TrackHelp(e.GetPosition(TunePage));
            }), true);
            TunePage.MouseLeave += (_, __) => DismissGuide();
            TunePage.PreviewMouseDown += (_, __) => DismissGuide();
            TunePage.PreviewMouseWheel += (_, __) => DismissGuide();
            TunePage.SizeChanged += (_, __) => DismissGuide();
            TuneScroll.ScrollChanged += (_, e) => { if (e.OriginalSource == TuneScroll && e.VerticalChange != 0) DismissGuide(); };
            // A wrapped line can change height after the first measure (e.g. F1 right after scrolling).
            // Use the final arranged size too, before WPF presents that frame.
            GuideCard.SizeChanged += (_, e) =>
            {
                if (HelpVisible && hovered?.Owner.IsDescendantOf(TunePage) == true)
                    PositionGuide(hovered.Owner, e.NewSize);
            };
            TunePage.IsVisibleChanged += (_, __) => { if (!TunePage.IsVisible) DismissGuide(); };
            GuideTo(TuneContext, TuneTopic.Connection);
            GuideTo(TuneBack, TuneTopic.Back);
            GuideTo(TuneReset, TuneTopic.Reset);
            GuideTo(TuneLibraryButton, TuneTopic.Library);
            GuideTo(SaveArea, TuneTopic.Save, editor: TuneSave);
            GuideTo(ApplyArea, TuneTopic.Apply, editor: TuneApply);
            for (int j = 0; j < TuneTabs.Children.Count; j++)
                GuideTo((FrameworkElement)TuneTabs.Children[j], TuneTopic.Tabs, j);
            GuideTo(ShowSensitivity, TuneTopic.Metric, 0);
            GuideTo(ShowVelocity, TuneTopic.Metric, 1);
            GuideTo(ShowGain, TuneTopic.Metric, 2);
            GuideTo(ChartExtent, TuneTopic.Extent);
            GuideTo(FlipAxis, TuneTopic.Flip);
            GuideTo(ResponseHeading, TuneTopic.Readout);
            GuideTo(TuneReadout, TuneTopic.Readout);
            GuideTo(PreviewNote, TuneTopic.Readout);
            fixedHelps = helpTargets.Count;
        }
        void GuideTo(FrameworkElement owner, TuneTopic key, int index = -1, FrameworkElement editor = null)
        {
            var item = new HelpTarget { Owner = owner, Topic = key, Option = index, Editor = editor };
            owner.SetValue(HelpTargetProperty, item);
            helpTargets.Add(item);
        }
        void ClearFieldGuides()
        {
            DismissGuide();
            // Removed controls have no remaining references from the window or the timer.
            if (helpTargets.Count > fixedHelps)
                helpTargets.RemoveRange(fixedHelps, helpTargets.Count - fixedHelps);
        }

        TuneTip TipFor(HelpTarget item)
        {
            if (item.Topic == TuneTopic.Connection)
                return ConnectionTip();
            if (item.Topic == TuneTopic.Apply && !TuneApply.IsEnabled)
            {
                if (!ValidPreview)
                    return new TuneTip("暂时无法应用", previewError ?? "正在检查参数。", "请按提示修正参数，再检查预览。", context: "操作");
                if (staleDevices || !TuneConnected || previewOnly)
                {
                    var reason = ConnectionTip();
                    return new TuneTip("为什么不能应用", reason.Body, reason.Example, context: "操作");
                }
                if (!Angles.Valid(device.Angle))
                    return new TuneTip("暂时无法应用", "当前生效角度超出 ±45°。", "请先在原配置工具中恢复角度。", context: "操作");
                return new TuneTip("当前参数已生效", "还没有需要写入的改动。", "先调整参数或载入方案。确认应用前只改变预览。", context: "操作");
            }
            if (item.Topic == TuneTopic.Save && !ValidPreview)
                return new TuneTip("暂时无法保存", previewError ?? "正在检查参数。", "修正输入后就能保存，无需安装驱动。", context: "操作");
            if (item.Topic == TuneTopic.Apply && editTune.Bypass)
                return new TuneTip("暂停这只鼠标的处理", "确认后，驱动会跳过这只鼠标的全部修正，包括角度。", "只想取消加速时保留设备处理，在曲线页选择关闭。", context: "提示");
            return TuneGuide.Describe(item.Topic, editTune, verticalAxis, item.Option);
        }

        void RefreshGuides()
        {
            if (!InTune || editTune == null)
                return;
            var connection = ConnectionTip();
            bool live = TuneConnected && !staleDevices;
            TuneTarget.Text = live ? device.Label + "   ·   " + Angles.CurrentLabel(device.Angle) : "离线预览";
            TuneReason.Text = live ? "" : "   ·   " + connection.Title;
            AutomationProperties.SetName(TuneContext, TuneTarget.Text + TuneReason.Text);
            foreach (var item in helpTargets)
            {
                item.Copy = TipFor(item);
                string spoken = item.Copy.Spoken;
                AutomationProperties.SetHelpText(item.Owner, spoken);
                if (item.Editor != null)
                    AutomationProperties.SetHelpText(item.Editor, spoken);
            }
            if (HelpVisible && hovered != null)
                Reveal(hovered);
        }
        TuneTip ConnectionTip()
        {
            TuneTip Explain(string title, string body, string next)
            {
                if (previewOnly)
                    next += " 当前为只读体验，不能直接应用。";
                return new TuneTip(title, body, next, context: "操作");
            }
            if (staleDevices)
                return Explain("设备已变化", "鼠标连接发生变化，为了避免改错设备，已暂停应用。", "先保存草稿，返回首页刷新并重新选择鼠标。");
            if (!state.Ready)
            {
                return state.State switch
                {
                    DriverState.Missing => Explain("未安装驱动", "未检测到 Raw Accel 驱动。离线与网络无关，可以测量、预览和保存方案，鼠标手感保持不变。", "如需应用，请在普通模式下安装官方驱动并重启。"),
                    DriverState.Removing => Explain("卸载待重启", "本次启动中，已加载的驱动仍可能影响鼠标输入。", "保存工作后重新启动 Windows，无需再次卸载。"),
                    DriverState.Incomplete => Explain("驱动状态异常", "无法确认系统中的驱动是否完整，已暂停写入。", "请先重启 Windows，再回首页刷新。"),
                    DriverState.Restart => Explain("驱动未就绪", "检测到驱动文件，但暂时无法连接 Raw Accel。", "刚安装或卸载过驱动时，先重启 Windows，再回首页刷新。"),
                    DriverState.Incompatible => Explain("驱动版本不符", "当前驱动与本版支持的接口不匹配，已停用写入。", "在首页打开驱动管理，核对版本。请勿直接覆盖安装。"),
                    DriverState.MissingRuntime => Explain("缺少运行库", "计算组件需要微软 Visual C++ x64 运行库。", "检查运行库并重启程序。"),
                    DriverState.BrokenFiles => Explain("组件校验失败", "程序文件缺失或版本不一致。", "请重新完整解压官方发布的 AxisTune 文件。"),
                    _ => Explain("无法读取驱动", "当前无法读取 Raw Accel 的配置，已保留离线预览。", "回到首页刷新。若仍无法连接，请检查驱动状态并避免多个配置工具同时运行。")
                };
            }
            if (state.Targets.Count == 0)
                return Explain("未检测到鼠标", "驱动已连接，但没有检测到可设置的鼠标。", "连接鼠标后，返回首页刷新设备列表。");
            if (device == null)
                return Explain("尚未选择鼠标", "驱动已连接，尚未指定要调整的鼠标。当前预览使用本地参数。", "可以先保存方案，返回首页选择鼠标，再打开高级调校。");
            if (!TuneConnected)
                return Explain("未读取设备配置", "目前没有这只鼠标可用的驱动配置。", "先保存草稿，回到首页刷新状态并重新选择设备。");
            if (previewOnly)
                return new TuneTip("只读体验", "已读取这只鼠标的参数。只读体验关闭了安装和写入功能。", "可在这里预览、保存方案。需要应用时，请直接打开 AxisTune.exe。", context: "操作");
            return new TuneTip("当前调校设备", "已读取驱动配置。修改仅影响预览，确认应用后才会改变实际手感。",
                device.Disabled ? "这只鼠标已暂停处理，可在「设备」中重新启用。" : "应用调校会保留已生效的旋转角度。同一硬件 ID 的设备会共用设置。", context: "提示");
        }

        static HelpTarget TargetOf(DependencyObject source)
        {
            while (source != null)
            {
                if (source.GetValue(HelpTargetProperty) is HelpTarget item)
                    return item;
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            }
            return null;
        }

        internal void TrackHelp(Point point)
        {
            if (!InTune || HasPanel || busy || closing)
                return;
            var next = TargetOf(TunePage.InputHitTest(point) as DependencyObject);
            if (ReferenceEquals(next, hovered))
                return;
            DismissGuide();
            if (next == null)
                return;
            hovered = next;
            helpDelay.Interval = TimeSpan.FromMilliseconds(recentTip.IsRunning && recentTip.ElapsedMilliseconds < 450 ? 165 : 380);
            helpDelay.Start();
        }
        void DismissGuide()
        {
            helpDelay.Stop();
            hovered = null;
            if (HelpVisible)
            {
                GuideLayer.Visibility = Visibility.Collapsed;
                recentTip.Restart();
            }
        }
        void ConnectionHelp(object sender, RoutedEventArgs e)
        {
            if (!InTune || HasPanel)
                return;
            Reveal(TargetOf(TuneContext));
        }
        bool GuideKeyDown(KeyEventArgs e)
        {
            bool esc = e.Key == Key.Escape && HelpVisible;
            if (e.Key == Key.F1)
            {
                if (!e.IsRepeat)
                {
                    var target = hovered ?? TargetOf(e.OriginalSource as DependencyObject) ?? TargetOf(Keyboard.FocusedElement as DependencyObject);
                    if (HelpVisible)
                        DismissGuide();
                    else
                        Reveal(target ?? TargetOf(TuneContext));
                }
                e.Handled = true;
                return true;
            }
            DismissGuide();
            if (esc)
                e.Handled = true;
            return esc;
        }

        void Reveal(HelpTarget target)
        {
            helpDelay.Stop();
            if (!InTune || HasPanel || busy || closing || target?.Copy == null ||
                !target.Owner.IsVisible || !target.Owner.IsDescendantOf(TunePage))
            {
                DismissGuide();
                return;
            }
            hovered = target;
            var text = target.Copy;
            GuideTitle.Text = text.Title;
            GuideBody.Text = text.Body;
            GuideDefault.Text = text.Default.Length == 0 ? "" : "默认 " + text.Default;
            GuideSteps.Visibility = text.Numeric ? Visibility.Visible : Visibility.Collapsed;
            GuideUp.Text = text.Up;
            GuideDown.Text = text.Down;
            GuideContext.Text = text.Context;
            GuideExample.Text = text.Example;
            GuideLayer.Visibility = Visibility.Visible;
            GuideCard.Width = OnParameterSide(target.Owner) ? Math.Min(540, Math.Max(328, TuneTabs.ActualWidth + 24)) : 376;
            GuideCard.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            PositionGuide(target.Owner, GuideCard.DesiredSize);
        }

        bool OnParameterSide(FrameworkElement owner) =>
            owner.IsDescendantOf(TuneFields) || owner.IsDescendantOf(TuneTabs) || owner == TuneContext;

        void PositionGuide(FrameworkElement owner, Size card)
        {
            var anchor = owner.TransformToAncestor(TunePage).TransformBounds(new Rect(owner.RenderSize));
            double pageW = TunePage.ActualWidth, pageH = TunePage.ActualHeight;
            double width = card.Width, height = card.Height;
            const int edge = 6, gap = 9;
            // Prefer below or above the control so the live graph stays visible.
            bool left = OnParameterSide(owner);
            double x = left ? TuneTabs.TranslatePoint(new Point(TuneTabs.ActualWidth / 2, 0), TunePage).X - width / 2 : anchor.Left + (anchor.Width - width) / 2;
            double y = anchor.Bottom + gap;
            double above = anchor.Top - gap - height;
            double footer = TuneScroll.TranslatePoint(new Point(0, TuneScroll.ActualHeight), TunePage).Y;
            if (y + height > pageH - edge || left && y + height > footer && above >= edge)
            {
                y = above;
                if (y < edge)
                {
                    x = anchor.Right + gap + width <= pageW - edge ? anchor.Right + gap : anchor.Left - gap - width;
                    y = anchor.Top + (anchor.Height - height) / 2;
                }
            }
            Canvas.SetLeft(GuideCard, Math.Round(Math.Max(edge, Math.Min(pageW - width - edge, x))));
            Canvas.SetTop(GuideCard, Math.Round(Math.Max(edge, Math.Min(pageH - height - edge, y))));
        }
    }
}
