using System;
using System.Globalization;
using System.Text;

namespace AxisTune.Core
{
    internal static class NativeTune
    {
        static ResponseCurve ReadCurve(AccelArgs a)
        {
            var c = new ResponseCurve
            {
                Kind = a.mode switch
                {
                    AccelMode.classic => a.exponentClassic == 2 ? CurveKind.Linear : CurveKind.Classic,
                    AccelMode.jump => CurveKind.Jump,
                    AccelMode.lut => CurveKind.Table,
                    AccelMode.natural => CurveKind.Natural,
                    AccelMode.synchronous => CurveKind.Synchronous,
                    AccelMode.power => CurveKind.Power,
                    AccelMode.noaccel => CurveKind.Off,
                    _ => throw new InvalidOperationException("无法识别驱动中的曲线类型。")
                },
                Gain = a.gain,
                Cap = a.capMode == CapMode.input ? LimitKind.Input : a.capMode == CapMode.in_out ? LimitKind.Both : LimitKind.Output,
                CapX = a.cap.x,
                CapY = a.cap.y,
                Rate = a.acceleration,
                Decay = a.decayRate,
                Threshold = a.inputOffset,
                OutputOffset = a.outputOffset,
                Gamma = a.gamma,
                Motivity = a.motivity,
                ClassicPower = a.exponentClassic,
                Scale = a.scale,
                Power = a.exponentPower,
                Limit = a.limit,
                SyncSpeed = a.syncSpeed,
                Smooth = a.smooth
            };
            if (a.mode == AccelMode.lut)
            {
                if (a.data == null || a.length < 4 || a.length > 514 || a.length > a.data.Length || a.length % 2 != 0)
                    throw new InvalidOperationException("驱动中的查找表长度异常。");
                var text = new StringBuilder();
                for (int i = 0; i < a.length; i += 2)
                {
                    if (i != 0)
                        text.Append("; ");
                    text.Append(a.data[i].ToString("R", CultureInfo.InvariantCulture)).Append(',')
                        .Append(a.data[i + 1].ToString("R", CultureInfo.InvariantCulture));
                }
                c.Points = text.ToString();
            }
            return c;
        }

        public static Tuning Read(Profile p, DeviceConfig d) => new Tuning
        {
            X = ReadCurve(p.argsX),
            Y = ReadCurve(p.argsY),
            Separate = !p.inputSpeedArgs.combineMagnitudes,
            OutputDpi = p.outputDPI,
            Yx = p.yxOutputDPIRatio,
            Lr = p.lrOutputDPIRatio,
            Ud = p.udOutputDPIRatio,
            Snap = p.snap,
            MaxSpeed = p.maximumSpeed,
            DomainX = p.domainXY.x,
            DomainY = p.domainXY.y,
            RangeX = p.rangeXY.x,
            RangeY = p.rangeXY.y,
            Norm = p.inputSpeedArgs.lpNorm,
            InputMs = p.inputSpeedArgs.inputSmoothHalflife,
            ScaleMs = p.inputSpeedArgs.scaleSmoothHalflife,
            OutputMs = p.inputSpeedArgs.outputSmoothHalflife,
            Dpi = d.dpi,
            Hz = d.pollingRate,
            Bypass = d.disable,
            FixedInterval = d.pollTimeLock,
            MinMs = d.minimumTime,
            MaxMs = d.maximumTime
        };

        static AccelArgs WriteCurve(ResponseCurve c)
        {
            var a = new AccelArgs
            {
                mode = c.Kind switch
                {
                    CurveKind.Classic => AccelMode.classic,
                    CurveKind.Linear => AccelMode.classic,
                    CurveKind.Jump => AccelMode.jump,
                    CurveKind.Power => AccelMode.power,
                    CurveKind.Synchronous => AccelMode.synchronous,
                    CurveKind.Natural => AccelMode.natural,
                    CurveKind.Table => AccelMode.lut,
                    CurveKind.Off => AccelMode.noaccel,
                    _ => throw new InvalidOperationException()
                },
                gain = c.Gain,
                inputOffset = c.Threshold,
                outputOffset = c.OutputOffset,
                acceleration = c.Rate,
                decayRate = c.Decay,
                gamma = c.Gamma,
                motivity = c.Motivity,
                exponentClassic = c.Kind == CurveKind.Linear ? 2 : c.ClassicPower,
                scale = c.Scale,
                exponentPower = c.Power,
                limit = c.Limit,
                syncSpeed = c.SyncSpeed,
                smooth = c.Smooth,
                capMode = c.Cap == LimitKind.Input ? CapMode.input : c.Cap == LimitKind.Both ? CapMode.in_out : CapMode.output,
                data = new float[514]
            };
            a.cap.x = c.CapX;
            a.cap.y = c.CapY;
            if (c.Kind == CurveKind.Table)
            {
                var pairs = c.ParseTable();
                pairs.CopyTo(a.data, 0);
                a.length = pairs.Length;
            }
            return a;
        }

