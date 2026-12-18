using System;
using System.Runtime.InteropServices;

namespace LaptopPowerOverlay
{
    internal static class NativeMethods
    {
        public const int WmHotKey = 0x0312;
        public const int AltF12HotKeyId = 0x4C50;
        public const int FallbackHotKeyId = 0x4C51;
        public const uint ModAlt = 0x0001;
        public const uint ModControl = 0x0002;
        public const uint ModShift = 0x0004;
        public const uint ModNoRepeat = 0x4000;
        public const uint VirtualKeyF12 = 0x7B;
        public static readonly IntPtr HwndBroadcast = new IntPtr(0xFFFF);
        private static readonly IntPtr PerMonitorAwareV2 = new IntPtr(-4);
        private const int DwmUseImmersiveDarkModeBefore20H1 = 19;
        private const int DwmUseImmersiveDarkMode = 20;

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(
            IntPtr windowHandle,
            int id,
            uint modifiers,
            uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr windowHandle, int id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint RegisterWindowMessage(string messageName);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(
            IntPtr windowHandle,
            uint message,
            IntPtr wordParameter,
            IntPtr longParameter);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr iconHandle);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr windowHandle,
            int attribute,
            ref int attributeValue,
            int attributeSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDPIAware();

        public static void EnablePerMonitorDpiAwareness()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext(PerMonitorAwareV2))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try
                {
                    SetProcessDPIAware();
                }
                catch
                {
                    // Older Windows versions may not expose either API.
                }
            }
        }

        public static void EnableDarkTitleBar(IntPtr windowHandle)
        {
            try
            {
                int enabled = 1;
                int result = DwmSetWindowAttribute(
                    windowHandle,
                    DwmUseImmersiveDarkMode,
                    ref enabled,
                    sizeof(int));
                if (result != 0)
                {
                    DwmSetWindowAttribute(
                        windowHandle,
                        DwmUseImmersiveDarkModeBefore20H1,
                        ref enabled,
                        sizeof(int));
                }
            }
            catch
            {
                // Older Windows versions keep the system title bar color.
            }
        }

        public static double? GetPhysicalMemoryLoadPercentage()
        {
            try
            {
                MemoryStatusEx status = new MemoryStatusEx
                {
                    Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx))
                };
                if (!GlobalMemoryStatusEx(ref status))
                {
                    return null;
                }

                return Math.Max(0, Math.Min(100, status.MemoryLoad));
            }
            catch
            {
                return null;
            }
        }
    }
}
