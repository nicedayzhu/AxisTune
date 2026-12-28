using System;
using AxisTune.Core;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AxisTune.Tests
{
    internal sealed class MemoryTransport : ITransport
    {
        public Installation InstallationState { get; set; } = Installation.Installed;
        public DriverConfig Data = DriverConfig.GetDefault();
        public const string A = @"HID\AXT_TEST_A";
        public const string B = @"HID\AXT_TEST_B";
        public bool Connected = true, IgnoreWrite, FailWrite;
        public int Writes, Reads;
        public Action<int> BeforeRead;
        public Action AfterWrite;
        public Version Check() => new Version(1, 7, 0, 0);
        public List<Target> Enumerate() => Connected ?
           new List<Target>{
               new Target{Id=A,Name="测试鼠标 A",Handles=new[]{(IntPtr)12}},
               new Target{Id=B,Name="测试鼠标 B",Handles=new[]{(IntPtr)13,(IntPtr)14}}
           } : new List<Target>();
        public static DriverConfig Clone(DriverConfig d)
        {
            var value = DriverConfig.Convert(d.ToJSON());
            if (value.Item2 != null)
                throw new InvalidOperationException(value.Item2);
            return value.Item1;
        }
        public DriverConfig Read()
        {
            BeforeRead?.Invoke(++Reads);
            return Clone(Data);
        }
        public void Write(DriverConfig data)
        {
            Writes++;
            if (FailWrite)
                throw new IOException("Test write refused");
            if (!IgnoreWrite)
                Data = Clone(data);
            AfterWrite?.Invoke();
        }
    }
    internal sealed class Offline : IBackend
    {
        public Snapshot Inspect() => new Snapshot { State = DriverState.Missing, Targets = new MemoryTransport().Enumerate() };
        public bool CanRestoreAtLogin(string id, string s) => false;
        public Receipt Apply(string id, string f, double angle) => throw new NotSupportedException();
        public Receipt Undo(Receipt r, string s) => throw new NotSupportedException();
    }

    internal static partial class Program
    {
        static int count;
        static string export, root;
        static void Expect(bool test, string name)
        {
            if (!test)
                throw new InvalidOperationException("FAILED: " + name);
            Console.WriteLine("PASS " + name);
            count++;
        }
        static void Reject(Action fn, string name)
        {
            try
            {
                fn();
            }
            catch (Exception) { Expect(true, name); return; }
            throw new InvalidOperationException("Unexpected success: " + name);
        }
        static bool Near(double a, double b, double eps = .00001) => Math.Abs(a - b) <= eps;
        static MainWindow window;
        static T Get<T>(string name) where T : FrameworkElement => (T)window.FindName(name);
        static void Click(Button b)
        {
            if (!b.IsEnabled)
                throw new InvalidOperationException("Button disabled: " + b.Name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(25);
        }
        static void Click(string name) => Click(Get<Button>(name));
        static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(4);
            }
        }
        static void Ready()
        {
            var sw = Stopwatch.StartNew();
            while (!Get<Button>("Refresh").IsEnabled && sw.ElapsedMilliseconds < 3500)
                Pump(20);
            Pump(40);
        }
        static void Render(string name)
        {
            Pump(60);
            var panel = Get<Border>("Frame");
            panel.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)panel.ActualWidth, (int)panel.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(panel);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(export, name + ".png"));
            png.Save(file);
            Console.WriteLine("Rendered " + name + " " + bitmap.PixelWidth + "x" + bitmap.PixelHeight);
        }
        static T Descendant<T>(DependencyObject root, Func<T, bool> target) where T : DependencyObject
        {
            if (root is T t && target(t))
                return t;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = Descendant(VisualTreeHelper.GetChild(root, i), target);
                if (found != null)
                    return found;
            }
            return null;
        }
        static void PanelAction(string caption)
        {
            var b = Descendant<Button>(Get<StackPanel>("Body"), x => x.Content is string raw && raw == caption);
            if (b == null)
                throw new InvalidOperationException("Not found " + caption);
            Click(b);
        }
        static void NewWindow(IBackend backend, string home, Preferences prefs, bool preview = false, UpdateChecker updates = null)
        {
            window = new MainWindow(home, prefs, new Journal(home), backend, preview, updates)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Top = -16000,
                Left = -16000,
                ShowInTaskbar = false,
                ShowActivated = false,
                Opacity = 0,
                Width = 1088,
                Height = 724
            };
            window.Show();
            Ready();
        }
        static void DragSequence()
        {
            Click("MeasureButton");
            Pump(170);
            for (int k = 0; k < 6; k++)
            {
                int sign = k % 2 == 0 ? 1 : -1;
                int y0 = 0;
                for (int j = 1; j <= 180; j++)
                {
                    int y = (int)Math.Round(j * 7 * Math.Tan((7.2 + (k % 3 - 1) * .38) * Math.PI / 180) + Math.Sin(j * .036) * 4);
                    window.Motion((IntPtr)12, sign * 7, sign * (y - y0));
                    y0 = y;
                }
            }
            window.Stop(true);
            Pump(25);
        }
        static void Ui()
        {

            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var main = Path.Combine(root, "ui");
            NewWindow(new Offline(), main, new Preferences());
            Render("01-start");
            Expect(Get<TextBlock>("DriverStatus").Text == "未安装驱动", "UI offline, no setup launched");
            Click("DriverButton");
            Ready();
            Render("02-driver");
            Click("ClosePane");
            Click("Help");
            Render("03-help");
            Click("ClosePane");
            Click("PickDevice");
            Render("04-select");
            Click("ClosePane");
            Click("ThemeButton");
            Render("05-dark-start");
            DragSequence();
            Expect(Get<Button>("Adopt").IsEnabled, "UI accepts stable offline recommendation");
            Click("Adopt");
            Render("06-dark-compare");
            Click("Presets");
            Render("07-save");
            var save = Descendant<Button>(Get<StackPanel>("Body"), b => b.Content is string s && s.StartsWith("保存 "));
            Click(save);
            Expect(Preferences.Load(main).Presets.Count == 1, "UI preset persisted");
            Click("Presets");
            Render("08-presets");
            PanelAction("载入");
            Click("ThemeButton");
            Click("SettingsButton");
            Render("09-settings");
            Click("ClosePane");
            window.Width = 802;
            window.Height = 548;
            Render("10-compact");
            window.Close();
            Pump(20);
            var mem = new MemoryTransport();
            var ui2 = Path.Combine(root, "ui-connected");
            NewWindow(new DriverBackend(mem, new Journal(ui2)), ui2, new Preferences());
            DragSequence();
            Expect(mem.Writes == 0, "Measurement never writes");
            Click("Adopt");
            Render("11-compare");
            Expect(mem.Writes == 0, "Preview never writes");
            Click("Apply");
            Render("12-prompt");
            PanelAction("取消");
            Expect(mem.Writes == 0, "Cancellation never writes");
            Click("Apply");
            PanelAction("确认应用");
            Ready();
            Render("13-applied");
            Console.WriteLine("writes " + mem.Writes + " message " + Get<TextBlock>("Status").Text);
            Expect(mem.Writes == 1 && Get<Button>("UndoButton").IsEnabled, "Readback unlocks UI undo");
            Click("UndoButton");
            PanelAction("撤销应用");
            Ready();
            Expect(mem.Writes == 2 && mem.Data.profiles.Count == 1 && mem.Data.devices.Count == 0, "UI undo restores bindings");
            window.Close();
            MoreUi();
            TuneUi();
            InstallationAndUpdateUi();
            GuideUi();
            application.Shutdown();
        }
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                export = Path.GetFullPath(args.Length > 0 ? args[0] : "test-output");
                root = Path.Combine(export, "state-" + Guid.NewGuid().ToString("N").Substring(0, 9));
                Directory.CreateDirectory(root);
                Components.Initialize(Path.Combine(root, "portable"));
                Assets.Libraries(Components.LibraryRoot);
                if (!args.Contains("--ui-only") && !args.Contains("--guide-only"))
                    ComponentChecks();
                if (!args.Contains("--ui-only"))
                    GuideLogic();
                if (args.Contains("--guide-only"))
                {
                    OnlyGuides();
                    Console.WriteLine("PASSED " + count + " focused guide checks.");
                    return 0;
                }
                if (!args.Contains("--ui-only"))
                    Logic();
                if (!args.Contains("--ui-only"))
                    Advanced();
                if (!args.Contains("--ui-only"))
                    TuneLogic();
                if (!args.Contains("--ui-only"))
                {
                    InstallationChecks();
                    Task.Run(UpdateChecks).GetAwaiter().GetResult();
                }
                if (!args.Contains("--logic-only"))
                    Ui();
                Console.WriteLine("PASSED " + count + " checks. No OS driver writes in this harness.");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
        private static partial void Logic();
    }
}
