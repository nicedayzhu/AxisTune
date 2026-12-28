using AxisTune.Core;
using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using Image = AxisTune.Core.DriverInstallation.Image;
using Service = AxisTune.Core.DriverInstallation.Service;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        static void InstallationChecks()
        {
            var system = DriverInstallation.Registration(@"\SystemRoot\system32\drivers\rawaccel.sys", 1, 3);
            Expect(system == Service.Standard, "Official service uses the native system root");
            Expect(DriverInstallation.Registration(@"%systemroot%\SYSTEM32\drivers\rawaccel.sys", 1, 3) == Service.Standard,
                "Win32 service path recognized");
            Expect(DriverInstallation.Registration(@"D:\another\rawaccel.sys", 1, 3) == Service.Other &&
                DriverInstallation.Registration(@"\SystemRoot\system32\drivers\rawaccel.sys", 16, 3) == Service.Other,
                "An unrelated service is never treated as an orphan");
            var pending = DriverInstallation.Classify(Image.Absent, Image.Ours, false, system, false);
            Expect(pending == Installation.Removing, "Official removal while the interface is still running");
            Expect(DriverInstallation.Classify(Image.Absent, Image.Absent, false, system, true) == Installation.Missing,
                "After restart a stopped orphan registration does not block reinstall");
            Expect(DriverInstallation.Classify(Image.Absent, Image.Absent, false, Service.Absent, false) == Installation.Missing,
                "Fresh system is eligible for installation");
            Expect(DriverInstallation.Classify(Image.Absent, Image.Absent, false, system, false) == Installation.Incomplete,
                "Running service without images is not safe for reinstall");
            Expect(DriverInstallation.Classify(Image.Absent, Image.Absent, true, system, true) == Installation.Incomplete,
                "A dangling mouse filter forbids reinstall");
            Expect(DriverInstallation.Classify(Image.Absent, Image.Other, false, system, true) == Installation.Incomplete,
                "Unknown temp file cannot imply completed removal");
            Expect(DriverInstallation.Classify(Image.Other, Image.Ours, false, system, false) == Installation.Different &&
                DriverInstallation.Classify(Image.Absent, Image.Absent, false, Service.Other, true) == Installation.Different,
                "Foreign image or service is not an uninstall candidate");
            Expect(DriverInstallation.Classify(Image.Ours, Image.Absent, true, system, false) == Installation.Installed,
                "Current installation with registered mouse filter");
            Expect(DriverInstallation.Classify(Image.Ours, Image.Ours, true, system, false) != Installation.Removing,
                "A replaced driver still on disk must not show removal");
            var image = Path.Combine(Assets.DriverRoot, "driver", "rawaccel.sys");
            Expect(DriverInstallation.Identify(image) == Image.Ours, "Real package driver matched read-only");
            string temp = Path.Combine(root, "sample.sys.tmp");
            Expect(DriverInstallation.Identify(temp) == Image.Absent, "Missing file distinguished from hash error");
            File.WriteAllText(temp, "test content");
            Expect(DriverInstallation.Identify(temp) == Image.Other, "Wrong image rejected");
            foreach (Installation s in Enum.GetValues(typeof(Installation)))
            {
                foreach (var uninstall in new[] { true, false })
                {
                    bool allowed = s == (uninstall ? Installation.Installed : Installation.Missing);
                    try
                    {
                        DriverInstallation.Require(s, uninstall);
                        Expect(allowed, "Setup allowed only for confirmed " + s);
                    }
                    catch (InvalidOperationException) when (!allowed)
                    {
                        Expect(true, "Prevented " + (uninstall ? "uninstall " : "install ") + s);
                    }
                }
            }
            var io = new MemoryTransport { InstallationState = pending };
            var backend = new DriverBackend(io, new Journal(Path.Combine(root, "driver-removal")));
            var view = backend.Inspect();
            Expect(!view.Ready && !view.OfflineMeasurement && io.Reads == 0 && view.Status == "卸载待重启" &&
                view.Advice.Contains("无需再次卸载"), "Pending removal takes precedence over responding driver");
            io.InstallationState = Installation.Missing;
            view = backend.Inspect();
            Expect(view.OfflineMeasurement && view.Targets.Count == 2 && view.Status == "未安装驱动", "Offline measurement after final restart");
            io.InstallationState = Installation.Installed;
            var connected = backend.Inspect();
            io.InstallationState = pending;
            Reject(() => backend.Apply(MemoryTransport.A, connected.Fingerprint, 2), "Removal during confirmation stops write");
            Reject(() => backend.CanRestoreAtLogin(MemoryTransport.A, connected.Fingerprint), "Login restore is blocked while uninstalling");
            Expect(io.Writes == 0, "No writes during removal");
        }

        static void InstallationUi()
        {
            var pending = new MemoryTransport { InstallationState = Installation.Installed };
            var path = Path.Combine(root, "pending-ui");
            NewWindow(new DriverBackend(pending, new Journal(path)), path, new Preferences());
            Expect(Get<TextBlock>("DriverStatus").Text == "驱动已连接", "Driver is connected before external uninstall");
            pending.InstallationState = Installation.Removing;
            Click("DriverButton");
            Ready();
            Expect(Get<TextBlock>("DriverStatus").Text == "卸载待重启" && Get<Button>("Apply").Content.ToString() == "驱动管理",
                "Reopening driver management replaces the stale connected label and apply action");
            Render("35-removing");
            var body = Get<StackPanel>("Body");
            Expect(!Elements<Button>(body).Any(x => x.Content as string == "卸载驱动" || x.Content as string == "安装驱动") &&
                Elements<TextBlock>(body).Any(x => x.Text.Contains("重新启动")), "No repeat setup in pending panel");
            PanelAction("知道了");
            pending.InstallationState = Installation.Missing;
            Click("DriverButton");
            Ready();
            Expect(Elements<Button>(body).Any(x => x.Content as string == "安装驱动"), "After restart install is available");
            Click("ClosePane");
            pending.InstallationState = Installation.Incomplete;
            Click("SettingsButton");
            PanelAction("驱动管理");
            Ready();
            Expect(Get<TextBlock>("DriverStatus").Text == "驱动状态异常" &&
                !Elements<Button>(body).Any(x => x.Content as string == "卸载驱动" || x.Content as string == "安装驱动"),
                "The Settings shortcut rechecks ambiguous driver state before showing setup actions");
            Click("ClosePane");
            window.Close();
            Pump(20);
        }
    }
}
