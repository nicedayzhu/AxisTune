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
            var fine = Line("GridLine");
            const int spacing = 36;
            for (double i = x - spacing * Math.Floor(x / spacing); i < w; i += spacing)
                if (i != x)
                    d.DrawLine(fine, new Point(i, 0), new Point(i, h));
            for (double j = y - spacing * Math.Floor(y / spacing); j < h; j += spacing)
                if (j != y)
                    d.DrawLine(fine, new Point(0, j), new Point(w, j));
            bool empty = Data.Strokes.Count == 0 && Data.Live.Count < 2;
            var axis = Line("GridAxis", 1.2, true);
            d.DrawLine(axis, new Point(12, y), new Point(w - 12, y));
            if (empty && !Running && Math.Abs(Delta) < .05)
            {
                DrawMouse(d, x, y - 18);
                Text(d, "按平时的握姿，左右横移鼠标", x, y + 43, "Text", 15, true, true);
                Text(d, "来回 3 次，无需按住鼠标键", x, y + 68, "Subtle", 13);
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
                    if (Running)
                    {
                        Text(d, "现在开始左右横移", x, y - 30, "Subtle", 15, true, true);
                        Text(d, "移动会自动记录", x, y + 32, "Muted", 13);
                    }
                    else
                    {
                        DrawSlope(d, x, y, size, Delta, "Blue", 2.2);
                        Text(d, "角度示意", x, h - 19, "Subtle");
                    }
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
                    if (Running && Data.Live.Count > 1)
                        DrawLive(d, x, y, size);
                    if (l.Count != 0 && !Running)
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
        void DrawLive(DrawingContext d, double x, double y, double scale)
        {
            var l = Data.Live;
            int n = l.Count;
            if (n < 2)
                return;
            double cx = (l[0].X + l[n - 1].X) / 2, cy = (l[0].Y + l[n - 1].Y) / 2;
            double factor = scale / Math.Max(360, Math.Abs(l[n - 1].X - l[0].X));
            var pts = new List<Point>();
            for (int i = 0; i < n; i += Math.Max(1, n / 300))
                pts.Add(new Point(x + (l[i].X - cx) * factor, y + (l[i].Y - cy) * factor));
            Poly(d, pts, Line("Blue", 2));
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
