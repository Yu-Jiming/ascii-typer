using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AsciiTyper
{
    internal static class TypingEngine
    {
        private const uint InputKeyboard = 1;
        private const uint KeyUp = 0x0002;
        private const uint Unicode = 0x0004;
        private const ushort VkReturn = 0x0D;
        private const ushort VkTab = 0x09;
        private const ushort VkDelete = 0x2E;
        private static readonly int InputSize = Marshal.SizeOf(typeof(Input));

        internal static string Validate(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "请先输入要发送的文字。";

            for (int index = 0; index < text.Length; index++)
            {
                char character = text[index];
                if (character >= ' ' && character <= '~')
                    continue;

                if (character == '\r' || character == '\n' || character == '\t')
                    continue;

                string position = "第 " + (index + 1) + " 个字符";
                int code = char.IsSurrogatePair(text, index)
                    ? char.ConvertToUtf32(text, index) : (int)character;
                return position + "超出可打印 ASCII 范围（U+" + code.ToString("X4") + "）。";
            }
            return null;
        }

        internal static void Send(char character, bool compatible)
        {
            if (character == '\r' || character == '\n')
            {
                if (compatible)
                {
                    SendKeys.SendWait("{ENTER}");
                    return;
                }
                SendVirtualKey(VkReturn);
                return;
            }

            if (character == '\t')
            {
                if (compatible)
                {
                    SendKeys.SendWait("{TAB}");
                    return;
                }
                SendVirtualKey(VkTab);
                return;
            }

            if (character < ' ' || character > '~')
                throw new ArgumentOutOfRangeException("character", "只能发送可打印 ASCII 字符。");

            if (compatible)
            {
                SendKeys.SendWait(EscapeSendKeys(character));
                return;
            }

            SendUnicode(character);
        }

        internal static void SendDelete(int count, bool compatible)
        {
            for (int i = 0; i < count; i++)
            {
                if (compatible)
                    SendKeys.SendWait("{DELETE}");
                else
                    SendVirtualKey(VkDelete);
            }
        }

        private static void SendVirtualKey(ushort virtualKey)
        {
            Input down = new Input();
            down.Type = InputKeyboard;
            down.Data.Keyboard.VirtualKey = virtualKey;
            Input up = down;
            up.Data.Keyboard.Flags |= KeyUp;
            Input[] events = { down, up };
            uint sent = SendInput((uint)events.Length, events, InputSize);
            if (sent == events.Length)
                return;

            int error = Marshal.GetLastWin32Error();
            if (sent == 1)
            {
                // 首个事件已入队。仅补发释放，避免重复触发。
                SendInput(1, new Input[] { up }, InputSize);
            }
            string message = "Windows 未能发送完整的按键，请检查目标程序的权限。";
            throw new InvalidOperationException(message,
                error == 0 ? null : new Win32Exception(error));
        }

        private static void SendUnicode(char character)
        {
            Input down = new Input();
            down.Type = InputKeyboard;
            down.Data.Keyboard.ScanCode = character;
            down.Data.Keyboard.Flags = Unicode;
            Input up = down;
            up.Data.Keyboard.Flags |= KeyUp;
            Input[] events = { down, up };
            uint sent = SendInput((uint)events.Length, events, InputSize);
            if (sent == events.Length)
                return;

            int error = Marshal.GetLastWin32Error();
            if (sent == 1)
            {
                // 首个事件已入队。仅补发释放，避免重复输入同一字符。
                SendInput(1, new Input[] { up }, InputSize);
            }
            string message = "Windows 未能发送完整的按键，请检查目标程序的权限。";
            throw new InvalidOperationException(message,
                error == 0 ? null : new Win32Exception(error));
        }

        private static string EscapeSendKeys(char character)
        {
            // 加括号后，SendKeys 将修饰键、组合语法及两种括号解释为单个字符。
            if ("+^%~(){}[]".IndexOf(character) >= 0)
                return "{" + character + "}";
            return character.ToString();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public InputUnion Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public KeyboardInput Keyboard;
            // 原生 INPUT 联合的大小由较大的 MOUSEINPUT 决定。
            [FieldOffset(0)] public MouseInput Mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int X;
            public int Y;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
        private static extern uint SendInput(uint count, [In] Input[] inputs, int size);
    }
}
