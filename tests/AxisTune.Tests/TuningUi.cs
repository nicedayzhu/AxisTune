using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Reflection;
using AxisTune.Core;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        static void SelectOption(RadioButton radio)
        {
            if (radio == null || !radio.IsEnabled)
                throw new InvalidOperationException("Radio option unavailable");
            radio.IsChecked = true;
            radio.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
            Pump(30);
        }
        static void PickOption(string option)
        {
            var control = Descendant<RadioButton>(Get<StackPanel>("TuneFields"), b => (string)b.Content == option);
            if (control == null)
                throw new InvalidOperationException("Missing option: " + option);
            SelectOption(control);
        }
        static void TypeNumber(string label, string value)
        {
            var box = Descendant<TextBox>(Get<StackPanel>("TuneFields"), c => AutomationProperties.GetName(c) == label)
                ?? throw new InvalidOperationException("Missing input: " + label);
            box.Text = value;
            Pump(90);
        }
        static void TuneUi()
        {
            var folder = Path.Combine(root, "ui-response");
            var io = new MemoryTransport();
            var service = new DriverBackend(io, new Journal(folder));
            NewWindow(service, folder, new Preferences { LastDevice = MemoryTransport.A });
            Expect(Get<RadioButton>("Continuous").IsChecked == true, "Continuous mode by default");
            Click("MeasureButton");
            Pump(90);
            var chart = Get<Plot>("Chart");
            Expect(chart.Running && !Get<Button>("AdvancedButton").IsEnabled, "Recording locks advanced navigation");
            for (int j = 0; j < 7; j++)
            {
                int sign = j % 2 == 0 ? 1 : -1;
                for (int i = 0; i < 144; i++)
                    window.Motion((IntPtr)12, 8 * sign, sign);
            }
            for (int j = 0; j < 55; j++)
            {
                window.Motion((IntPtr)12, -18, j % 3 == 0 ? -3 : -2);
                Pump(4);
            }
            Render("14-live");
            Expect(chart.Running && chart.Data.Total >= 6 && chart.Trail.Count > 8, "Continuous capture stays live after six strokes");
            var mouseDown = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = Mouse.PreviewMouseDownEvent, Source = window };
            window.RaiseEvent(mouseDown);
            Pump(25);
            Expect(!chart.Running && Get<TextBlock>("MeasureLabel").Text == "继续测量", "Right button pauses measurement");
            int valid = chart.Data.Total;
            Click("MeasureButton");
            Pump(120);
            for (int i = 0; i < 120; i++)
                window.Motion((IntPtr)12, 8, 1);
            window.Stop(true);
            Expect(chart.Data.Total == valid + 1, "Resuming preserves valid strokes");
            SelectOption(Get<RadioButton>("Quick"));
            DragSequence();
            Expect(chart.Data.Done && chart.Data.Total == 6 && !chart.Data.Continuous, "Quick capture finishes on stability");
            Click("Adopt");
            double previous = Get<Slider>("Range").Value;
            Click("AdvancedButton");
            Expect(Get<Grid>("TunePage").IsVisible && !Get<Grid>("Main").IsVisible, "Secondary tuning page");
            Render("15-default");
            PickOption("自然");
            Expect(Get<Button>("TuneApply").IsEnabled, "Curve choice enables explicit apply");
            TypeNumber("衰减率", "0.15");
            TypeNumber("起始速度", "2");
            TypeNumber("渐近倍率", "1.85");
            Render("16-natural");
            TypeNumber("衰减率", "-");
            Expect(!Get<Button>("TuneApply").IsEnabled && !Get<Button>("TuneSave").IsEnabled, "Incomplete input blocks saving and apply");
            SelectOption(Get<RadioButton>("TabDevice"));
            Expect(Get<RadioButton>("TabCurves").IsChecked == true, "Incomplete numeric input survives navigation");
            TypeNumber("衰减率", "0,13");
            PickOption("分开 X / Y");
            PickOption("垂直 Y");
            PickOption("线性");
            TypeNumber("加速度", "0.018");
            Expect(Get<CurvePlot>("ResponseChart").Split, "Split preview uses two traces");
            Click("ThemeButton");
            Render("17-split");
            Click("ThemeButton");
            SelectOption(Get<RadioButton>("ShowVelocity"));
            Click("FlipAxis");
            Click("ChartExtent");
            SelectOption(Get<RadioButton>("ShowGain"));
            Render("18-gain");
            SelectOption(Get<RadioButton>("ShowSensitivity"));
            SelectOption(Get<RadioButton>("TabSensitivity"));
            TypeNumber("纵横比   Y / X", "0.92");
            TypeNumber("角度吸附", "4");
            Render("19-ratios");
            SelectOption(Get<RadioButton>("TabDirection"));
            TypeNumber("输入平滑", "2.5");
            Render("20-smoothing");
            SelectOption(Get<RadioButton>("TabDevice"));
            TypeNumber("设备 DPI", "800");
            TypeNumber("回报率", "1000");
            PickOption("固定");
            Render("21-device");
            Click("TuneSave");
            PanelAction("保存调校");
            Expect(TuneLibrary.Load(folder).Items.Count == 1 && io.Writes == 0, "Saving only updates local tuning library");
            Click("TuneReset");
            Expect(!Get<Button>("TuneApply").IsEnabled, "Reset equals neutral driver settings");
            Click("TuneLibraryButton");
            PanelAction("载入预览");
            Click("TuneApply");
            Render("22-confirm");
            PanelAction("取消");
            Expect(io.Writes == 0 && Get<Grid>("TunePage").IsVisible, "Cancel leaves draft and driver intact");
            Click("TuneApply");
            PanelAction("确认调校");
            Ready();
            var actual = service.Inspect().Find(MemoryTransport.A);
            Expect(io.Writes == 1 && actual.Tune.Separate && actual.Tune.Hz == 1000 && actual.Tune.FixedInterval && Near(actual.Tune.InputMs, 2.5) && Near(actual.Tune.X.Decay, .13), "Apply full tuning through UI and verify readback");
            Expect(Near(Get<Slider>("Range").Value, previous) && Near(actual.Angle, 0), "Tuning preserves measured preview and live angle separately");
            Click("UndoButton");
            PanelAction("撤销调校");
            Ready();
            Expect(io.Writes == 2 && io.Data.devices.Count == 0, "Undo full tuning from home");
            Click("AdvancedButton");
            PickOption("查找表");
            TypeNumber("查找表数据", "1,1; 2,1.1; 20,1.8");
            window.Width = 770;
            window.Height = 524;
            Pump(100);
            Render("23-compact");
            var changed = typeof(MainWindow).GetMethod("DeviceChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            changed.Invoke(window, null);
            Expect(!Get<Button>("TuneApply").IsEnabled && Get<Button>("TuneSave").IsEnabled, "Device-change interlock on tuning page");
            window.Close();

            var isolated = Path.Combine(root, "preview");
            NewWindow(service, isolated, new Preferences { LastDevice = MemoryTransport.A }, true);
            Expect(Get<Button>("Apply").Content as string == "复制预览角度" && Get<TextBlock>("Caption").Text.Contains("只读体验"), "Preview mode replaces apply with local copy");
            Click("Apply");
            Expect(io.Writes == 2, "Preview copy cannot invoke backend");
            Render("25-preview");
            Click("DriverButton");
            Expect(Descendant<Button>(Get<StackPanel>("Body"), x => x.Content as string == "安装驱动") == null, "No setup action in read-only mode");
            Click("ClosePane");
            Click("AdvancedButton");
            PickOption("自然");
            Expect(Get<Button>("TuneSave").IsEnabled && !Get<Button>("TuneApply").IsEnabled && io.Writes == 2, "Preview can save a custom curve but cannot write");
            window.Close();

            var multi = Path.Combine(root, "input-bindings");
            NewWindow(new Offline(), multi, new Preferences { LastDevice = MemoryTransport.B });
            Click("MeasureButton");
            Pump(90);
            for (int i = 0; i < 80; i++)
                window.Motion((IntPtr)13, 9, 1);
            window.Stop(true);
            Click("MeasureButton");
            Pump(90);
            for (int i = 0; i < 80; i++)
                window.Motion((IntPtr)14, -9, -1);
            var boundChart = Get<Plot>("Chart");
            Expect(boundChart.Data.Packets == 80, "Resume rejects a different input handle even under the same hardware ID");
            for (int i = 0; i < 80; i++)
                window.Motion((IntPtr)13, -9, -1);
            Expect(boundChart.Data.Packets == 160, "Resume retains the first device handle");
            window.Stop(true);
            Click("Clear");
            Click("MeasureButton");
            Pump(90);
            window.Motion((IntPtr)14, 9, 1);
            Expect(boundChart.Data.Packets == 1, "Clear permits another input handle");
            window.Stop(false);
            window.Close();

            var cold = Path.Combine(root, "no-driver");
            NewWindow(new Offline(), cold, new Preferences());
            Click("AdvancedButton");
            PickOption("同步");
            Expect(Get<Button>("TuneSave").IsEnabled && !Get<Button>("TuneApply").IsEnabled, "Offline native curve preview needs no driver");
            Render("24-offline");
            Click("TuneBack");
            Click("AdvancedButton");
            Expect(Descendant<RadioButton>(Get<StackPanel>("TuneFields"), b => (string)b.Content == "同步").IsChecked == true, "Reopen keeps the uncommitted draft");
            window.Close();
        }
    }
}
