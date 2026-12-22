using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AxisTune.Core
{
    internal static class Angles
    {
        public const double Limit = 45;
        public static bool Valid(double angle) => angle >= -Limit && angle <= Limit;
        public static double Round(double a) => Math.Round(a, 1, MidpointRounding.AwayFromZero);
        public static string Number(double a) => Round(a).ToString("0.0", CultureInfo.InvariantCulture);
        public static string Label(double a) => Number(a) + "°";
        public static string CurrentLabel(double a) => a.ToString("0.0####", CultureInfo.InvariantCulture) + "°";
        public static bool TryParse(string input, out double angle)
        {
            string s = (input ?? "").Trim().TrimEnd('°').Trim().Replace('−', '-').Replace('－', '-').Replace('。', '.').Replace(',', '.');
            if (!double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                                 CultureInfo.InvariantCulture, out angle) || !Valid(angle))
                return false;
            angle = Round(angle);
            return true;
        }

        // Raw Input uses screen coordinates, with +Y pointing downwards.
        public static Sample Rotate(Sample p, double degrees)
        {
            double a = degrees * Math.PI / 180;
            return new Sample(p.X * Math.Cos(a) - p.Y * Math.Sin(a), p.X * Math.Sin(a) + p.Y * Math.Cos(a));
        }
    }

    internal readonly struct Sample
    {
        public readonly double X, Y;
        public Sample(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    internal enum Issue
    {
        None, TooShort, TooSteep, Uneven, Noise
    }

    internal sealed class Stroke
    {
        public double Angle;
        public bool Right;
        public double Width;
        public Sample[] Path;
    }

    internal sealed class Estimate
    {
        public double Residual, Spread;
        public int Accepted;
        public bool Stable, Bidirectional;
        public double Correction(double baseline) => Angles.Round(baseline - Residual);
    }

    internal sealed class Calibration
    {
        public const int Goal = 6, MaxSwipes = 12, IdleMs = 280;
        const int MinSpan = 120;
        readonly List<Sample> points = new List<Sample>(2048);
        readonly List<Stroke> strokes = new List<Stroke>();
        public IReadOnlyList<Stroke> Strokes => strokes;
        public IReadOnlyList<Sample> Live => points;
        public Estimate Result
        {
            get; private set;
        }
        public Issue LastIssue
        {
            get; private set;
        }
        public int Rejected
        {
            get; private set;
        }
        public const int History = 36;
        public bool Continuous
        {
            get; set;
        }
        public int Total
        {
            get; private set;
        }
        public long Packets
        {
            get; private set;
        }
        public bool Done => !Continuous && (strokes.Count >= MaxSwipes ||
            (strokes.Count >= Goal && Result != null && Result.Stable && Result.Accepted >= Goal - 1));
        int sign, extreme;
        long lastMove;

        public void Clear()
        {
            points.Clear();
            strokes.Clear();
            Result = null;
            LastIssue = Issue.None;
            Rejected = sign = extreme = Total = 0;
            Packets = 0;
            lastMove = 0;
        }

        public void Move(int dx, int dy, long milliseconds)
        {
            if (Done || (dx == 0 && dy == 0))
                return;
            if (dx < -32767 || dx > 32767 || dy < -32767 || dy > 32767)
            {
                ResetStroke();
                LastIssue = Issue.Noise;
                Rejected++;
                return;
            }
            Idle(milliseconds);
            if (Done)
                return;
            Packets++;
            lastMove = milliseconds;
            if (points.Count == 0)
                points.Add(new Sample(0, 0));
            var prev = points[points.Count - 1];
            var next = new Sample(prev.X + dx, prev.Y + dy);
            points.Add(next);
            if (sign == 0 && Math.Abs(next.X - points[0].X) >= 6)
            {
                sign = Math.Sign(next.X - points[0].X);
                extreme = points.Count - 1;
            }
            if (sign != 0)
            {
                if (sign * (next.X - points[extreme].X) >= 0)
                    extreme = points.Count - 1;
                double span = Math.Abs(points[extreme].X - points[0].X);
                double reversal = Math.Min(84, Math.Max(12, span * 0.06));
                if (sign * (points[extreme].X - next.X) >= reversal)
                {
                    Accept(extreme);
                    if (Done)
                    {
                        ResetStroke();
                        return;
                    }
                    // Preserve the movement after the turning point for the next pass.
                    points.RemoveRange(0, extreme);
                    sign = -sign;
                    extreme = points.Count - 1;
                }
            }
            if (points.Count >= 8192)
            {
                var reduced = new List<Sample>(4100);
                int kept = 0;
                for (int i = 0; i < points.Count; i++)
                {
                    if ((i & 1) != 0 && i != extreme && i != points.Count - 1)
                        continue;
                    if (i == extreme)
                        kept = reduced.Count;
                    reduced.Add(points[i]);
                }
                points.Clear();
                points.AddRange(reduced);
                extreme = kept;
            }
        }

        public void Idle(long now)
        {
            if (points.Count > 1 && now - lastMove >= IdleMs)
                Finish();
        }
        public void Finish()
        {
            if (points.Count > 1 && !Done)
                Accept(extreme > 0 ? extreme : points.Count - 1);
            ResetStroke();
        }
        void ResetStroke()
        {
            points.Clear();
            sign = extreme = 0;
        }

        void Accept(int end)
        {
            LastIssue = Fit(points, end, out Stroke stroke);
            if (LastIssue != Issue.None)
            {
                Rejected++;
                return;
            }
            Total++;
            if (strokes.Count == History)
                strokes.RemoveAt(0);
            strokes.Add(stroke);
            Result = EstimateAngle(strokes);
        }

        // Sample by horizontal distance rather than report count. Slow turns and
        // high-polling-rate devices should not dominate a least-squares fit.
        internal static Issue Fit(IReadOnlyList<Sample> raw, int end, out Stroke stroke)
        {
            stroke = null;
            if (end < 3 || end >= raw.Count)
                return Issue.TooShort;
            double x0 = raw[0].X, y0 = raw[0].Y, dx = raw[end].X - x0, dy = raw[end].Y - y0;
            double width = Math.Abs(dx);
            if (width < MinSpan)
                return Math.Abs(dy) > MinSpan ? Issue.TooSteep : Issue.TooShort;
            if (Math.Abs(dy) > width * 1.12)
                return Issue.TooSteep;

            const int bins = 65;
            var path = new Sample[bins];
            int at = 1;
            double back = 0;
            for (int i = 1; i <= end; i++)
                back += Math.Max(0, Math.Sign(dx) * (raw[i - 1].X - raw[i].X));
            if (back > width * 0.12)
                return Issue.Uneven;
            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            int n = 0;
            for (int j = 0; j < bins; j++)
            {
                double t = j / (bins - 1.0);
                while (at < end && (raw[at].X - x0) / dx < t)
                    at++;
                var a = raw[at - 1];
                var b = raw[at];
                double f = b.X == a.X ? 0 : Math.Max(0, Math.Min(1, (x0 + t * dx - a.X) / (b.X - a.X)));
                double x = (t - 0.5) * Math.Sign(dx), y = (a.Y + f * (b.Y - a.Y) - y0) / width;
                path[j] = new Sample(x, y);
                if (j < 5 || j >= bins - 5)
                    continue;
                sx += x;
                sy += y;
                sxx += x * x;
                sxy += x * y;
                n++;
            }
            double slope = (n * sxy - sx * sy) / (n * sxx - sx * sx), intercept = (sy - slope * sx) / n;
            double error = 0;
            for (int i = 0; i < bins; i++)
            {
                var p = path[i];
                path[i] = new Sample(p.X, p.Y - intercept);
                double delta = path[i].Y - p.X * slope;
                error += delta * delta;
            }
            if (Math.Sqrt(error / bins) > 0.065 || Math.Abs(slope - dy / dx) > 0.17)
                return Issue.Uneven;
            if (Math.Abs(slope) > 1.0)
                return Issue.TooSteep;
            stroke = new Stroke { Angle = Math.Atan(slope) * 180 / Math.PI, Right = dx > 0, Width = width, Path = path };
            return Issue.None;
        }

        static double Median(IEnumerable<double> source)
        {
            var a = source.OrderBy(x => x).ToArray();
            return (a[(a.Length - 1) / 2] + a[a.Length / 2]) / 2;
        }
        internal static Estimate EstimateAngle(IReadOnlyList<Stroke> passes)
        {
            if (passes.Count == 0)
                return null;
            double median = Median(passes.Select(s => s.Angle));
            double mad = Median(passes.Select(s => Math.Abs(s.Angle - median)));
            var ok = passes.Where(s => Math.Abs(s.Angle - median) <= Math.Max(1.75, 2.8 * mad)).ToList();
            var a = ok.Where(s => s.Right).ToList();
            var b = ok.Where(s => !s.Right).ToList();
            bool both = a.Count != 0 && b.Count != 0;
            double right = both ? Median(a.Select(s => s.Angle)) : median;
            double left = both ? Median(b.Select(s => s.Angle)) : median;
            double center = (right + left) / 2;
            double spread = Math.Sqrt(ok.Average(s => Math.Pow(center - s.Angle, 2)));
            return new Estimate
            {
                Residual = center,
                Spread = spread,
                Accepted = ok.Count,
                Bidirectional = both,
                Stable = passes.Count >= Goal && a.Count >= 2 && b.Count >= 2 &&
                       ok.Count >= Goal - 1 && ok.Count * 4 >= passes.Count * 3 &&
                       Math.Abs(left - right) <= 3.0 && spread <= 1.8
            };
        }
    }
}
