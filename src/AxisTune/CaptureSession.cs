using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace AxisTune
{
    // Exists only while the user is actively measuring in the foreground.
    // Do not clip if another app already owns a restricted cursor rectangle.
    internal sealed class CaptureSession : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Area
        {
            public int L, T, R, B;
            public bool Same(Area r) => L == r.L && T == r.T && R == r.R && B == r.B;
        }
        [DllImport("user32.dll")]
        static extern bool GetClipCursor(out Area rect);
        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int metric);
        [DllImport("user32.dll")]
        static extern bool ClipCursor(ref Area rect);
        [DllImport("user32.dll", EntryPoint = "ClipCursor")]
        static extern bool ClearClip(IntPtr rect);

        readonly FrameworkElement target;
        Area applied;
        bool clipped;
        public CaptureSession(FrameworkElement chart) => target = chart;

        public bool Begin()
        {
            if (Window.GetWindow(target)?.IsActive != true || !target.IsVisible || target.ActualWidth < 64 || target.ActualHeight < 64)
                return false;
            var a = target.PointToScreen(new Point(9, 9));
            var b = target.PointToScreen(new Point(target.ActualWidth - 9, target.ActualHeight - 9));
            if (!Mouse.Capture(target, CaptureMode.Element))
                return false;
            target.Cursor = Cursors.None;
            try
            {
                if (GetClipCursor(out var current) && current.L == GetSystemMetrics(76) && current.T == GetSystemMetrics(77)
                    && current.R - current.L == GetSystemMetrics(78) && current.B - current.T == GetSystemMetrics(79))
                {
                    applied = new Area
                    {
                        L = Math.Max((int)a.X, current.L),
                        T = Math.Max((int)a.Y, current.T),
                        R = Math.Min((int)b.X, current.R),
                        B = Math.Min((int)b.Y, current.B)
                    };
                    if (applied.R - applied.L > 32 && applied.B - applied.T > 32)
                        clipped = ClipCursor(ref applied);
                }
                return true;
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (clipped)
            {
                clipped = false;
                if (!GetClipCursor(out var current) || current.Same(applied))
                    ClearClip(IntPtr.Zero);
            }
            target.Cursor = Cursors.Hand;
            if (Mouse.Captured == target)
                Mouse.Capture(null);
        }
    }
}
