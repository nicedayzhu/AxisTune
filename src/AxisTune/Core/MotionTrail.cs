using System;
using System.Collections.Generic;

namespace AxisTune.Core
{
    // Display only. The calibration fitter always receives the original unfiltered packets.
    internal sealed class MotionTrail
    {
        internal readonly struct Mark
        {
            public readonly double X, Y;
            public readonly long Time;
            public Mark(double x, double y, long time)
            {
                X = x;
                Y = y;
                Time = time;
            }
        }
        const int Capacity = 512;
        public const int Lifetime = 760;
        readonly Mark[] ring = new Mark[Capacity];
        int start, size, lastPass;
        double x, y, originX, originY, span, targetSpan, dial;
        long latest, previous;
        public int Count => size;
        public long Now
        {
            get; private set;
        }
        public double Dial => dial;
        public double Span => span;
        public Mark At(int index) => ring[(start + index) % Capacity];
        public Sample Relative(Mark point) => new Sample((point.X - originX) / span, (point.Y - originY) / span);
        public void Reset()
        {
            start = size = lastPass = 0;
            x = y = originX = originY = dial = 0;
            latest = previous = Now = 0;
            targetSpan = span = 2400;
        }
        public MotionTrail() => Reset();
        public void Receive(int dx, int dy, long ms)
        {
            if (dx < -32767 || dx > 32767 || dy < -32767 || dy > 32767)
                return;
            if (size == 0)
                Push(new Mark(x, y, ms - 2));
            x += dx;
            y += dy;
            // Merge reports within each two-millisecond bucket, keeping the exact final location.
            if (size > 1 && At(size - 1).Time / 2 == ms / 2)
                ring[(start + size - 1) % Capacity] = new Mark(x, y, ms);
            else
                Push(new Mark(x, y, ms));
            latest = ms;
        }
        void Push(Mark m)
        {
            if (size == Capacity)
            {
                start = (start + 1) % Capacity;
                size--;
            }
            ring[(start + size++) % Capacity] = m;
        }
        public bool Frame(long ms, Calibration session)
        {
            double dt = Math.Max(0, Math.Min(70, ms - previous));
            previous = Now = ms;
            bool changed = false;
            while (size > 1 && ms - At(0).Time > Lifetime)
            {
                start = (start + 1) % Capacity;
                size--;
                changed = true;
            }
            if (lastPass != session.Total && session.Strokes.Count > 0)
            {
                lastPass = session.Total;
                var passes = session.Strokes;
                int n = Math.Min(5, passes.Count);
                double avg = 0;
                for (int i = passes.Count - n; i < passes.Count; i++)
                    avg += passes[i].Width;
                targetSpan = Math.Max(350, Math.Min(80000, avg / n * 1.32));
            }
            double angle = session.Result?.Residual ?? 0;
            IReadOnlyList<Sample> live = session.Live;
            if (live.Count >= 4)
            {
                double dx = live[live.Count - 1].X - live[0].X;
                double dy = live[live.Count - 1].Y - live[0].Y;
                // Start adapting during the first long pass on high-DPI mice.
                if (session.Total == 0)
                    targetSpan = Math.Max(targetSpan, Math.Min(80000, Math.Abs(dx) * 1.32));
                if (Math.Abs(dx) >= 85 && Math.Abs(dy) < Math.Abs(dx) * 1.2)
                    angle = Math.Atan(dy / dx) * 180 / Math.PI;
            }
            double oldAngle = dial, oldSpan = span;
            dial += (angle - dial) * (1 - Math.Exp(-dt / 55));
            span += (targetSpan - span) * (1 - Math.Exp(-dt / (targetSpan > span ? 110 : 240)));
            if (Math.Abs(angle - dial) < .005)
                dial = angle;
            if (Math.Abs(targetSpan - span) < .05)
                span = targetSpan;
            // Pan only on reaching the working edge. A reversal never restarts the path.
            double ox = originX, oy = originY;
            originX = Math.Max(x - .42 * span, Math.Min(x + .42 * span, originX));
            originY = Math.Max(y - .155 * span, Math.Min(y + .155 * span, originY));
            return changed || oldAngle != dial || oldSpan != span || ox != originX || oy != originY ||
                (size > 1 && ms - latest <= Lifetime);
        }
    }
}
