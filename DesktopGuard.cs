using System;
using System.Runtime.InteropServices;

namespace AsciiTyper
{
    internal static class DesktopGuard
    {
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModNoRepeat = 0x4000;
        private const uint GaRoot = 2;
        private const uint GuiInMoveSize = 0x0002;
        private const uint GuiInMenuMode = 0x0004;
        private const uint GuiSystemMenuMode = 0x0008;
        private const uint GuiPopupMenuMode = 0x0010;
        private const uint BusyFlags = GuiInMoveSize | GuiInMenuMode | GuiSystemMenuMode | GuiPopupMenuMode;

        // Shift、Ctrl、Alt 和 Windows 键的左右虚拟键码。
        private static readonly int[] ModifierKeys = { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C };
        private static readonly uint OwnProcessId = GetCurrentProcessId();
        private static readonly uint GuiInfoSize = (uint)Marshal.SizeOf(typeof(GuiThreadInfo));

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public uint Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int CaretLeft, CaretTop, CaretRight, CaretBottom;
        }

        internal static bool Register(IntPtr handle, int id, uint vk)
        {
            return RegisterHotKey(handle, id, ModControl | ModAlt | ModNoRepeat, vk);
        }

        internal static void Unregister(IntPtr handle, int id)
        {
            UnregisterHotKey(handle, id);
        }

        internal static bool ModifiersReleased()
        {
            foreach (int key in ModifierKeys)
            {
                if (GetAsyncKeyState(key) < 0)
                    return false;
            }
            return true;
        }

        internal static bool TryCaptureTarget(IntPtr ownWindow, out IntPtr top, out IntPtr focus)
        {
            top = IntPtr.Zero;
            focus = IntPtr.Zero;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == ownWindow)
                return false;

            uint process;
            uint thread = GetWindowThreadProcessId(foreground, out process);
            if (thread == 0 || process == OwnProcessId)
                return false;

            GuiThreadInfo info = new GuiThreadInfo { Size = GuiInfoSize };
            if (!GetGUIThreadInfo(thread, ref info) || (info.Flags & BusyFlags) != 0 ||
                info.Active != foreground || info.Focus == IntPtr.Zero)
                return false;

            // 输入控件可由嵌入的子进程创建，因此按窗口层级确认归属。
            if (GetAncestor(info.Focus, GaRoot) != foreground ||
                GetWindowThreadProcessId(info.Focus, out process) == 0 || process == OwnProcessId ||
                GetForegroundWindow() != foreground)
                return false;

            top = foreground;
            focus = info.Focus;
            return true;
        }

        internal static bool IsSameTarget(IntPtr top, IntPtr focus)
        {
            IntPtr currentTop, currentFocus;
            return TryCaptureTarget(IntPtr.Zero, out currentTop, out currentFocus) &&
                   currentTop == top && currentFocus == focus;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern uint GetCurrentProcessId();

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    }
}
