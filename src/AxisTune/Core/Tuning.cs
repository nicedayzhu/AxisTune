using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace AxisTune.Core
{
    internal enum CurveKind
    {
        Off, Linear, Classic, Natural, Synchronous, Power, Jump, Table
    }
    internal enum LimitKind
    {
        Output, Input, Both
    }

    [DataContract]
    internal sealed class ResponseCurve
    {
        [DataMember] public CurveKind Kind;
        [DataMember] public LimitKind Cap;
        [DataMember] public bool Gain = true;
        [DataMember]
        public double Threshold, OutputOffset, Rate = .005, Decay = .1, Gamma = 1, Motivity = 1.5,
            ClassicPower = 2, Scale = 1, Power = .05, Limit = 1.5, SyncSpeed = 5, Smooth = .5, CapX = 15, CapY = 1.5;
        [DataMember] public string Points = "";
        public ResponseCurve Copy() => (ResponseCurve)MemberwiseClone();
        public static readonly string[] Names = { "关闭", "线性", "经典", "自然", "同步", "幂函数", "跳变", "查找表" };
        public string Title => Names[(int)Kind];

        public float[] ParseTable()
        {
            if (string.IsNullOrWhiteSpace(Points) || Points.Length > 16384)
                throw new InvalidOperationException("查找表需要 2 至 257 对数值。");
            var rows = Points.Split(new[] { ';', '；', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();
            if (rows.Length < 2 || rows.Length > 257)
                throw new InvalidOperationException("查找表需要 2 至 257 个点。");
            var values = new float[rows.Length * 2];
            for (int i = 0; i < rows.Length; i++)
            {
                var fields = rows[i].Trim().Split(new[] { ',', '，', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length != 2 || !float.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                   !float.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
                   !(x > 0 && x <= 100000 && y > 0 && y <= 100000))
                    throw new InvalidOperationException("第 " + (i + 1) + " 个点需要两个正数，例如 10,1.2。");
                if (i > 0 && x <= values[i * 2 - 2])
                    throw new InvalidOperationException("查找表的输入速度必须严格递增。");
                values[i * 2] = x;
                values[i * 2 + 1] = y;
            }
            return values;
        }

        public void Normalize()
        {
            if (Kind != CurveKind.Table)
                Points = "";
            else
            {
                var floats = ParseTable();
                string F(int i) => floats[i].ToString("R", CultureInfo.InvariantCulture);
                Points = string.Join("; ", Enumerable.Range(0, floats.Length / 2).Select(i => F(i * 2) + "," + F(i * 2 + 1)));
            }
            if (Kind == CurveKind.Linear)
                ClassicPower = 2;
            if (Kind == CurveKind.Classic && ClassicPower == 2)
                Kind = CurveKind.Linear;
        }
        public void Check()
        {
            if (!Enum.IsDefined(typeof(CurveKind), Kind) || !Enum.IsDefined(typeof(LimitKind), Cap))
                throw new InvalidOperationException("无法识别曲线类型。");
            Tuning.CheckRange("起始速度", Threshold, 0, 100000);
            Tuning.CheckRange("起始倍率", OutputOffset, 0, 1000);
            Tuning.CheckRange("加速度", Rate, .00000001, 1000);
            Tuning.CheckRange("衰减率", Decay, .00000001, 1000);
            Tuning.CheckRange("伽马", Gamma, .00001, 100);
            Tuning.CheckRange("动力系数", Motivity, 1.000001, 1000);
            Tuning.CheckRange("经典指数", ClassicPower, 1.000001, 32);
            Tuning.CheckRange("缩放", Scale, .00000001, 10000);
            Tuning.CheckRange("幂指数", Power, .000001, 16);
            Tuning.CheckRange("渐近倍率", Limit, .00001, 1000);
            Tuning.CheckRange("同步速度", SyncSpeed, .000001, 100000);
            Tuning.CheckRange("平滑度", Smooth, 0, 1);
            Tuning.CheckRange("输入上限", CapX, 0, 100000);
            Tuning.CheckRange("输出上限", CapY, 0, 10000);
            bool classic = Kind == CurveKind.Classic || Kind == CurveKind.Linear;
            if ((Kind == CurveKind.Jump || ((classic || Kind == CurveKind.Power) && Cap == LimitKind.Both)) && (CapX <= 0 || CapY <= 0))
                throw new InvalidOperationException("此模式下输入速度和输出倍率均须大于 0。");
            if (classic && Cap != LimitKind.Output && CapX != 0 && CapX <= Threshold)
                throw new InvalidOperationException("输入上限应高于起始速度。");
            if (Kind == CurveKind.Power && Cap != LimitKind.Input && CapY != 0 && CapY <= OutputOffset)
                throw new InvalidOperationException("输出上限应高于起始倍率。");
            if (Kind == CurveKind.Table)
                ParseTable();
        }
    }

    // This object deliberately has no rotation, device identifier or profile name.
    // A tuning preset cannot overwrite a carefully measured sensor correction.
    [DataContract]
    internal sealed class Tuning
    {
        [DataMember] public ResponseCurve X = new ResponseCurve(), Y = new ResponseCurve();
        [DataMember] public bool Separate, Bypass, FixedInterval;
        [DataMember] public double OutputDpi = 1000, Yx = 1, Lr = 1, Ud = 1, Snap, MaxSpeed;
        [DataMember] public double DomainX = 1, DomainY = 1, RangeX = 1, RangeY = 1, Norm = 2;
        [DataMember] public double InputMs, ScaleMs, OutputMs;
        [DataMember] public int Dpi, Hz;
        [DataMember] public double MinMs = .0625, MaxMs = 100;
        public double Multiplier
        {
            get => OutputDpi / 1000; set => OutputDpi = value * 1000;
        }
        public string CurveName => Separate ? "X " + X.Title + " / Y " + Y.Title : X.Title;
        public Tuning Copy()
        {
            var t = (Tuning)MemberwiseClone();
            t.X = X.Copy();
            t.Y = Y.Copy();
            return t;
        }
        public static void CheckRange(string name, double value, double min, double max)
        {
            if (!(value >= min && value <= max))
                throw new InvalidOperationException(name + " 需在 " + min.ToString("G", CultureInfo.InvariantCulture) + " 至 " + max.ToString("G", CultureInfo.InvariantCulture) + " 之间。");
        }
        public void Check()
        {
            if (X == null || Y == null)
                throw new InvalidOperationException("缺少曲线数据。");
            CheckRange("灵敏度倍率", Multiplier, .01, 100);
            CheckRange("纵横比", Yx, .01, 100);
            CheckRange("向左倍率", Lr, .01, 100);
            CheckRange("向上倍率", Ud, .01, 100);
            CheckRange("角度吸附", Snap, 0, 45);
            CheckRange("速度上限", MaxSpeed, 0, 100000);
            CheckRange("X 输入权重", DomainX, .001, 1000);
            CheckRange("Y 输入权重", DomainY, .001, 1000);
            CheckRange("X 输出权重", RangeX, 0, 1000);
            CheckRange("Y 输出权重", RangeY, 0, 1000);
            CheckRange("距离范数", Norm, .1, 1000);
            CheckRange("输入平滑", InputMs, 0, 1000);
            CheckRange("倍率平滑", ScaleMs, 0, 1000);
            CheckRange("输出平滑", OutputMs, 0, 1000);
            CheckRange("设备 DPI", Dpi, 0, 100000);
            if (Dpi > 0 && Dpi < 50)
                throw new InvalidOperationException("设备 DPI 填 0 关闭归一化，或至少填 50。");
            CheckRange("回报率", Hz, 0, 16000);
            if (Hz > 0 && Hz < 10)
                throw new InvalidOperationException("回报率请填 0 或 10 至 16000 之间的整数。");
            if (FixedInterval && Hz == 0)
                throw new InvalidOperationException("使用固定间隔时请先填写实际回报率。");
            CheckRange("最短间隔", MinMs, .0001, 1000);
            CheckRange("最长间隔", MaxMs, .0001, 10000);
            if (MaxMs < MinMs || (!FixedInterval && Hz > 0 && 1000d / Hz > MaxMs))
                throw new InvalidOperationException("最长间隔不能小于最短间隔或设备回报周期。");
            X.Check();
            Y.Check();
        }
        public Tuning Canonical()
        {
            Check();
            var t = Copy();
            t.X.Normalize();
            t.Y.Normalize();
            return t;
        }
        public string Stamp()
        {
            using var data = new MemoryStream();
            new DataContractJsonSerializer(typeof(Tuning)).WriteObject(data, this);
            return Assets.Hash(data.ToArray());
        }

        public string DescribeChanges(Tuning before)
        {
            var lines = new List<string>();
            string F(double value) => value.ToString("G7", CultureInfo.InvariantCulture);
            void Diff(string label, double a, double b, string unit = "")
            {
                if (a != b)
                    lines.Add(label + "   " + F(a) + unit + " → " + F(b) + unit);
            }
            if (before.Bypass != Bypass)
                lines.Add(Bypass ? "暂停设备处理" : "重新启用设备处理");
            if (before.Separate != Separate)
                lines.Add(Separate ? "水平和垂直分别计算" : "改为按合成速度计算");
            void Curve(string label, ResponseCurve a, ResponseCurve b)
            {
                if (a.Kind != b.Kind)
                    lines.Add(label + "   " + a.Title + " → " + b.Title);
                if (b.Kind == CurveKind.Off)
                    return;
                if (a.Gain != b.Gain || a.Kind != b.Kind)
                    lines.Add(label + "定义   " + (b.Gain ? (b.Kind == CurveKind.Table ? "输出速度" : "增益") : "灵敏度"));
                switch (b.Kind)
                {
                    case CurveKind.Linear:
                    case CurveKind.Classic:
                        Diff(label + "加速度", a.Rate, b.Rate);
                        Diff(label + "指数", a.ClassicPower, b.ClassicPower);
                        Diff(label + "起始速度", a.Threshold, b.Threshold);
                        break;
                    case CurveKind.Natural:
                        Diff(label + "衰减率", a.Decay, b.Decay);
                        Diff(label + "起始速度", a.Threshold, b.Threshold);
                        Diff(label + "渐近倍率", a.Limit, b.Limit, "×");
                        break;
                    case CurveKind.Synchronous:
                        Diff(label + "同步速度", a.SyncSpeed, b.SyncSpeed);
                        Diff(label + "伽马", a.Gamma, b.Gamma);
                        Diff(label + "动力系数", a.Motivity, b.Motivity);
                        Diff(label + "平滑度", a.Smooth, b.Smooth);
                        break;
                    case CurveKind.Power:
                        Diff(label + "缩放", a.Scale, b.Scale);
                        Diff(label + "指数", a.Power, b.Power);
                        Diff(label + "起始倍率", a.OutputOffset, b.OutputOffset, "×");
                        break;
                    case CurveKind.Jump:
                        Diff(label + "平滑度", a.Smooth, b.Smooth);
                        break;
                    case CurveKind.Table:
                        if (a.Points != b.Points)
                            lines.Add(label + "查找表   " + b.ParseTable().Length / 2 + " 个点");
                        break;
                }
                if (b.Kind == CurveKind.Jump || b.Kind == CurveKind.Classic || b.Kind == CurveKind.Linear || b.Kind == CurveKind.Power)
                {
                    if (b.Kind != CurveKind.Jump && a.Cap != b.Cap)
                        lines.Add(label + "限制   " + (b.Cap == LimitKind.Output ? "输出" : b.Cap == LimitKind.Input ? "输入" : "双限"));
                    Diff(label + (b.Kind == CurveKind.Jump ? "跳变速度" : "输入上限"), a.CapX, b.CapX);
                    Diff(label + (b.Kind == CurveKind.Jump ? "跳变倍率" : "输出上限"), a.CapY, b.CapY, "×");
                }
            }
            Curve(Separate ? "X 轴" : "曲线", before.X, X);
            if (Separate)
                Curve("Y 轴", before.Y, Y);
            Diff("灵敏度", before.Multiplier, Multiplier, "×");
            Diff("纵横比", before.Yx, Yx, "×");
            Diff("向左", before.Lr, Lr, "×");
            Diff("向上", before.Ud, Ud, "×");
            Diff("角度吸附", before.Snap, Snap, "°");
            Diff("输入速度上限", before.MaxSpeed, MaxSpeed);
            Diff("X 输入权重", before.DomainX, DomainX);
            Diff("Y 输入权重", before.DomainY, DomainY);
            Diff("X 输出权重", before.RangeX, RangeX);
            Diff("Y 输出权重", before.RangeY, RangeY);
            Diff("距离范数", before.Norm, Norm);
            Diff("输入平滑", before.InputMs, InputMs, " ms");
            Diff("倍率平滑", before.ScaleMs, ScaleMs, " ms");
            Diff("输出平滑", before.OutputMs, OutputMs, " ms");
            Diff("设备 DPI", before.Dpi, Dpi);
            Diff("回报率", before.Hz, Hz, " Hz");
            if (before.FixedInterval != FixedInterval)
                lines.Add(FixedInterval ? "改为固定采样间隔" : "改为动态采样间隔");
            Diff("最短间隔", before.MinMs, MinMs, " ms");
            Diff("最长间隔", before.MaxMs, MaxMs, " ms");
            if (lines.Count == 0)
                lines.Add("将同步未启用的曲线参数。");
            return string.Join("\n", lines);
        }
        public string Summary()
        {
            return (Bypass ? "暂停处理" : "启用处理") + "   ·   " + CurveName + "   ·   " + Multiplier.ToString("0.####") + "×" +
                "   ·   Y/X " + Yx.ToString("0.####") + "\n吸附 " + Snap.ToString("0.###") + "°   ·   " +
                (Dpi == 0 ? "不归一化" : Dpi + " DPI") + "   ·   " + (Hz == 0 ? "自动回报率" : Hz + " Hz");
        }
    }

    [DataContract]
    internal sealed class TunePreset
    {
        [DataMember] public string Name;
        [DataMember] public Tuning Values;
    }
    [DataContract]
    internal sealed class TuneLibrary
    {
        [DataMember] public List<TunePreset> Items = new List<TunePreset>();
        public static TuneLibrary Load(string root)
        {
            var data = Disk.Read<TuneLibrary>(Path.Combine(root, "tuning.json")) ?? new TuneLibrary();
            data.Items = (data.Items ?? new List<TunePreset>()).Where(p =>
            {
                if (p?.Values == null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 28 || p.Name.Any(char.IsControl))
                    return false;
                try
                {
                    p.Values.Check();
                    return true;
                }
                catch (InvalidOperationException) { return false; }
            }).Take(16).ToList();
            return data;
        }
        public void Save(string root) => Disk.Store(Path.Combine(root, "tuning.json"), this);
    }
    internal interface ITuningBackend
    {
        Receipt ApplyTuning(string deviceId, string fingerprint, Tuning settings);
    }
}
