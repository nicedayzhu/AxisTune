using AxisTune.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace AxisTune
{
    public sealed class Plot : FrameworkElement
    {
        internal Calibration Data;
        internal double Delta;
        internal bool Running;
        internal readonly MotionTrail Trail = new MotionTrail();
        Brush C(string name) => (Brush)FindResource(name);
        Pen Line(string id, double width = 1, bool dashed = false)
        {
            var pen = new Pen(C(id), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            if (dashed)
                pen.DashStyle = new DashStyle(new double[] { 4, 5 }, 0);
            return pen;
        }
        void Text(DrawingContext d, string text, double x, double y, string color, double px = 12, bool center = true, bool bold = false)
        {
            var t = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                px, C(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(t, new Point(Math.Round(x - (center ? t.Width / 2 : 0)), Math.Round(y - t.Height / 2)));
        }

        static void Poly(DrawingContext d, IEnumerable<Point> pts, Pen pen)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                bool first = true;
                foreach (var pt in pts)
                {
                    if (first)
                        ctx.BeginFigure(pt, false, false);
                    else
                        ctx.LineTo(pt, true, false);
                    first = false;
                }
            }
            g.Freeze();
            d.DrawGeometry(null, pen, g);
        }
        DrawingGroup gridDrawing, scaleDrawing;
        Size savedSize;
        double savedExtent, savedDpi;
        Brush savedTheme;
        void DrawGrid(DrawingContext d, double x, double y, double w, double h)
        {
            var theme = C("GridBg");
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (gridDrawing == null || savedSize != RenderSize || savedTheme != theme || savedDpi != dpi)
            {
                savedSize = RenderSize;
                savedTheme = theme;
                savedDpi = dpi;
                scaleDrawing = null;
                gridDrawing = new DrawingGroup();
                using (var context = gridDrawing.Open())
                {
                    var fine = Line("GridLine");
                    const int spacing = 36;
                    for (double i = x - spacing * Math.Floor(x / spacing); i < w; i += spacing)
                        if (i != x)
                            context.DrawLine(fine, new Point(i, 0), new Point(i, h));
                    for (double j = y - spacing * Math.Floor(y / spacing); j < h; j += spacing)
                        if (j != y)
                            context.DrawLine(fine, new Point(0, j), new Point(w, j));
                    var axis = Line("GridAxis", 1.2, true);
                    context.DrawLine(axis, new Point(12, y), new Point(w - 12, y));
                }
                gridDrawing.Freeze();
            }
            d.DrawDrawing(gridDrawing);
        }
        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40 || Data == null)
                return;
            double x = Math.Round(w / 2) + .5, y = Math.Round(h / 2) + .5;
            var rect = new Rect(.5, .5, Math.Max(1, w - 1), Math.Max(1, h - 1));
            d.DrawRoundedRectangle(C("GridBg"), Line("Line"), rect, 10, 10);
            d.PushClip(new RectangleGeometry(rect, 10, 10));
            DrawGrid(d, x, y, w, h);
            bool empty = Data.Strokes.Count == 0 && Data.Live.Count < 2;
            if (Running)
            {
                DrawMeter(d, x, y, w, h);
            }
            else if (empty && Math.Abs(Delta) < .05)
            {
                DrawMouse(d, x, y - 18);
                Text(d, "按平时的握姿，左右横移鼠标", x, y + 43, "Text", 15, true, true);
                Text(d, Data.Continuous ? "点击此处开始，右键暂停或按空格" : "点击此处开始，稳定后自动结束", x, y + 68, "Subtle", 13);
            }
            else
            {
                d.DrawLine(Line("GridAxis", 1, true), new Point(x, 12), new Point(x, h - 12));
                var l = Data.Strokes;
                double slope = Data.Result?.Residual ?? 0;
                int from = Math.Max(0, l.Count - 8);
                // Normalized passes have equal horizontal span, not equal vector length.
                // Fit the measured and rotated envelopes using a single undistorted scale.
                double maxX = .5, maxY = .5 * Math.Abs(Math.Sin((slope + Delta) * Math.PI / 180));
                for (int k = from; k < l.Count; k++)
                    foreach (var p in l[k].Path)
                    {
                        var q = Angles.Rotate(p, Delta);
                        maxX = Math.Max(maxX, Math.Abs(q.X));
                        maxY = Math.Max(maxY, Math.Max(Math.Abs(p.Y), Math.Abs(q.Y)));
                    }
                double size = Math.Min(w * .44 / maxX, (h - 40) * .46 / Math.Max(.015, maxY));
                if (empty)
                {
                    DrawSlope(d, x, y, size, Delta, "Blue", 2.2);
                    Text(d, "角度示意", x, h - 19, "Subtle");
                }
                else
                {
                    for (int k = from; k < l.Count; k++)
                    {
                        var path = l[k].Path;
                        d.PushOpacity(k == l.Count - 1 ? .8 : .31);
                        Poly(d, path.Select(p => new Point(x + p.X * size, y + p.Y * size)), Line("Subtle", 1.45));
                        d.Pop();
                        if (Math.Abs(Delta) >= .05)
                        {
                            d.PushOpacity(k == l.Count - 1 ? .92 : .34);
                            Poly(d, path.Select(p => Angles.Rotate(p, Delta)).Select(p => new Point(x + p.X * size, y + p.Y * size)), Line("Blue", 1.65));
                            d.Pop();
                        }
                    }
                    if (l.Count != 0)
                    {
                        double residual = slope + Delta;
                        DrawSlope(d, x, y, size, residual, Math.Abs(Delta) < .05 ? "Subtle" : "Blue", 1.7);
                    }
                }
                d.DrawEllipse(C("Surface"), Line("Blue", 2), new Point(x, y), 4, 4);
            }
            d.Pop();
        }
        void DrawMouse(DrawingContext d, double x, double y)
        {
            d.DrawRoundedRectangle(C("GridBg"), null, new Rect(x - 51, y - 24, 102, 56), 14, 14);
            var line = Line("Blue", 2.3);
            var mouse = new Rect(x - 18, y - 27, 36, 55);
            d.DrawRoundedRectangle(C("Tint"), line, mouse, 18, 18);
            d.DrawRoundedRectangle(C("Blue"), null, new Rect(x - 2.25, y - 16, 4.5, 11), 2.25, 2.25);
            foreach (int dir in new[] { -1, 1 })
            {
                var start = new Point(x + dir * 38, y);
                var end = new Point(x + dir * 88, y);
                d.DrawLine(line, start, end);
                Poly(d, new[] { new Point(end.X - dir * 8, end.Y - 7), end, new Point(end.X - dir * 8, end.Y + 7) }, line);
            }
        }
        void DrawMeter(DrawingContext d, double x, double y, double w, double h)
        {
            var unit = Math.Min(w * .90, Math.Max(50, (h - 103) / .34));
            double mid = y - 6;
            var needle = Line("Blue", 2.7);
            var scaleWidth = Math.Min(400, w - 72);
            double baseY = h - 34;
            double tiltAbs = Math.Abs(Trail.Dial);
            // Hysteresis keeps the scale steady near 15 degrees.
            double extent = tiltAbs > 16 || (savedExtent == 45 && tiltAbs > 13) ? 45 : 15;
            if (scaleDrawing == null || savedExtent != extent)
            {
                savedExtent = extent;
                scaleDrawing = new DrawingGroup();
                var track = Line("Muted", 1);
                using (var layer = scaleDrawing.Open())
                {
                    double step = scaleWidth / 30;
                    layer.DrawRoundedRectangle(C("GridBg"), null, new Rect(x - scaleWidth / 2 - 21, h - 51, scaleWidth + 42, 50), 8, 8);
                    for (int i = -15; i <= 15; i++)
                    {
                        double tx = x + i * step;
                        double len = (i % 5 == 0) ? 10 : 4;
                        layer.DrawLine(i == 0 ? Line("Ok", 2) : track, new Point(tx, baseY), new Point(tx, baseY + len));
                        if (i % 5 == 0)
                            Text(layer, (i * extent / 15).ToString("0") + "°", tx, baseY + 21, i == 0 ? "Ok" : "Subtle", 11);
                    }
                }
                scaleDrawing.Freeze();
            }
            d.DrawDrawing(scaleDrawing);
            double pos = x + Math.Min(1, Math.Max(-1, Trail.Dial / extent)) * scaleWidth / 2;
            d.DrawLine(needle, new Point(pos, baseY - 4), new Point(pos, baseY + 10));
            d.DrawEllipse(C("Blue"), null, new Point(pos, baseY - 5), 3.5, 3.5);
            if (Trail.Count == 0)
            {
                Text(d, "现在开始左右横移", x, y - 27, "Text", 15, true, true);
                Text(d, "右键或空格暂停", x, y + 26, "Subtle", 13);
                return;
            }
            var blue = C("Blue");
            var p1 = Line("Blue", 2.25);
            Point ToPoint(int index)
            {
                var point = Trail.Relative(Trail.At(index));
                return new Point(x + point.X * unit, mid + point.Y * unit);
            }
            // Bounded time buckets keep the trail the same length on 125 and 8000 Hz mice.
            int from = 0;
            for (int band = 0; band < 8 && from < Trail.Count - 1; band++)
            {
                long end = Trail.Now - MotionTrail.Lifetime + (band + 1) * MotionTrail.Lifetime / 8;
                int to = from;
                while (to < Trail.Count - 1 && Trail.At(to + 1).Time <= end)
                    to++;
                if (to == from)
                    continue;
                var g = new StreamGeometry();
                using (var path = g.Open())
                {
                    path.BeginFigure(ToPoint(from), false, false);
                    for (int k = from + 1; k <= to; k++)
                        path.LineTo(ToPoint(k), true, false);
                }
                g.Freeze();
                d.PushOpacity(.10 + band * .125);
                d.DrawGeometry(null, p1, g);
                d.Pop();
                from = to;
            }
            var head = ToPoint(Trail.Count - 1);
            d.PushOpacity(.15);
            d.DrawEllipse(blue, null, head, 12, 12);
            d.Pop();
            d.DrawEllipse(blue, Line("Surface", 1.5), head, 5.3, 5.3);
            string tilt = Trail.Dial.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°";
            d.DrawRoundedRectangle(C("Surface"), Line("Line"), new Rect(12, 12, 125, 30), 7, 7);
            Text(d, "实时倾角", 22, 27, "Subtle", 12, false);
            Text(d, tilt, 103, 27, "Blue", 14, true, true);
        }
        void DrawSlope(DrawingContext d, double x, double y, double scale, double angle, string name, double thickness)
        {
            var v = Angles.Rotate(new Sample(scale * .48, 0), angle);
            var a = new Point(x - v.X, y - v.Y);
            var b = new Point(x + v.X, y + v.Y);
            d.DrawLine(Line(name, thickness), a, b);
            d.DrawEllipse(C(name), null, a, 3.4, 3.4);
            d.DrawEllipse(C(name), null, b, 3.4, 3.4);
        }
    }
}
