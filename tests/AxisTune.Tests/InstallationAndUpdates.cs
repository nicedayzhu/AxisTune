using AxisTune.Core;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
            var image = Path.Combine(Components.PrepareDriver(Path.Combine(root, "components-test")), "driver", "rawaccel.sys");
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

        static string ReleaseJson(string s)
        {
            using var data = new MemoryStream(Encoding.UTF8.GetBytes(s));
            return UpdateChecker.ReadRelease(data);
        }
        static readonly Version Local = typeof(UpdateChecker).Assembly.GetName().Version;
        static readonly string Next = "v" + new Version(Local.Major, Local.Minor, Local.Build + 1);
        static readonly string Later = "v" + new Version(Local.Major, Local.Minor, Local.Build + 2);

        static async Task UpdateChecks()
        {
            string Json(string name) => "{\"draft\":false,\"prerelease\":false,\"tag_name\":\"" + name +
                "\",\"html_url\":\"https://invalid.example/other\",\"assets\":[{\"name\":\"sample.zip\"}]}";
            Expect(ReleaseJson(Json(Next)) == Next, "Read stable GitHub release");
            Expect(ReleaseJson(Json(Next).Replace("\"draft\":false", "\"draft\":true")) == null &&
                ReleaseJson(Json(Next).Replace("\"prerelease\":false", "\"prerelease\":true")) == null,
                "Drafts and previews are not advertised");
            foreach (var tag in new[] { "", "v1.1", "v1.2.3.0", "v3.0.0-rc.2", "v1.02.3", "v2.0.0/other", "v2.0.0?x", "v2.0.0#x" })
                Expect(ReleaseJson(Json(tag)) == null, "Invalid tag ignored " + tag);
            var folder = Path.Combine(root, "release-state");
            var now = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);
            string answer = "v" + Local.ToString(3);
            int calls = 0;
            var cancel = CancellationToken.None;
            Task<string> Read(CancellationToken c)
            {
                calls++;
                return Task.FromResult(ReleaseJson(Json(answer)));
            }
            var checker = new UpdateChecker(folder, Read);
            await checker.CheckAsync(false, now, cancel);
            Expect(!checker.Available && !checker.ShowNotice && calls == 1, "Same release is silent");
            answer = "v0.9.9";
            await checker.CheckAsync(true, now, cancel);
            Expect(!checker.Available && !checker.ShowNotice, "No downgrade notification");
            checker = new UpdateChecker(folder, Read);
            await checker.CheckAsync(false, now.AddHours(23.99), cancel);
            Expect(calls == 2, "Daily limit survives restart");
            answer = Next;
            await checker.CheckAsync(false, now.AddDays(1), cancel);
            Expect(checker.ShowNotice && calls == 3 && checker.ReleaseUrl == UpdateChecker.Releases + "/tag/" + Next,
                "Notice opens only the trusted project release");
            checker.Dismiss();
            checker = new UpdateChecker(folder, Read);
            await checker.CheckAsync(true, now.AddDays(1), cancel);
            Expect(checker.Available && !checker.ShowNotice, "Dismissal remembered without hiding manual results");
            answer = Later;
            await checker.CheckAsync(true, now.AddDays(2), cancel);
            Expect(checker.ShowNotice, "Newer version supersedes a dismissal");
            checker.SetAutomatic(false);
            checker = new UpdateChecker(folder, Read);
            await checker.CheckAsync(false, now.AddDays(5), cancel);
            Expect(!checker.ShowNotice && calls == 5 && !checker.Automatic, "Opt-out survives restart");
            await checker.CheckAsync(true, now.AddDays(5), cancel);
            Expect(calls == 6 && checker.Available && !checker.ShowNotice, "Manual check works with automatic checks off");
            checker.SetAutomatic(true);
            var failure = new UpdateChecker(Path.Combine(root, "failure"), _ => throw new IOException("offline"));
            await failure.CheckAsync(false, now, cancel);
            Expect(failure.Failed && !failure.Busy && !failure.ShowNotice && !failure.Due(now.AddHours(1)),
                "Offline failures are silent and rate limited");
            var invalid = new UpdateChecker(Path.Combine(root, "bad"), _ => Task.FromResult(ReleaseJson("{")));
            await invalid.CheckAsync(false, now, cancel);
            Expect(invalid.Failed && !invalid.ShowNotice, "Malformed responses fail quietly");
            var badCache = Path.Combine(root, "bad-cache");
            Directory.CreateDirectory(badCache);
            File.WriteAllText(Path.Combine(badCache, "updates.json"), "{\"Latest\":\"v9.0.0/other\",\"Ignored\":\"x\"}");
            var cached = new UpdateChecker(badCache, Read);
            Expect(!cached.Available && cached.ReleaseUrl == UpdateChecker.Releases + "/latest",
                "An invalid cached tag can never control the release link");
            var blockedPath = Path.Combine(root, "readonly-update-directory");
            File.WriteAllText(blockedPath, "unwritable");
            var ephemeral = new UpdateChecker(blockedPath, _ => Task.FromResult(Next));
            await ephemeral.CheckAsync(false, now, cancel);
            ephemeral.Dismiss();
            Expect(!ephemeral.Saved && ephemeral.Available && !ephemeral.ShowNotice && !ephemeral.Due(now),
                "Unwritable cache still permits a session-only dismissal and rate limiting");
            int started = 0;
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var source = new TaskCompletionSource<string>();
            var blocked = new UpdateChecker(Path.Combine(root, "delay"), _ =>
            {
                started++;
                entered.TrySetResult(true);
                return source.Task;
            });
            using var shutdown = new CancellationTokenSource();
            var pending = blocked.CheckAsync(false, now, shutdown.Token);
            if (await Task.WhenAny(entered.Task, Task.Delay(5000)) != entered.Task)
                throw new TimeoutException("The test update request never started.");
            await blocked.CheckAsync(true, now, cancel);
            shutdown.Cancel();
            source.SetResult(Next);
            await pending;
            Expect(started == 1 && !blocked.ShowNotice && !blocked.Busy, "Coalesced check and ignored late result on close");
        }

        static void InstallationAndUpdateUi()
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

            string local = Path.Combine(root, "update-ui");
            var response = new TaskCompletionSource<string>();
            var checker = new UpdateChecker(local, _ => response.Task);
            NewWindow(new Offline(), local, new Preferences(), updates: checker);
            var chip = Get<Border>("UpdateNotice");
            Expect(chip.Visibility == Visibility.Collapsed && checker.Busy, "No loading bubble on startup");
            var focused = Keyboard.FocusedElement;
            response.SetResult(Next);
            for (int i = 0; i < 100 && checker.Busy; i++)
                Pump(20);
            Pump(40);
            Expect(chip.Visibility == Visibility.Visible && Keyboard.FocusedElement == focused &&
                Get<Border>("Overlay").Visibility == Visibility.Collapsed, "New version notice is inline and never steals focus");
            Render("36-update");
            Click("MeasureButton");
            Expect(chip.Visibility == Visibility.Collapsed, "Hide notice during measurement");
            Click("MeasureButton");
            Click("Refresh");
            Ready();
            Click("ThemeButton");
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            Render("37-update-dark");
            var left = chip.TranslatePoint(new Point(), window).X;
            var caption = Get<TextBlock>("Caption");
            Expect(chip.Visibility == Visibility.Visible && left > caption.TranslatePoint(new Point(caption.ActualWidth, 0), window).X,
                "Update notice fits the compact title bar");
            window.Width = 1088;
            window.Height = 724;
            Click("IgnoreUpdate");
            Expect(chip.Visibility == Visibility.Collapsed && checker.Available && !checker.ShowNotice,
                "Dismissal affects only the active version");
            Click("SettingsButton");
            Render("38-update-settings");
            body = Get<StackPanel>("Body");
            Expect(Elements<Button>(body).Any(x => x.Content as string == "检查更新") &&
                Elements<Button>(body).Any(x => x.Content as string == "查看新版"), "Manual check and version link in Settings");
            var toggle = Elements<CheckBox>(body).Single(b => b.Content as string == "自动检查更新");
            toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(!checker.Automatic && !new UpdateChecker(local).Automatic, "Checking preference persists");
            PanelAction("检查更新");
            Ready();
            Expect(toggle.IsChecked == false && !checker.Automatic, "Manual check never re-enables automatic checks");
            PanelAction("开发者与赞助");
            Render("40-developer-dark");
            var targets = Elements<Button>(body).Select(b => b.ToolTip as string)
                .Where(u => u != null && u.StartsWith("https://", StringComparison.Ordinal)).ToArray();
            var expected = new[]
            {
                "https://github.com/nicedayzhu", "https://space.bilibili.com/1405728",
                "https://github.com/nicedayzhu/AxisTune", "https://github.com/nicedayzhu/AxisTune/releases",
                "https://github.com/nicedayzhu/AxisTune/issues", "https://afdian.com/a/nicedayzhu",
                "https://ko-fi.com/K6C623WHCQ"
            };
            Expect(targets.Length == expected.Length && !expected.Except(targets).Any(),
                "About page displays precisely the author, project and sponsor destinations");
            var labels = Elements<TextBlock>(body).Select(t => t.Text).ToArray();
            Expect(labels.Contains("nicedayzhu") && labels.Contains("爱发电") && labels.Contains("Ko-fi"),
                "Both voluntary support options and author name are visible");
            PanelAction("返回设置");
            Expect(Get<TextBlock>("DialogTitle").Text == "设置与关于", "Return to settings from About");
            Click("ClosePane");
            Click("ThemeButton");
            Click("SettingsButton");
            PanelAction("开发者与赞助");
            Render("39-developer");
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            Render("41-developer-compact");
            Expect(Elements<Button>(body).Where(b => b.ToolTip is string).Count(b => b.ActualWidth >= 65) == 7,
                "All About page links remain usable at the minimum window size");
            Click("ClosePane");
            window.Close();
            Pump(20);
            int requests = 0;
            var silent = new UpdateChecker(Path.Combine(root, "preview-check"), _ => { requests++; return Task.FromResult(Next); });
            NewWindow(new Offline(), Path.Combine(root, "preview-ui"), new Preferences(), true, silent);
            Expect(requests == 0 && Get<Border>("UpdateNotice").Visibility == Visibility.Collapsed, "No network requests in preview");
            Click("SettingsButton");
            Expect(!Elements<Button>(Get<StackPanel>("Body")).Any(x => x.Content as string == "只读体验"),
                "Preview settings do not start nested sessions");
            PanelAction("开发者与赞助");
            Expect(requests == 0 && Get<TextBlock>("DialogTitle").Text == "开发者与赞助",
                "Author details and artwork are available offline in preview");
            PanelAction("返回设置");
            PanelAction("许可与来源");
            Expect(requests == 0 && Get<TextBlock>("DialogTitle").Text == "许可与来源",
                "Licenses open without a browser or network access in preview");
            PanelAction("返回设置");
            Render("43-preview-settings");
            window.Close();
            Pump(20);

            var current = Path.Combine(root, "current-ui");
            var same = new UpdateChecker(current, _ => Task.FromResult("v" + Local.ToString(3)));
            NewWindow(new Offline(), current, new Preferences(), updates: same);
            for (int i = 0; i < 100 && same.Busy; i++)
                Pump(20);
            Click("SettingsButton");
            Render("42-settings-current");
            var settingsButtons = Elements<Button>(Get<StackPanel>("Body")).ToArray();
            Expect(!settingsButtons.Any(b => b.Content as string == "只读体验"),
                "Normal settings do not offer a read-only launch");
            Expect(new[] { "开发者与赞助", "使用帮助", "许可与来源" }.All(label =>
                settingsButtons.Any(b => b.Content as string == label && b.IsVisible && b.IsEnabled)),
                "About, help and license actions remain available in Settings");
            Expect(!same.Busy && !same.Failed && !same.Available &&
                Elements<TextBlock>(Get<StackPanel>("Body")).Any(x => x.Text == "暂无可用更新。"),
                "Current release has a quiet status in Settings");
            PanelAction("许可与来源");
            var licenseBody = Get<StackPanel>("Body");
            var license = Elements<TextBox>(licenseBody).Single();
            Expect(license.IsReadOnly && license.Text.Contains("AxisTune contributors") &&
                license.Text.Contains("DEALINGS IN THE SOFTWARE."), "AxisTune license notice is complete");
            Render("44-licenses");
            PanelAction("Raw Accel");
            Expect(license.Text.Contains("2020 a1xd") && license.Text.Contains("DEALINGS IN THE SOFTWARE.") &&
                Elements<Button>(licenseBody).Any(b => b.ToolTip as string == Assets.Site), "Raw Accel notice and upstream URL");
            PanelAction("Newtonsoft.Json");
            Expect(license.Text.Contains("James Newton-King") && license.Text.Contains("DEALINGS IN THE SOFTWARE."),
                "Json.NET license can be read in the same panel");
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            Click("ClosePane");
            Click("ThemeButton");
            Click("SettingsButton");
            PanelAction("许可与来源");
            PanelAction("Newtonsoft.Json");
            Render("45-licenses-dark");
            Expect(Get<ScrollViewer>("DialogScroll").ScrollableHeight < 1 &&
                Elements<TextBox>(Get<StackPanel>("Body")).Single().ExtentHeight > 0,
                "Compact license dialog keeps a single scrollable reading area");
            PanelAction("返回设置");
            Expect(Get<TextBlock>("DialogTitle").Text == "设置与关于", "License reader returns to settings");
            window.Close();
            Pump(20);
        }
    }
}
