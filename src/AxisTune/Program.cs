using AxisTune.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Input;

namespace AxisTune
{
    internal static class Program
    {
        internal static readonly string ProductName = "AxisTune " + typeof(Program).Assembly.GetName().Version.ToString(3);

        internal static bool PreviewRequested(string[] args, bool shift) =>
            args.Length == 0 ? shift : args.Length == 1 && args[0] == "--preview";

        internal static ProcessStartInfo PreviewStart()
        {
            var exe = Assembly.GetEntryAssembly().Location;
            return new ProcessStartInfo(exe, "--preview")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)
            };
        }

        [STAThread]
        public static int Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            bool restore = args.Length == 1 && args[0] == "--restore";
            bool preview = PreviewRequested(args, args.Length == 0 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            if (args.Length != 0 && !restore && !preview)
                return 2;
            using var mutex = new Mutex(true, preview ? @"Local\AxisTune.Preview.v1" : @"Local\AxisTune.Desktop.v1", out bool first);
            if (!first)
            {
                if (!restore)
                    MessageBox.Show("AxisTune 已经在运行。请切换到已打开的窗口。", "AxisTune", MessageBoxButton.OK, MessageBoxImage.Information);
                return 0;
            }
            try
            {
                var root = preview ? Path.Combine(Disk.DefaultRoot, "Preview") : Disk.DefaultRoot;
                var prefs = Preferences.Load(root);
                var journal = new Journal(root);
                if (restore && (!prefs.RestoreEnabled || !Login.IsRegistered()))
                    return 0;
                Components.Initialize(Disk.DefaultRoot);
                if (restore)
                {
                    int result = Restore(prefs, journal);
                    string message = result switch
                    {
                        0 => "已恢复",
                        1 => "目标鼠标或驱动未就绪",
                        2 => "已有其他配置，跳过恢复",
                        _ => "恢复失败，请在程序内检查"
                    };
                    Disk.Atomic(Path.Combine(root, "last-login.txt"), System.Text.Encoding.UTF8.GetBytes(DateTime.Now.ToString("s") + "  " + message));
                    return result;
                }
                var app = new Application();
                var updates = preview ? null : new UpdateChecker(root);
                return app.Run(new MainWindow(root, prefs, journal, preview: preview, updateChecker: updates));
            }
            catch (Exception e)
            {
                if (!restore)
                    MessageBox.Show("AxisTune 启动失败。请检查程序文件和本地数据目录的访问权限。\n\n" + e.GetBaseException().Message, "AxisTune", MessageBoxButton.OK, MessageBoxImage.Error);
                return 4;
            }
        }

        static int Restore(Preferences prefs, Journal history)
        {
            Assets.Libraries(Components.LibraryRoot);
            var backend = Assets.Open(history);
            for (int i = 0; i < 5; i++)
            {
                if (i > 0)
                    Thread.Sleep(2300);
                var s = backend.Inspect();
                var t = s.Find(prefs.RestoreId);
                if (!s.Ready || t == null)
                    continue;
                if (t.Disabled)
                    return 2;
                if (Math.Abs(t.Angle - prefs.RestoreAngle) < 1e-7)
                    return 0;
                if (!backend.CanRestoreAtLogin(t.Id, s.Fingerprint))
                    return 2;
                backend.Apply(t.Id, s.Fingerprint, prefs.RestoreAngle);
                return 0;
            }
            return 1;
        }
    }
}
