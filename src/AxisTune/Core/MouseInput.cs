using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AxisTune.Core
{
    // Only foreground WM_INPUT packets. Never hooks, synthesizes or redirects mouse events.
    internal sealed class MouseInput : IDisposable
    {
        const int Input = 0xff, Change = 0xfe;
        const uint InputData = 0x10000003, Notify = 0x2000, Remove = 1, Absolute = 1;
        const uint HeaderBytes = 24, PacketBytes = 48;
        readonly HwndSource source;
        public bool Recording;
        public event Action<IntPtr, int, int> Delta;
        public event Action DevicesChanged;

        [StructLayout(LayoutKind.Sequential)]
        struct Registration
        {
            public ushort Page, Usage; public uint Flags; public IntPtr Target;
        }

        [StructLayout(LayoutKind.Explicit, Size = 48)]
        internal struct Packet
        {
            [FieldOffset(0)] public uint Kind;
            [FieldOffset(4)] public uint Size;
            [FieldOffset(8)] public IntPtr Device;
            [FieldOffset(24)] public ushort Flags;
            [FieldOffset(36)] public int X;
            [FieldOffset(40)] public int Y;
        }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(ref Registration device, uint count, uint size);
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetRawInputData(IntPtr input, uint command, out Packet packet, ref uint size, uint header);

        public MouseInput(IntPtr window)
        {
            if (IntPtr.Size != 8)
                throw new PlatformNotSupportedException();
            source = HwndSource.FromHwnd(window) ?? throw new InvalidOperationException("窗口尚未就绪。");
            var reg = new Registration { Page = 1, Usage = 2, Flags = Notify, Target = window };
            if (!RegisterRawInputDevices(ref reg, 1, (uint)Marshal.SizeOf<Registration>()))
                throw new Win32Exception();
            source.AddHook(Hook);
        }
        internal static bool IsMovement(Packet p) => p.Kind == 0 && p.Size >= PacketBytes && (p.Flags & Absolute) == 0 &&
            p.Device != IntPtr.Zero && (p.X != 0 || p.Y != 0);

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Change)
                DevicesChanged?.Invoke();
            if (msg == Input && Recording && wParam == IntPtr.Zero)
            {
                uint bytes = PacketBytes;
                if (GetRawInputData(lParam, InputData, out var p, ref bytes, HeaderBytes) == PacketBytes && IsMovement(p))
                    Delta?.Invoke(p.Device, p.X, p.Y);
            }
            // Leave the message unhandled so WPF calls DefWindowProc for RIM_INPUT cleanup.
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Recording = false;
            source.RemoveHook(Hook);
            var reg = new Registration { Page = 1, Usage = 2, Flags = Remove };
            RegisterRawInputDevices(ref reg, 1, (uint)Marshal.SizeOf<Registration>());
        }
    }
}
