using AxisTune.Core;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        static Calibration Swipes(params double[] degrees)
        {
            var c = new Calibration();
            int time = 0;
            for (int k = 0; k < degrees.Length; k++)
            {
                double rise = Math.Tan(degrees[k] * Math.PI / 180);
                int sign = k % 2 == 0 ? 1 : -1, y0 = 0;
                for (int x = 8; x <= 1600; x += 8)
                {
                    int y = (int)Math.Round(x * rise);
                    c.Move(sign * 8, sign * (y - y0), time++);
                    y0 = y;
                }
            }
            c.Finish();
            return c;
        }
        private static partial void Logic()
        {
            var m = new MouseInput.Packet { Kind = 0, Size = 48, Device = (IntPtr)8, X = 42, Y = -3 };
            Expect(Marshal.SizeOf<MouseInput.Packet>() == 48 && MouseInput.IsMovement(m), "x64 RAWMOUSE layout");
            m.Flags = 1;
            Expect(!MouseInput.IsMovement(m), "Skip absolute devices");
            m.Flags = 0;
            m.Kind = 1;
            Expect(!MouseInput.IsMovement(m), "Skip keyboard reports");
            m.Kind = 0;
            m.Device = IntPtr.Zero;
            Expect(!MouseInput.IsMovement(m), "Ignore zero device handles");
            Expect(Angles.TryParse("−7,2°", out var n) && n == -7.2, "Angle input accepts localized sign and separator");
            foreach (string s in new[] { "NaN", "45.01", "-90", "12xyz", "", "∞", "1e30", "1,5.0" })
                Expect(!Angles.TryParse(s, out _), "Angle input rejects '" + s + "'");
            Expect(Angles.TryParse(" +45 ", out n) && n == 45, "Positive limit");
            foreach (double a in new[] { 0.0, 7.2, -7.2, 19.3, -23.5, 37.1, -42.1 })
            {
                var c = Swipes(a, a, a, a, a, a);
                Expect(c.Strokes.Count == 6 && c.Result.Stable && Near(c.Result.Residual, a, .03) && Near(c.Result.Correction(0), -a), "6 alternating sweeps, drift " + a);
                var sampleConfig = DriverConfig.GetDefault();
                var receipt = RawConfig.Rotate(sampleConfig, new Target { Id = MemoryTransport.A, Name = "Sample" }, a == 0 ? 0.1 : -a);
                var v = sampleConfig.accels[1].Accelerate(500, (int)Math.Round(500 * Math.Tan(a * Math.PI / 180)), 1, 1);
                Expect(Math.Abs(v.Item2) < 1, "Official ManagedAccel rotation direction " + a);
                RawConfig.Reverse(sampleConfig, receipt);
                Expect(RawConfig.Digest(sampleConfig) == receipt.Before, "Profile reversal " + a);
            }
            var c1 = Swipes(2, 2.1, 1.9, 2, 2.1, 2);
            Expect(c1.Result.Correction(-6) == -8, "Existing rotation is included once");
            var outlier = Swipes(7, 7.2, 7.3, 30, 7.2, 7.1);
            Expect(outlier.Result.Stable && outlier.Result.Accepted == 5 && Near(outlier.Result.Residual, 7.15, .2), "Robust outlier rejection");
            var split = Swipes(-4, 6, -4, 6, -4, 6);
            Expect(!split.Result.Stable, "Disagreement between left and right");
            var one = Swipes(4);
            Expect(!one.Result.Stable && !one.Result.Bidirectional, "Single stroke has no recommendation");
            var jitter = new Calibration();
            for (int i = 0; i < 300; i++)
                jitter.Move(i % 2 == 0 ? 2 : -2, 1, i);
            jitter.Finish();
            Expect(jitter.Strokes.Count == 0, "Reject vertical and jitter input");
            var idle = new Calibration();
            for (int i = 0; i < 200; i++)
                idle.Move(5, 0, i);
            idle.Idle(480);
            Expect(idle.Strokes.Count == 1 && idle.Live.Count == 0, "Idle ends a pass once");
            var high = new Calibration();
            for (int i = 0; i < 32000; i++)
                high.Move(1, 0, i / 8);
            high.Finish();
            Expect(high.Strokes.Count == 1 && Near(high.Strokes[0].Angle, 0), "Bounded memory at high report rates");
            var odd = new Calibration();
            odd.Move(int.MaxValue, 1, 0);
            Expect(odd.Rejected == 1 && odd.LastIssue == Issue.Noise, "Ignore invalid reports");
            var host = Assets.Open(new Journal(Path.Combine(root, "readonly"))).Inspect();
            Console.WriteLine("Read-only system probe: " + host.Status + ", mouse groups=" + host.Targets.Count);
            Expect(host.State != DriverState.BrokenFiles, "Pinned vendor libraries load");
            var mem = new MemoryTransport();
            var j = new Journal(Path.Combine(root, "history"));
            var driver = new DriverBackend(mem, j);
            var start = driver.Inspect();
            var aId = MemoryTransport.A;
            var bId = MemoryTransport.B;
            Expect(start.Ready && start.Match((IntPtr)14).Id == bId && start.Match((IntPtr)0) == null, "Multiple handles grouped by physical ID");
            Expect(driver.CanRestoreAtLogin(aId, start.Fingerprint), "Login guard accepts only neutral configuration");
            var change = driver.Apply(aId, start.Fingerprint, -7.2);
            var after = driver.Inspect();
            Expect(Near(after.Find(aId).Angle, -7.2) && Near(after.Find(bId).Angle, 0) &&
                mem.Data.profiles.Count == 2 && mem.Data.devices.Count == 1 && mem.Data.profiles[0].rotation == 0,
                "Per-device profile does not affect other mice");
            Expect(j.Recover(after.Fingerprint)?.After == after.Fingerprint &&
                Directory.GetFiles(Path.Combine(root, "history", "Backups"), "*.json").Length == 1, "Persistent undo and pre-write backup");
            Expect(!driver.CanRestoreAtLogin(aId, after.Fingerprint), "Login guard respects existing settings");
            Reject(() => driver.Apply(aId, start.Fingerprint, 2), "Stale configuration blocked");
            Reject(() => driver.Apply(bId, after.Fingerprint, 90), "Reject unsafe rotation");
            Reject(() => driver.Apply(bId, after.Fingerprint, double.NaN), "Reject NaN");
            Reject(() => driver.Apply(aId, after.Fingerprint, -7.2), "Skip duplicate application");
            mem.Connected = false;
            Reject(() => driver.Apply(aId, after.Fingerprint, 2), "Disconnected device blocked");
            mem.Connected = true;
            Expect(mem.Writes == 1, "Failure before commit produces no new writes");
            var second = driver.Apply(aId, after.Fingerprint, 3);
            Expect(mem.Data.profiles.Count == 2 && mem.Data.devices.Count == 1 && Near(mem.Data.profiles[1].rotation, 3),
                "Repeated edits reuse a private profile");
            var two = driver.Inspect();
            Reject(() => driver.Undo(change, two.Fingerprint), "Refuse unrelated undo");
            driver.Undo(second, two.Fingerprint);
            Expect(driver.Inspect().Fingerprint == after.Fingerprint, "Undo private edit");
            driver.Undo(change, after.Fingerprint);
            Expect(driver.Inspect().Fingerprint == start.Fingerprint && j.Last == null, "Undo the new device binding");

            var cfg = DriverConfig.GetDefault();
            var p = cfg.profiles[0];
            p.outputDPI = 1337;
            p.snap = 2.1;
            p.yxOutputDPIRatio = .91;
            p.argsX.mode = AccelMode.classic;
            cfg.SetProfileAt(0, p);
            var dev = new DeviceSettings { name = "Existing", id = aId, profile = p.name, config = cfg.defaultDeviceConfig };
            dev.config.dpi = 1600;
            dev.config.pollingRate = 1000;
            cfg.devices.Add(dev);
            var backup = RawConfig.Digest(cfg);
            var group = new Target { Id = aId, Name = "Existing" };
            var record = RawConfig.Rotate(cfg, group, -8.4);
            var cp = cfg.profiles[1];
            Expect(cp.outputDPI == 1337 && cp.snap == 2.1 && cp.yxOutputDPIRatio == .91 && cp.argsX.mode == AccelMode.classic &&
                dev.config.dpi == 1600 && dev.config.pollingRate == 1000 && group.Distorted && group.Accelerated,
                "Preserve DPI, curve, snapping, polling and anisotropy");
            var copy = MemoryTransport.Clone(cfg);
            RawConfig.Reverse(copy, record);
            Expect(RawConfig.Digest(copy) == backup, "Restore pre-existing binding exactly");
            dev.config.disable = true;
            Reject(() => RawConfig.Rotate(cfg, group, -9), "Disabled mouse is never silently enabled");
            cfg = DriverConfig.GetDefault();
            var shared = cfg.accels[0].Settings;
            shared.name = "Shared";
            cfg.profiles.Add(shared);
            cfg.accels.Add(new ManagedAccel(shared));
            foreach (var id in new[] { aId, bId })
                cfg.devices.Add(new DeviceSettings { id = id, name = id, profile = shared.name, config = cfg.defaultDeviceConfig });
            var same = RawConfig.Rotate(cfg, group, 8.5);
            Expect(cfg.profiles.Count == 3 && cfg.devices[1].profile == shared.name && cfg.profiles[1].rotation == 0, "Protect non-default shared profile");
            RawConfig.Reverse(cfg, same);
            Expect(cfg.profiles.Count == 2 && cfg.devices[0].profile == "Shared", "Undo shared profile clone");
            cfg.devices.Add(cfg.devices[0]);
            Reject(() => RawConfig.Validate(cfg), "Duplicate ID blocked");

            mem.IgnoreWrite = true;
            Reject(() => driver.Apply(aId, start.Fingerprint, -8), "Reject unconfirmed write");
            mem.IgnoreWrite = false;
            mem.FailWrite = true;
            Reject(() => driver.Apply(aId, start.Fingerprint, 4), "Refused writes handled");
            Expect(j.Last == null && driver.Inspect().Fingerprint == start.Fingerprint, "Rejected write retains baseline");
            mem.FailWrite = false;
            var dir = Path.Combine(root, "not-a-folder");
            File.WriteAllText(dir, "reserved");
            var blocked = new DriverBackend(mem, new Journal(dir));
            int writes = mem.Writes;
            Reject(() => blocked.Apply(aId, start.Fingerprint, 3), "Backup errors stop apply");
            Expect(mem.Writes == writes, "No write on backup failure");
            var tmp = Path.Combine(root, "prefs");
            var prefs = new Preferences { Dark = true, RestoreEnabled = true, RestoreId = aId, RestoreAngle = -7.2 };
            prefs.Presets.Add(new Preset { Name = "左手", Angle = 3.8 });
            prefs.Save(tmp);
            var loaded = Preferences.Load(tmp);
            Expect(loaded.Presets[0].Name == "左手" && loaded.Dark && loaded.RestoreAngle == -7.2, "Unicode roundtrip and local preferences");
            File.WriteAllText(Path.Combine(tmp, "preferences.json"), "{]");
            Expect(!Preferences.Load(tmp).RestoreEnabled, "Corrupt state safely defaults to manual mode");
            var altered = Path.Combine(root, "fake");
            Directory.CreateDirectory(altered);
            File.WriteAllText(Path.Combine(altered, "wrapper.dll"), "invalid");
            Reject(() => Assets.Libraries(altered), "Reject changed library");
        }
    }
}
