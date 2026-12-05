using System;
using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using AsciiTyper;

internal class EngineCheck
{
    [DllImport("user32.dll")]
    private static extern int ToUnicode(uint key, uint scan, byte[] state,
        [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder result, int size, uint flags);

    [STAThread]
    private static int Main()
    {
        try { Check(); return 0; }
        catch (Exception error)
        {
            while (error != null)
            {
                Console.WriteLine(error.GetType().Name + ": " + error.Message);
                error = error.InnerException;
            }
            return 1;
        }
    }

    private static void Check()
    {
        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var input = typeof(TypingEngine).GetNestedType("Input", BindingFlags.NonPublic);
        int size = Marshal.SizeOf(input);
        int offset = Marshal.OffsetOf(input, "Data").ToInt32();
        if (size != (IntPtr.Size == 8 ? 40 : 28) || offset != IntPtr.Size)
            throw new Exception("INPUT 布局错误");

        string[] invalid = { null, "", "中", "\x7f", "😊", "\x01" };
        foreach (string text in invalid)
            if (TypingEngine.Validate(text) == null) throw new Exception("校验接受了无效文本");

        string[] whitespaceTexts = { "\n", "\r\n", "a\nb", "a\r\nb", "a\rb", "\t", "a\tb" };
        foreach (string text in whitespaceTexts)
            if (TypingEngine.Validate(text) != null) throw new Exception("校验拒绝了合法换行或制表符文本");

        var parse = typeof(SendKeys).GetMethod("ParseKeys", flags);
        var events = typeof(SendKeys).GetField("events", flags);
        var escape = typeof(TypingEngine).GetMethod("EscapeSendKeys", flags);
        var all = new StringBuilder();
        for (char c = ' '; c <= '~'; c++)
        {
            all.Append(c);
            var keys = (string)escape.Invoke(null, new object[] { c });
            var queue = new Queue();
            events.SetValue(null, queue);
            // 仅运行语法解析，并在内存中将键值翻译成字符。没有调用按键注入接口。
            parse.Invoke(null, new object[] { keys, IntPtr.Zero });
            var result = new StringBuilder();
            var state = new byte[256];
            foreach (object e in queue)
            {
                var eventType = e.GetType();
                BindingFlags fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                int msg = (int)eventType.GetField("wm", fields).GetValue(e);
                int key = (int)eventType.GetField("paramL", fields).GetValue(e);
                if (msg != 0x102) key &= 0xff;
                if (msg == 0x102) result.Append((char)key);
                if (msg == 0x100 || msg == 0x104)
                {
                    state[key] = 0x80;
                    var chars = new StringBuilder(10);
                    if (ToUnicode((uint)key, 0, state, chars, chars.Capacity, 0) > 0)
                        result.Append(chars);
                }
                if (msg == 0x101 || msg == 0x105) state[key] = 0;
            }
            if (result.ToString() != c.ToString())
                throw new Exception("SendKeys 解析结果异常，输入 " + (int)c + " 得到 [" + result + "]");
        }
        if (TypingEngine.Validate(all.ToString()) != null) throw new Exception("校验拒绝了可打印字符");
        Console.WriteLine("PASS x{0}: INPUT={1}, unionOffset={2}, 95 printable ASCII conversions, 6 invalid inputs, 7 newline/tab-accepted inputs.",
            IntPtr.Size * 8, size, offset);
    }
}
