using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AxisTune.Core;

namespace AxisTune
{
    // Mouse input speed is expressed as raw counts per ms, even if normalization is enabled.
    // The dashed reference line represents unmodified motion. Both axes use the same scale.
    public sealed class CurvePlot : FrameworkElement
    {
        const int N = CurveSamples.Steps;
        readonly double[] horizontal = new double[N + 1], vertical = new double[N + 1];
        CurveSamples data;
        PlotMetric metric;
        bool reverse, split;
        int hover = -1;
        Rect plot;
        double bottom, top;
        internal event Action<string> Readout;
        internal bool Split => split;

        internal void Set(CurveSamples samples, PlotMetric next, bool negative)
        {
            data = samples;
            reverse = negative;
            metric = next;
            split = false;
            if (data != null)
            {
                double lo = metric == PlotMetric.Velocity ? 0 : 1;
                double hi = metric == PlotMetric.Velocity ? data.Width : 1;
                for (int i = 0; i <= N; i++)
                {
                    double x = horizontal[i] = samples.Value(metric, i, false, reverse);
                    double y = vertical[i] = samples.Value(metric, i, true, reverse);
                    if (Math.Abs(x - y) > .00001)
                        split = true;
                    lo = Math.Min(lo, Math.Min(x, y));
                    hi = Math.Max(hi, Math.Max(x, y));
                }
                double pad = Math.Max((hi - lo) * .12, .1);
                var step = Nice(Math.Max((hi - lo + pad * 2) / 5, .1));
                bottom = Math.Floor((lo - pad) / step) * step;
                if (lo >= 0 && (bottom < 0 || metric == PlotMetric.Velocity))
                    bottom = 0;
                top = Math.Ceiling((hi + pad) / step) * step;
            }
            UpdateReadout();
            InvalidateVisual();
        }
        static double Nice(double amount)
        {
            double decade = Math.Pow(10, Math.Floor(Math.Log10(amount)));
            double u = amount / decade;
            return (u <= 1 ? 1 : u <= 2 ? 2 : u <= 2.5 ? 2.5 : u <= 5 ? 5 : 10) * decade;
        }
        static string F(double v) => v.ToString(Math.Abs(v) >= 10000 ? "0.##E+0" : "0.###", CultureInfo.InvariantCulture);
        Brush ColorFor(string name) => (Brush)FindResource(name);
        void Label(DrawingContext dc, string value, double x, double y, double anchor = .5)
        {
            var t = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI, Microsoft YaHei UI"), 12, ColorFor("Subtle"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(t, new Point(Math.Round(x - t.Width * anchor), Math.Round(y - t.Height / 2)));
        }
        double Px(int i) => plot.Left + plot.Width * i / N;
        double Py(double y) => plot.Bottom - (y - bottom) * plot.Height / (top - bottom);
        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);
            if (ActualWidth < 160 || ActualHeight < 100)
                return;
            d.DrawRoundedRectangle(ColorFor("GridBg"), null, new Rect(RenderSize), 9, 9);
            if (data == null)
            {
                Label(d, "请检查参数后再预览", ActualWidth / 2, ActualHeight / 2);
                return;
            }
            plot = new Rect(57, 21, ActualWidth - 86, ActualHeight - 58);
            var grid = new Pen(ColorFor("GridLine"), 1);
            double step = Nice((top - bottom) / 6);
            for (double y = bottom; y <= top + step * .001; y += step)
            {
                d.DrawLine(grid, new Point(plot.Left, Py(y)), new Point(plot.Right, Py(y)));
                Label(d, F(y), plot.Left - 10, Py(y), 1);
            }
            for (int i = 0; i <= 5; i++)
            {
                double x = Px(i * N / 5);
                d.DrawLine(grid, new Point(x, plot.Top), new Point(x, plot.Bottom));
                Label(d, F(data.Width * i / 5), x, plot.Bottom + 17);
            }
            var reference = new Pen(ColorFor("Ghost"), 1.4) { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) };
            d.DrawLine(reference, new Point(plot.Left, Py(metric == PlotMetric.Velocity ? 0 : 1)),
                new Point(plot.Right, Py(metric == PlotMetric.Velocity ? data.Width : 1)));
            void DrawSeries(double[] values, string color)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(Px(0), Py(values[0])), false, false);
                    for (int i = 1; i <= N; i++)
                        c.LineTo(new Point(Px(i), Py(values[i])), true, true);
                }
                g.Freeze();
                d.DrawGeometry(null, new Pen(ColorFor(color), 2.4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
                if (hover >= 0)
                    d.DrawEllipse(ColorFor(color), new Pen(ColorFor("Surface"), 1.8), new Point(Px(hover), Py(values[hover])), 4.7, 4.7);
            }
            if (hover >= 0)
                d.DrawLine(new Pen(ColorFor("GridAxis"), 1), new Point(Px(hover), plot.Top), new Point(Px(hover), plot.Bottom));
            if (split)
                DrawSeries(vertical, "Ok");
            DrawSeries(horizontal, "Blue");
        }
        void UpdateReadout()
        {
            if (data == null)
            {
                Readout?.Invoke("");
                return;
            }
            int i = hover < 0 ? N / 2 : hover;
            string suffix = metric == PlotMetric.Velocity ? "" : "×";
            string lines = split ? (reverse ? "左 " : "右 ") + F(horizontal[i]) + suffix + "    " + (reverse ? "上 " : "下 ") + F(vertical[i]) + suffix :
                (metric == PlotMetric.Velocity ? "输出 " : metric == PlotMetric.Gain ? "增益 " : "倍率 ") + F(horizontal[i]) + suffix;
            Readout?.Invoke("输入 " + F(i * data.Width / N) + " counts/ms      " + lines);
        }
        void PointAt(int index)
        {
            if (hover == index)
                return;
            hover = index;
            UpdateReadout();
            InvalidateVisual();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (data == null || plot.Width <= 0)
                return;
            PointAt((int)Math.Round(N * Math.Min(1, Math.Max(0, (e.GetPosition(this).X - plot.Left) / plot.Width))));
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            PointAt(-1);
        }
    }
}
