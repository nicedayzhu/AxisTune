using System;
using AxisTune.Core;
using System.Linq;
using System.IO;
using System.Diagnostics;

namespace AxisTune.Tests
{
    internal static partial class Program
    {
        static void TuneLogic()
        {
            var def = DriverConfig.GetDefault();
            var basis = NativeTune.Read(def.profiles[0], def.defaultDeviceConfig);
            basis.Check();
            using var sampler = new ResponseSampler();
            var flat = sampler.Sample(basis, 50);
            Expect(flat.X.All(v => Near(v, 1)) && flat.Y.All(v => Near(v, 1)), "Vendor baseline is 1:1");
            var storage = Path.Combine(root, "tuning");
            var journal = new Journal(storage);
            var mem = new MemoryTransport();
            var backend = new DriverBackend(mem, journal);
            Snapshot View() => backend.Inspect();
            var initial = View().Fingerprint;
            const string a = MemoryTransport.A;
            Reject(() => backend.ApplyTuning(a, initial, basis), "Reject unchanged tuning");
            foreach (CurveKind kind in Enum.GetValues(typeof(CurveKind)))
            {
                var draft = basis.Copy();
                draft.X.Kind = kind;
                draft.Multiplier = 1.1;
                draft.Yx = .9;
                if (kind == CurveKind.Classic)
                    draft.X.ClassicPower = 2.5;
                if (kind == CurveKind.Table)
                {
                    draft.X.Points = "1,1; 5,1.1; 10,1.4; 25,1.6";
                    draft.X.Gain = false;
                }
                var sample = sampler.Sample(draft, 50);
                Expect(sample.X.All(v => v > 0) && Near(sample.X[20] * .9, sample.Y[20]), "Preview X/Y " + kind);
                Expect(kind == CurveKind.Off ? Near(sample.X[60], 1.1) : sample.X.Max() - sample.X.Min() > .0001, "Response shape " + kind);
                var r = backend.ApplyTuning(a, initial, draft);
                var view = View();
                Expect(view.Ready && view.Find(a).Tune.X.Kind == kind && Near(view.Find(a).Tune.Yx, .9) && view.Find(MemoryTransport.B).Tune.Stamp() == basis.Stamp(), "Round trip and isolation " + kind);
                backend.Undo(journal.Recover(r.After), view.Fingerprint);
                Expect(View().Fingerprint == initial, "Restore exact vendor state " + kind);
            }

            Expect(basis.Stamp() == new Tuning().Stamp(), "Local reset matches vendor defaults");
            var split = basis.Copy();
            split.Separate = true;
            split.X.Kind = CurveKind.Natural;
            split.Y.Kind = CurveKind.Jump;
            split.X.Limit = 1.9;
            split.Y.CapY = 1.3;
            split.Y.Smooth = .77;
            split.Dpi = 1600;
            split.Hz = 1000;
            split.MinMs = .25;
            split.MaxMs = 70;
            split.FixedInterval = true;
            split.Multiplier = 1.25;
            split.Yx = .9;
            split.Lr = 1.15;
            split.Ud = 1.2;
            split.InputMs = 3;
            split.ScaleMs = 2;
            split.OutputMs = 1;
            split.Norm = 1.5;
            split.DomainX = 1.05;
            split.DomainY = 1.1;
            split.RangeX = 1.2;
            split.RangeY = .9;
            split.Snap = 2;
            split.MaxSpeed = 98;
            var mixed = sampler.Sample(split, 100);
            Expect(!Near(mixed.Y[100], mixed.X[100]) && Near(mixed.Value(PlotMetric.Sensitivity, 100, true, true), mixed.Y[100] * 1.2), "Split axis and inverted direction");
            var normalized = basis.Copy();
            normalized.Dpi = 1600;
            normalized.Multiplier = 1.6;
            var norm = sampler.Sample(normalized, 20);
            Expect(Near(norm.X[20], 1) && Near(norm.Value(PlotMetric.Velocity, 120, false), 10) && Near(norm.Value(PlotMetric.Gain, 115, false), 1), "DPI, speed and derivative units");
            var freeze = new PreviewBackend(backend);
            int writes = mem.Writes;
            Reject(() => freeze.Apply(a, initial, 20), "Read-only launch cannot send a driver write");
            Reject(() => freeze.Undo(null, initial), "Read-only launch cannot undo anything");
            Expect(mem.Writes == writes && !(freeze is object o && o is ITuningBackend), "Read-only adapter has no tuning endpoint");
            var baseProfile = mem.Data.accels[0].Settings;
            baseProfile.rotation = 3.178932;
            mem.Data.SetProfileAt(0, baseProfile);
            var entrance = View();
            Reject(() => backend.ApplyTuning(a, initial, split), "Refuse a stale tuning draft");
            var first = backend.ApplyTuning(a, entrance.Fingerprint, split);
            var custom = View().Find(a);
            Expect(custom.Distorted && custom.Accelerated && !custom.Shared && custom.Angle == baseProfile.rotation, "Tuning preserves full precision rotation");
            Expect(custom.Tune.Stamp() == split.Stamp() && View().Find(MemoryTransport.B).Tune.Stamp() == basis.Stamp(), "All device, direction and smoothing fields with shared profile");
            var second = backend.Apply(a, first.After, -2.1);
            Expect(View().Find(a).Tune.Stamp() == split.Stamp(), "Angle changes leave tuning intact");
            var paused = split.Copy();
            paused.Bypass = true;
            paused.Dpi = 1200;
            paused.X.Kind = CurveKind.Table;
            paused.X.Gain = true;
            paused.X.Points = "1,1; 10,12; 20,30";
            var third = backend.ApplyTuning(a, second.After, paused);
            Expect(View().Find(a).Disabled && sampler.Sample(paused, 50).X.All(v => v == 1), "Bypass uses unmodified response");
            Reject(() => backend.Apply(a, third.After, 3.5), "Blocked angle on bypassed device");
            var fourth = backend.ApplyTuning(a, third.After, basis);
            Expect(!View().Find(a).Disabled, "Enable a bypassed device");
            foreach (var before in new[] { third.After, second.After, first.After, entrance.Fingerprint })
            {
                var r = new Journal(storage).Recover(View().Fingerprint);
                backend.Undo(r, r.After);
                Expect(View().Fingerprint == before, "Mixed history restore " + before.Substring(0, 6));
            }
            var borrowed = new DeviceSettings { id = a, name = "Test", profile = mem.Data.profiles[0].name, config = mem.Data.defaultDeviceConfig };
            mem.Data.devices.Add(borrowed);
            string bound = View().Fingerprint;
            var changed = backend.ApplyTuning(a, bound, split);
            backend.Undo(journal.Last, changed.After);
            Expect(View().Fingerprint == bound && mem.Data.devices.Count == 1, "Restore existing device's default profile binding and config");

            var bad = basis.Copy();
            bad.X.Kind = CurveKind.Table;
            bad.X.Points = "1,1; 1,2";
            Reject(() => backend.ApplyTuning(a, bound, bad), "Duplicate input speeds");
            bad.X.Points = "1,1; NaN,2";
            Reject(() => bad.Check(), "Nonfinite table");
            bad.X.Points = string.Join(";", Enumerable.Range(1, 258).Select(i => i + ",1"));
            Reject(() => bad.Check(), "Native table length bound");
            bad.X.Points = string.Join(";", Enumerable.Range(1, 257).Select(i => i + "," + i));
            Expect(Near(sampler.Sample(bad, 200).X[240], 1), "Maximum size velocity table");
            bad.MinMs = 101;
            Reject(() => bad.Check(), "Invalid sampling time range");
            bad.MinMs = .05;
            bad.FixedInterval = true;
            Reject(() => bad.Check(), "Fixed interval requires rate");
            bad.FixedInterval = false;
            bad.Snap = 46;
            Reject(() => bad.Check(), "Angle snapping bounds");
            bad.Snap = 0;
            bad.Yx = double.NaN;
            Reject(() => bad.Check(), "Nonfinite tuning");
            var library = new TuneLibrary();
            library.Items.Add(new TunePreset { Name = "分轴", Values = split.Copy() });
            library.Save(storage);
            var restored = TuneLibrary.Load(storage);
            Expect(restored.Items.Single().Values.Stamp() == split.Stamp(), "Tuning library round trip");
            string json = File.ReadAllText(Path.Combine(storage, "tuning.json"));
            Expect(!json.Contains("Angle") && !json.Contains("AXT_TEST"), "Tune preset omits angles and identifiers");
            var continuous = new Calibration { Continuous = true };
            long time = 1;
            for (int pass = 0; pass < 80; pass++)
            {
                int sign = pass % 2 == 0 ? 1 : -1;
                for (int j = 0; j < 160; j++)
                    continuous.Move(sign * 8, sign, time++);
            }
            continuous.Finish();
            Expect(!continuous.Done && continuous.Strokes.Count == Calibration.History && continuous.Total == 80 && continuous.Packets == 12800, "Long continuous calibration has a bounded working set");
            Expect(continuous.Result.Stable && Near(continuous.Result.Residual, Math.Atan(.125) * 180 / Math.PI, .01), "Continuous measurement is numerically stable");
            foreach (int hz in new[] { 125, 500, 1000, 2000, 4000, 8000 })
            {
                var trail = new MotionTrail();
                var session = new Calibration { Continuous = true };
                for (int i = 0; i < hz * 2; i++)
                {
                    long ms = i * 1000 / hz;
                    session.Move(2, 0, ms);
                    trail.Receive(2, 0, ms);
                    if (i % Math.Max(1, hz / 144) == 0)
                        trail.Frame(ms, session);
                }
                trail.Frame(2000, session);
                Expect(trail.Count <= 383 && trail.At(trail.Count - 1).X == hz * 4 && session.Packets == 2 * hz, "Lossless fitter and bounded trail " + hz + " Hz synthetic");
                trail.Frame(3000, session);
                Expect(trail.Count <= 1, "Trail fades after inactivity " + hz);
            }
        }
    }
}
