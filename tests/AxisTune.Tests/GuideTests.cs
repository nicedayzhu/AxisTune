using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AxisTune.Core;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        sealed class GuideBackend : IBackend
        {
            public Snapshot State;
            public Snapshot Inspect() => State;
            public bool CanRestoreAtLogin(string id, string hash) => false;
            public Receipt Apply(string id, string hash, double angle) => throw new InvalidOperationException();
            public Receipt Undo(Receipt receipt, string hash) => throw new InvalidOperationException();
        }
        static void GuideLogic()
        {
            var t = new Tuning();
            var names = new HashSet<string>();
            foreach (TuneTopic key in Enum.GetValues(typeof(TuneTopic)))
            {
                if (key == TuneTopic.Connection)
                    continue;
                var h = TuneGuide.Describe(key, t);
                if (h.Title.Length == 0 || h.Example.Length < 6 || h.Body.Length < 8 || !h.Spoken.Contains(h.Example))
                    throw new InvalidOperationException("Empty help " + key);
                if (!h.Numeric)
                    continue;
                if (key != TuneTopic.Table)
                {
                    if (h.Default.Length == 0 || !names.Add(h.Title))
                        throw new InvalidOperationException("Missing default " + key);
                }
                if (h.Down.Length < 5 || h.Up.Length < 5 || h.Context != "CS2")
                    throw new InvalidOperationException("Missing step or example " + key);
            }
            Expect(names.Count == 34, "All 34 numeric fields have defaults, larger/smaller effects and a CS2 example");
            var kinds = Enum.GetValues(typeof(CurveKind)).Cast<CurveKind>();
            Expect(kinds.All(k => TuneGuide.Describe(TuneTopic.Curve, t, false, (int)k).Context == "CS2"), "Eight curve choices have player guidance");
            t.X.Kind = CurveKind.Natural;
            t.X.Gain = false;
            t.X.Decay = .1;
            t.X.Threshold = 5;
            t.X.Limit = 1.2;
            using var sampler = new ResponseSampler();
            var natural = sampler.Sample(t, 50);
            Expect(Near(natural.X[24], 1) && Near(natural.X[120], 1.16, .0001), "CS2 natural example, 5 to 25 counts per ms");
            t = new Tuning { Yx = .9 };
            var ratios = sampler.Sample(t, 50);
            Expect(Near(ratios.X[120], 1) && Near(ratios.Y[120], .9), "CS2 Y/X 0.9 example leaves horizontal motion alone");
            t.Dpi = 800;
            Expect(TuneGuide.Describe(TuneTopic.Multiplier, t).Body.Contains("1.25") && Near(sampler.Sample(t, 50).X[120], 1.25), "DPI-adjusted readout verified with vendor response");
            t.Hz = 1000;
            Expect(TuneGuide.Describe(TuneTopic.MinMs, t).Body.Contains("1 ms"), "Polling interval override explained");
            t.Separate = true;
            t.Y.Kind = CurveKind.Jump;
            t.X.Kind = CurveKind.Synchronous;
            Expect(TuneGuide.Describe(TuneTopic.Smooth, t, true).Body != TuneGuide.Describe(TuneTopic.Smooth, t, false).Body, "Smoothing help follows selected curve on each axis");
            var program = typeof(MainWindow).Assembly;
            string version = program.GetName().Version.ToString(3);
            Expect(FileVersionInfo.GetVersionInfo(program.Location).ProductVersion == version, "Executable uses a three-part release version");
            t = new Tuning();
            t.X.Kind = CurveKind.Classic;
            t.X.Rate = .01;
            t.X.CapY = .8;
            var slow = sampler.Sample(t, 50);
            t.X.Rate = .02;
            Expect(slow.X[12] < 1 && sampler.Sample(t, 50).X[12] < slow.X[12] && TuneGuide.Describe(TuneTopic.Rate, t).Body.Contains("减速"), "Acceleration advice accounts for a sub-1 output cap");
            t = new Tuning();
            t.X.Kind = CurveKind.Power;
            t.X.Cap = LimitKind.Both;
            t.X.Gain = false;
            var original = sampler.Sample(t, 50);
            t.X.OutputOffset = .9;
            var ignored = sampler.Sample(t, 50);
            Expect(TuneGuide.Describe(TuneTopic.OutputOffset, t).Body.Contains("忽略") && original.X.SequenceEqual(ignored.X), "Power sensitivity ignores the offset when both caps are selected");
            t = new Tuning();
            t.X.Kind = CurveKind.Table;
            t.X.Gain = true;
            t.X.Points = "2,2;10,12";
            var table = sampler.Sample(t, 50);
            Expect(Near(table.X[48], 1.2) && TuneGuide.Describe(TuneTopic.Table, t).Example.Contains("10,12"), "Table velocity example reproduced with vendor library");
        }

        static IEnumerable<T> Elements<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T item)
                yield return item;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Elements<T>(VisualTreeHelper.GetChild(root, i)))
                    yield return child;
        }
        static void GuideKey(UIElement target, Key key)
        {
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                Source = target
            });
            window.UpdateLayout();
        }
        static bool HelpUp => Get<Canvas>("GuideLayer").IsVisible;
        static Rect HelpBounds(FrameworkElement e) => e.TransformToAncestor(Get<Grid>("TunePage")).TransformBounds(new Rect(e.RenderSize));
        static Point HitAt(FrameworkElement e, double fx = .5)
        {
            var r = HelpBounds(e);
            return new Point(r.Left + r.Width * fx, r.Top + r.Height / 2);
        }
        static void CheckTipGeometry(FrameworkElement control)
        {
            var page = Get<Grid>("TunePage");
            var tip = Get<Grid>("GuideCard");
            var rect = HelpBounds(tip);
            if (!HelpUp || rect.Height < 62 || !new Rect(page.RenderSize).Contains(rect) || rect.IntersectsWith(HelpBounds(control)))
                throw new InvalidOperationException("Invalid card position for " + Get<TextBlock>("GuideTitle").Text + " card " + rect + " control " + HelpBounds(control));
            foreach (var text in Elements<TextBlock>(tip).Where(e => e.IsVisible && e.Text.Length > 0))
                if (!rect.Contains(HelpBounds(text)))
                    throw new InvalidOperationException("Clipped help text " + text.Text);
        }
        static TextBox FieldNamed(string name) => Descendant<TextBox>(Get<StackPanel>("TuneFields"), b => AutomationProperties.GetName(b) == name) ?? throw new InvalidOperationException("Field not found " + name);
        static void HoverTest(FrameworkElement target, string title, string shot = null)
        {
            // ScrollToTop after a tab change is queued. Let WPF finish that layout
            // before sending the one synthetic pointer move at the final coordinates.
            window.UpdateLayout();
            Pump(50);
            window.UpdateLayout();
            window.TrackHelp(HitAt(target));
            var time = Stopwatch.StartNew();
            while ((!HelpUp || !Get<TextBlock>("GuideTitle").Text.Contains(title)) && time.ElapsedMilliseconds < 1800)
                Pump(15);
            Pump(36);
            string actual = Get<TextBlock>("GuideTitle").Text;
            Expect(HelpUp && actual.Contains(title), "Hover " + title + " (" + actual + ")");
            CheckTipGeometry(target);
            if (shot != null)
                Render(shot);
        }

        static void GuideUi()
        {
            var path = Path.Combine(root, "guide");
            NewWindow(new Offline(), path, new Preferences(), true);
            Click("AdvancedButton");
            var page = Get<Grid>("TunePage");
            var fields = Get<StackPanel>("TuneFields");
            var scroll = Get<ScrollViewer>("TuneScroll");
            var tab = Get<RadioButton>("TabCurves");
            var title = Get<TextBlock>("GuideTitle");
            var area = Get<Border>("ApplyArea");
            var status = Get<Button>("TuneContext");
            Expect(Get<TextBlock>("TuneReason").Text.Contains("未安装驱动") && !HelpUp, "No-driver reason visible without permanent parameter prose");
            Render("tune-offline");
            window.TrackHelp(HitAt(status));
            Pump(45);
            Expect(!HelpUp, "Pointer transit does not flash a card");
            HoverTest(status, "未安装驱动", "26-reason");
            Expect(Get<TextBlock>("GuideBody").Text.Contains("网络"), "Offline status is unrelated to connectivity");
            GuideKey(status, Key.Escape);
            Expect(!HelpUp && page.IsVisible, "Escape dismisses the card before leaving the page");
            HoverTest(area, "为什么不能应用");
            window.TrackHelp(new Point(1, 1));
            Expect(!HelpUp, "Moving away clears the hint");
            Click("TuneContext");
            Expect(HelpUp, "Status click opens description without waiting");
            GuideKey(status, Key.Escape);
            window.TrackHelp(HitAt(tab));
            window.TrackHelp(new Point(1, 1));
            Pump(440);
            Expect(!HelpUp, "Leaving during the delay cancels a pending hint");
            var natural = Descendant<RadioButton>(fields, b => (string)b.Content == "自然");
            HoverTest(natural, "自然", "27-style");
            PickOption("自然");
            PickOption("灵敏度");
            TypeNumber("起始速度", "5");
            TypeNumber("渐近倍率", "1.2");
            Render("tune-natural");
            var rate = FieldNamed("衰减率");
            HoverTest(rate, "衰减率", "28-decay");
            var purpose = Get<TextBlock>("GuideBody").Text;
            var label = Descendant<TextBlock>(fields, b => b.Text == "衰减率");
            window.TrackHelp(HitAt(label, .1));
            Expect(HelpUp && Get<TextBlock>("GuideBody").Text == purpose, "Moving between number and label keeps the same card");
            var units = Descendant<TextBlock>(fields, b => b.Text == "c/ms");
            HoverTest(units, "起始速度");
            window.TrackHelp(new Point(1, 1));
            GuideKey(rate, Key.F1);
            Expect(HelpUp && title.Text == "衰减率", "F1 explains a keyboard-focused input");
            GuideKey(rate, Key.Escape);
            Expect(!HelpUp && rate.Text == "0.1", "Help dismissal does not alter a number");
            Click("TuneReset");
            SelectOption(Get<RadioButton>("TabSensitivity"));
            TypeNumber("纵横比   Y / X", "0.9");
            Render("tune-ratios");
            var ratio = FieldNamed("纵横比   Y / X");
            HoverTest(ratio, "纵横比", "29-ratio");
            Expect(Get<TextBlock>("GuideExample").Text.Contains("10%") && Get<CurvePlot>("ResponseChart").Split, "Advice matches selected vertical example");
            window.TrackHelp(HitAt(Get<CurvePlot>("ResponseChart")));
            Expect(!HelpUp, "Plot shows live coordinates without an overlay");
            TypeNumber("纵横比   Y / X", "-");
            HoverTest(Get<Border>("SaveArea"), "暂时无法保存");
            Expect(!Get<Button>("TuneSave").IsEnabled && Get<TextBlock>("GuideBody").Text.Contains("数值"), "Disabled save explains incomplete input");
            TypeNumber("纵横比   Y / X", "0.9");
            Expect(Get<Button>("TuneSave").IsEnabled && Get<TextBlock>("GuideTitle").Text == "保存调校方案", "Tip refreshes when validation recovers");
            GuideKey(ratio, Key.Escape);
            Click("ThemeButton");
            var snap = FieldNamed("角度吸附");
            HoverTest(snap, "角度吸附", "30-snap-dark");
            GuideKey(snap, Key.Escape);
            Click("ThemeButton");
            Click("TuneReset");
            SelectOption(Get<RadioButton>("TabDirection"));
            Render("tune-direction");
            SelectOption(Get<RadioButton>("TabDevice"));
            Render("tune-device");
            TypeNumber("回报率", "1000");
            HoverTest(FieldNamed("最短间隔"), "最短间隔", "31-interval");
            Expect(Get<TextBlock>("GuideBody").Text.Contains("1 ms"), "On-screen help refreshes after a rate change");
            GuideKey(page, Key.Escape);
            TypeNumber("设备 DPI", "800");
            SelectOption(Get<RadioButton>("TabSensitivity"));
            var mult = FieldNamed("灵敏度倍率");
            HoverTest(mult, "灵敏度倍率");
            Expect(Get<TextBlock>("GuideBody").Text.Contains("1.25"), "DPI-dependent tooltip");
            GuideKey(mult, Key.Escape);
            Click("TuneContext");
            Click("TuneLibraryButton");
            Expect(!HelpUp && Get<Border>("Overlay").IsVisible, "Preset dialog clears a visible help card");
            Click("ClosePane");
            window.Width = 770;
            window.Height = 524;
            Pump(100);
            Click("TuneReset");
            SelectOption(tab);
            PickOption("查找表");
            HoverTest(FieldNamed("查找表数据"), "查找表", "32-compact-table");
            PickOption("输出速度");
            Expect(!HelpUp, "Rebuilding fields clears the tooltip");
            Expect(AutomationProperties.GetHelpText(FieldNamed("查找表数据")).Contains("10,12"), "Velocity table uses appropriate units");
            var numeric = new HashSet<string>();
            var modes = new HashSet<string>();
            int rendered = 0;
            void Sweep()
            {
                window.UpdateLayout();
                foreach (var control in Elements<FrameworkElement>(fields).Where(c => c is TextBox || c is RadioButton).ToArray())
                {
                    string label = AutomationProperties.GetName(control);
                    string hint = AutomationProperties.GetHelpText(control);
                    if (!hint.Contains("CS2") || hint.Length < 26)
                        throw new InvalidOperationException("No accessible help for " + label);
                    control.BringIntoView();
                    window.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    GuideKey(control, Key.F1);
                    if (!HelpUp)
                        throw new InvalidOperationException("No visual help for " + label);
                    CheckTipGeometry(control);
                    if (control is TextBox)
                    {
                        if (!hint.Contains("调大") || !hint.Contains("调小"))
                            throw new InvalidOperationException("Missing effects for " + label);
                        numeric.Add(label);
                    }
                    else
                        modes.Add(label);
                    GuideKey(control, Key.Escape);
                    rendered++;
                }
            }
            Sweep();
            PickOption("分开 X / Y");
            PickOption("垂直 Y");
            foreach (var curve in new[] { "线性", "经典", "自然", "同步", "幂函数", "跳变", "查找表" })
            {
                PickOption(curve);
                if (curve == "经典")
                    Expect(AutomationProperties.GetHelpText(FieldNamed("经典指数")).Contains("默认 " + FieldNamed("经典指数").Text + "。"), "Classic default matches the value selected by the UI");
                if (curve == "经典" || curve == "幂函数")
                    PickOption("输出");
                Sweep();
                if (curve == "经典" || curve == "幂函数")
                {
                    PickOption("双限");
                    Sweep();
                }
            }
            PickOption("整体");
            SelectOption(Get<RadioButton>("TabSensitivity"));
            Sweep();
            SelectOption(Get<RadioButton>("TabDirection"));
            Sweep();
            SelectOption(Get<RadioButton>("TabDevice"));
            Sweep();
            Expect(numeric.Count == 35 && modes.Count >= 23, "Keyboard and screen-reader coverage for 34 numbers, LUT and choices");
            Console.WriteLine("Measured " + rendered + " accessible cards in the compact layout.");
            SelectOption(tab);
            PickOption("分开 X / Y");
            PickOption("水平 X");
            PickOption("经典");
            PickOption("双限");
            scroll.ScrollToEnd();
            Pump(65);
            var cap = FieldNamed("输出上限");
            HoverTest(cap, "输出上限", "33-compact-cap");
            scroll.ScrollToTop();
            Pump(45);
            Expect(!HelpUp, "Scrolling removes a hint anchored to a previous screen position");
            window.Width = 1492;
            window.Height = 1010;
            Pump(65);
            var speed = FieldNamed("起始速度");
            HoverTest(speed, "起始速度");
            Expect(HelpBounds(Get<Grid>("GuideCard")).Right < HelpBounds(Get<CurvePlot>("ResponseChart")).Left, "Wide layout retains the response chart");
            window.Width = 1088;
            window.Height = 724;
            Pump(65);
            Expect(!HelpUp, "Resizing dismisses a stale position");
            window.TrackHelp(HitAt(tab));
            Click("TuneBack");
            Pump(430);
            Expect(!HelpUp && !page.IsVisible, "No delayed guide on the angle page");
            Click("SettingsButton");
            Expect(Elements<TextBlock>(Get<StackPanel>("Body")).Any(b => b.Text.Contains("AxisTune " + typeof(MainWindow).Assembly.GetName().Version.ToString(3)) && !b.Text.Contains("RC")), "Version label in settings");
            Click("ClosePane");
            window.Close();

            void Scenario(Snapshot state, string expected, string name)
            {
                NewWindow(new GuideBackend { State = state }, Path.Combine(root, name), new Preferences());
                Click("AdvancedButton");
                Click("TuneContext");
                Expect(Get<TextBlock>("TuneReason").Text.Contains(expected) && HelpUp && Get<TextBlock>("GuideTitle").Text == expected && !Get<Button>("TuneApply").IsEnabled, "Offline explanation " + name);
                if (name == "select")
                    Render("34-select-first");
                window.Close();
            }
            Scenario(new Snapshot { State = DriverState.Missing }, "未安装驱动", "missing");
            Scenario(new Snapshot { State = DriverState.Restart }, "驱动未就绪", "restart");
            Scenario(new Snapshot { State = DriverState.Removing }, "卸载待重启", "removing");
            Scenario(new Snapshot { State = DriverState.Incomplete }, "驱动状态异常", "incomplete");
            Scenario(new Snapshot { State = DriverState.Incompatible }, "驱动版本不符", "incompatible");
            Scenario(new Snapshot { State = DriverState.Unavailable }, "无法读取驱动", "unavailable");
            Scenario(new Snapshot { State = DriverState.Ready }, "未检测到鼠标", "no-mouse");
            Scenario(new Snapshot { State = DriverState.Ready, Targets = new MemoryTransport().Enumerate() }, "尚未选择鼠标", "select");
            var mem = new MemoryTransport();
            var root2 = Path.Combine(root, "guide-connected");
            NewWindow(new DriverBackend(mem, new Journal(root2)), root2, new Preferences { LastDevice = MemoryTransport.A }, true);
            Click("AdvancedButton");
            Click("TuneContext");
            Expect(Get<TextBlock>("GuideTitle").Text == "只读体验" && !Get<TextBlock>("TuneTarget").Text.Contains("离线") && mem.Writes == 0, "Connected read-only mode distinguished from offline");
            window.Close();

            var realMode = Path.Combine(root, "guide-normal");
            NewWindow(new DriverBackend(mem, new Journal(realMode)), realMode, new Preferences { LastDevice = MemoryTransport.A });
            Click("AdvancedButton");
            HoverTest(Get<Border>("ApplyArea"), "当前参数已生效");
            GuideKey(Get<Grid>("TunePage"), Key.Escape);
            PickOption("自然");
            Expect(Get<Button>("TuneApply").IsEnabled, "Connected draft enables apply");
            Click("TuneContext");
            typeof(MainWindow).GetMethod("DeviceChanged", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, null);
            Expect(Get<TextBlock>("TuneReason").Text.Contains("设备已变化") && Get<TextBlock>("GuideTitle").Text == "设备已变化" && !Get<Button>("TuneApply").IsEnabled && mem.Writes == 0, "Hot-plug refreshes the open explanation and blocks writes");
            window.Close();
        }
        static void OnlyGuides()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            GuideUi();
            app.Shutdown();
        }
    }
}