        public static void SetDevice(DeviceSettings device, Tuning t)
        {
            var d = device.config;
            d.dpi = t.Dpi;
            d.pollingRate = t.Hz;
            d.disable = t.Bypass;
            d.pollTimeLock = t.FixedInterval;
            d.minimumTime = t.MinMs;
            d.maximumTime = t.MaxMs;
            device.config = d;
        }

        public static void SetProfile(Profile p, Tuning t)
        {
            p.argsX = WriteCurve(t.X);
            p.argsY = WriteCurve(t.Y);
            p.inputSpeedArgs.combineMagnitudes = !t.Separate;
            p.inputSpeedArgs.lpNorm = t.Norm;
            p.inputSpeedArgs.inputSmoothHalflife = t.InputMs;
            p.inputSpeedArgs.scaleSmoothHalflife = t.ScaleMs;
            p.inputSpeedArgs.outputSmoothHalflife = t.OutputMs;
            p.outputDPI = t.OutputDpi;
            p.yxOutputDPIRatio = t.Yx;
            p.lrOutputDPIRatio = t.Lr;
            p.udOutputDPIRatio = t.Ud;
            p.domainXY.x = t.DomainX;
            p.domainXY.y = t.DomainY;
            p.rangeXY.x = t.RangeX;
            p.rangeXY.y = t.RangeY;
            p.snap = t.Snap;
            p.maximumSpeed = t.MaxSpeed;
        }

        public static void Verify(Tuning t)
        {
            t.Check();
            using var preview = new ResponseSampler();
            preview.Sample(t, 160);
        }
    }

    internal enum PlotMetric
    {
        Sensitivity, Velocity, Gain
    }
    internal sealed class CurveSamples
    {
        public const int Steps = 240;
        public double Width, Left = 1, Up = 1;
        public readonly double[] X = new double[Steps + 1], Y = new double[Steps + 1];
        public double Value(PlotMetric metric, int i, bool vertical, bool reverse = false)
        {
            var a = vertical ? Y : X;
            double direction = reverse ? (vertical ? Up : Left) : 1;
            if (metric == PlotMetric.Velocity)
                return direction * a[i] * i * Width / Steps;
            if (metric == PlotMetric.Gain)
            {
                int j = Math.Max(0, i - 1), k = Math.Min(Steps, i + 1);
                return direction * (a[k] * k - a[j] * j) / (k - j);
            }
            return direction * a[i];
        }
    }

    internal sealed class ResponseSampler : IDisposable
    {
        readonly ManagedAccel engine = new ManagedAccel();
        // Evaluate actual axis-aligned steady-state responses with the vendor code.
        // Rotation is left out of the chart and temporal state is disabled here only.
        public CurveSamples Sample(Tuning t, double width)
        {
            t.Check();
            Tuning.CheckRange("图表范围", width, 1, 1000);
            var profile = new Profile();
            NativeTune.SetProfile(profile, t);
            profile.rotation = 0;
            profile.inputSpeedArgs.inputSmoothHalflife = 0;
            profile.inputSpeedArgs.scaleSmoothHalflife = 0;
            profile.inputSpeedArgs.outputSmoothHalflife = 0;
            engine.Settings = profile;
            var curve = new CurveSamples { Width = width, Left = t.Bypass ? 1 : t.Lr, Up = t.Bypass ? 1 : t.Ud };
            double dpi = t.Dpi > 0 ? 1000d / t.Dpi : 1;
            double interval = CurveSamples.Steps / width;
            for (int i = 1; i <= CurveSamples.Steps; i++)
            {
                var x = engine.Accelerate(i, 0, dpi, interval).Item1 / i;
                var y = engine.Accelerate(0, i, dpi, interval).Item2 / i;
                if (!(x > 0 && y > 0 && x < 100000 && y < 100000 && x * t.Lr < 100000 && y * t.Ud < 100000))
                    throw new InvalidOperationException("检测到无效或极端的输出，请降低倍率或检查曲线。");
                curve.X[i] = t.Bypass ? 1 : x;
                curve.Y[i] = t.Bypass ? 1 : y;
            }
            curve.X[0] = curve.X[1];
            curve.Y[0] = curve.Y[1];
            return curve;
        }
        public void Dispose() => engine.Dispose();
    }
}
