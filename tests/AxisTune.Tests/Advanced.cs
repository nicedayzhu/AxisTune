using AxisTune.Core;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        // The installed driver, login registration and system inputs are never written to.
        static void Advanced()
        {
            var longFolder = Path.Combine(root, new string('a', Math.Max(4, 225 - root.Length)));
            var longFile = Path.Combine(longFolder, "calibration-prefs.json");
            Disk.Atomic(longFile, new byte[] { 9 });
            Disk.Atomic(longFile, new byte[] { 7 });
            Expect(File.ReadAllBytes(longFile).Single() == 7 && Directory.GetFiles(longFolder).Length == 1, "Atomic backup near the classic path limit");
            var early = Swipes(4, 4, 4, 4, 4);
            Expect(!early.Result.Stable, "No advice before six passes");
            var skew = Enumerable.Range(0, 6).Select(k => new Stroke { Right = k < 5, Angle = 3.5 }).ToList();
            Expect(!Calibration.EstimateAngle(skew).Stable, "Too few passes in one direction");
            var flat = Swipes(0, 0, 0, 0, 0, 0);
            Expect(flat.Done && flat.Result.Correction(-2.7) == -2.7, "A calibrated mouse keeps its angle");
            var correction = Swipes(-24.4, -24.5, -24.5, -24.5, -24.4, -24.4);
            Expect(!Angles.Valid(correction.Result.Correction(23)), "Reject out-of-range cumulative correction");
            var paths = new[] { new Sample(0, 0), new Sample(100, 0), new Sample(150, 80), new Sample(250, 0), new Sample(300, 0) };
            Expect(Calibration.Fit(paths, 4, out _) == Issue.Uneven, "Reject conspicuously curved strokes");
            var reverse = new[] { new Sample(0, 0), new Sample(350, 0), new Sample(40, 0), new Sample(600, 0) };
            Expect(Calibration.Fit(reverse, 3, out _) == Issue.Uneven, "Reject doubled-back paths");
            var noisy = new Calibration();
            for (int i = 0; i < 30000; i++)
                noisy.Move(2, i % 2 == 0 ? 1 : -1, i / 8);
            Expect(noisy.Live.Count <= 8192, "Raw sample buffer remains bounded before release");
            var rng = new Random(12);
            double worst = 0;
            for (int run = 0; run < 60; run++)
            {
                double angle = (rng.NextDouble() - .5) * 76;
                var session = new Calibration();
                int time = 0;
                for (int pass = 0; pass < 6; pass++)
                {
                    int sign = pass % 2 == 0 ? 1 : -1, y = 0, x = 0;
                    int len = rng.Next(650, 5200);
                    double slope = Math.Tan((angle + (rng.NextDouble() - .5) * .35) * Math.PI / 180);
                    while (x < len)
                    {
                        int step = Math.Min(rng.Next(1, 42), len - x);
                        x += step;
                        int next = (int)Math.Round(x * slope + Math.Sin(6.28 * x / len) * .9 + rng.NextDouble());
                        session.Move(sign * step, sign * (next - y), time++);
                        y = next;
                    }
                }
                session.Finish();
                if (!session.Done)
                    throw new Exception("Unstable simulation " + run);
                worst = Math.Max(worst, Math.Abs(session.Result.Residual - angle));
            }
            Expect(worst < .35, "Variable polling, direction and speed across 60 synthetic sessions");
            Console.WriteLine("Worst synthetic residual error (degrees) " + worst.ToString("F3"));

            var mem = new MemoryTransport();
            var journal = new Journal(Path.Combine(root, "chain"));
            var service = new DriverBackend(mem, journal);
            string original = service.Inspect().Fingerprint;
            var id = MemoryTransport.A;
            var first = service.Apply(id, original, 3.26);
            Expect(first.NewAngle == 3.3 && service.Inspect().Find(id).Angle == 3.3, "Readback uses the actual rounded value");
            var second = service.Apply(MemoryTransport.B, first.After, -8);
            var another = new Journal(Path.Combine(root, "chain"));
            var after = another.Recover(second.After);
            Expect(after.Previous?.After == first.After, "Persist consecutive edits across devices");
            service.Undo(after, second.After);
            var back = another.Recover(service.Inspect().Fingerprint);
            Expect(back?.After == first.After, "Second undo is available across application restarts");
            service.Undo(back, first.After);
            Expect(another.Last == null && service.Inspect().Fingerprint == original, "Two undos restore the initial profile table");
            var baseline = original;
            for (int i = 1; i <= Journal.HistoryLimit + 2; i++)
            {
                var step = service.Apply(id, baseline, i);
                baseline = step.After;
            }
            int undoCount = 0;
            while (another.Recover(baseline) is Receipt item)
            {
                if (++undoCount > Journal.HistoryLimit)
                    throw new Exception("Unbounded history");
                service.Undo(item, baseline);
                baseline = service.Inspect().Fingerprint;
            }
            Expect(undoCount == Journal.HistoryLimit && service.Inspect().Find(id).Angle == 2, "Bounded multi-step undo history");
            mem = new MemoryTransport();
            var j2 = new Journal(Path.Combine(root, "race"));
            service = new DriverBackend(mem, j2);
            mem.BeforeRead = n => { if (n == 2) mem.Data.defaultDeviceConfig.dpi = 1200; };
            Reject(() => service.Apply(id, original, 5), "Recheck the live state after the backup");
            Expect(mem.Writes == 0 && mem.Data.defaultDeviceConfig.dpi == 1200, "Preserve another program's late edit");
            mem.BeforeRead = null;
            mem.Data = DriverConfig.GetDefault();
            mem.AfterWrite = () => { throw new IOException("Simulated interruption after commit"); };
            Reject(() => service.Apply(id, original, 5), "Simulate lost response after a real change in memory");
            mem.AfterWrite = null;
            var changed = service.Inspect();
            var recovered = j2.Recover(changed.Fingerprint);
            Expect(recovered != null && recovered.After == changed.Fingerprint, "Recover the exact interrupted operation");
            Expect(j2.Recover(original) == null, "No recovery against a different configuration");
            service.Undo(recovered, changed.Fingerprint);
            Expect(service.Inspect().Fingerprint == original, "Undo a recovered operation");
            var longName = new Target { Id = id, Name = new string('x', 256) };
            Reject(() => RawConfig.Rotate(DriverConfig.GetDefault(), longName, 1), "No truncation of oversized device names");
            var bad = DriverConfig.GetDefault();
            bad.profiles[0].rotation = double.NaN;
            Reject(() => RawConfig.Validate(bad), "Reject invalid active driver angle");
            var readOnly = DriverConfig.GetDefault();
            readOnly.profiles[0].rotation = 60;
            Reject(() => RawConfig.Rotate(readOnly, new Target { Id = id }, 4), "Preserve pre-existing angles outside the UI range");
            var changedProfile = DriverConfig.GetDefault();
            changedProfile.profiles[0].minimumSpeed = .1;
            Expect(RawConfig.Digest(changedProfile) != original, "Include non-JSON minimum speed in comparisons");
            var nonzero = DriverConfig.GetDefault();
            var mod = nonzero.profiles[0];
            mod.rotation = 8.75;
            nonzero.SetProfileAt(0, mod);
            var old = RawConfig.Digest(nonzero);
            var c = RawConfig.Rotate(nonzero, new Target { Id = id }, 1.5);
            RawConfig.Reverse(nonzero, c);
            Expect(old == RawConfig.Digest(nonzero), "Undo preserves higher precision from upstream");
            var folder = Path.Combine(root, "badsetup");
            Directory.CreateDirectory(Path.Combine(folder, "driver"));
            var originalSetup = Components.PrepareDriver(Path.Combine(root, "components-test"));
            foreach (var f in new[] { "installer.exe", "uninstaller.exe", @"driver\rawaccel.sys" })
                File.Copy(Path.Combine(originalSetup, f), Path.Combine(folder, f));
            Assets.InstallerFiles(folder);
            Expect(true, "Original setup bundle verified offline");
            File.WriteAllBytes(Path.Combine(folder, "extra.dll"), new byte[] { 0 });
            Reject(() => Assets.InstallerFiles(folder), "Reject an unexpected DLL next to setup");
            File.WriteAllText(Path.Combine(folder, "installer.exe"), "invalid");
            Reject(() => Assets.InstallerFiles(folder), "Reject modified installer");
        }

        static void MoreUi()
        {
            var mem = new MemoryTransport();
            var folder = Path.Combine(root, "ui-input");
            var store = new Journal(folder);
            NewWindow(new DriverBackend(mem, store), folder, new Preferences { LastDevice = MemoryTransport.A });
            var input = Get<TextBox>("ValueBox");
            var apply = Get<Button>("Apply");
            input.Text = "-13,4";
            Expect(Near(Get<Slider>("Range").Value, -13.4) && apply.IsEnabled, "Editing the number updates the preview before losing focus");
            input.Text = "-79";
            Expect(!apply.IsEnabled && mem.Writes == 0, "Invalid number disables apply");
            input.Text = "-45";
            Expect(!Get<Button>("Minus").IsEnabled && apply.IsEnabled, "Numeric limit and decrement button");
            Click("Plus");
            Expect(Near(Get<Slider>("Range").Value, -44.9), "Step by a tenth of a degree");
            Click("Zero");
            Expect(!apply.IsEnabled && mem.Writes == 0, "Zero is only a preview");
            Click("MeasureButton");
            Pump(160);
            for (int i = 0; i < 100; i++)
                window.Motion((IntPtr)14, 8, 0);
            window.Stop(true);
            Pump(25);
            Expect(Get<TextBlock>("Passes").Text == "0" && !Get<Button>("Adopt").IsEnabled, "Do not mix an unselected mouse into a session");
            input.Text = "2.5";
            Click("Apply");
            mem.Data.defaultDeviceConfig.dpi = 800;
            PanelAction("确认应用");
            Ready();
            Expect(mem.Writes == 0 && Get<TextBlock>("DialogTitle").Text == "无法确认更改", "Protect changes made while the confirmation is open");
            Click("ClosePane");
            mem.Connected = false;
            Click("Refresh");
            Ready();
            Expect(Get<TextBlock>("MouseName").Text == "自动识别鼠标", "Clear disconnected selection in UI");
            window.Close();

            // Real production path with the OS input registration and probe. No measurement
            // or write action is issued and no device name or ID is logged or captured.
            var startup = Path.Combine(root, "ui-probe");
            NewWindow(null, startup, new Preferences());
            var status = Get<TextBlock>("DriverStatus").Text;
            Expect(Get<Button>("MeasureButton").IsEnabled, "Register the real foreground Raw Input window");
            Expect(!string.IsNullOrWhiteSpace(status) && status != "组件校验失败", "Production read-only startup renders");
            window.Close();
            Expect(!Directory.Exists(startup), "Production startup leaves local preferences untouched");
        }
    }
}
