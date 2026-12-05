using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class DesktopQA
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int cb;
        public string reserved, desktop, title;
        public int x, y, xSize, ySize, xChars, yChars, fill, flags;
        public short show, reserved2;
        public IntPtr lpReserved2, input, output, error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr process, thread; public uint pid, tid; }
    delegate bool WindowCallback(IntPtr window, IntPtr param);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateDesktop(string n, IntPtr dev, IntPtr mode, uint flags, uint access, IntPtr sa);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr hd);
    [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("user32.dll", SetLastError=true)] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder name, int length, out int used);
    [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desk, WindowCallback cb, IntPtr param);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, int message, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr w, int message, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w, int id);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr psa, IntPtr tsa, bool inherit, uint flags, IntPtr env, string dir, ref StartupInfo si, out ProcessInfo pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);

    static string report;
    static string NameOf(IntPtr h)
    {
        var name = new StringBuilder(256); int used;
        if (!GetUserObjectInformation(h, 2, name, 512, out used)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return name.ToString();
    }
    static ProcessInfo Spawn(string path, string args, string desk)
    {
        var si = new StartupInfo { desktop=desk, cb=Marshal.SizeOf(typeof(StartupInfo)) }; ProcessInfo pi;
        var cmd = new StringBuilder("\"" + path + "\" " + args);
        if (!CreateProcess(path, cmd, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, Path.GetDirectoryName(path), ref si, out pi))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        CloseHandle(pi.thread); return pi;
    }
    static void Log(string text)
    {
        File.AppendAllText(report, text + Environment.NewLine, Encoding.UTF8);
    }
    static void Check(bool ok, string text)
    {
        if (!ok) throw new Exception(text);
        Log("PASS " + text);
    }
    static void UIEvents()
    {
        for (int i=0; i<5; i++) { Application.DoEvents(); Thread.Sleep(15); }
    }
    static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control c in parent.Controls) { yield return c; foreach(Control nested in Descendants(c)) yield return nested; }
    }
    static void TestSeparateProcess(string path, string desk, IntPtr hDesk)
    {
        var app = Spawn(path, "", desk);
        try {
            IntPtr main = IntPtr.Zero;
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 9000 && main==IntPtr.Zero && WaitForSingleObject(app.process,0)!=0)
            {
                EnumDesktopWindows(hDesk, delegate(IntPtr w, IntPtr ignored) {
                    uint pid; GetWindowThreadProcessId(w,out pid);
                    if (pid!=app.pid) return true;
                    var txt = new StringBuilder(512); GetWindowText(w,txt,512);
                    if (txt.ToString()=="逐字输入") { main=w; return false; }
                    return true;
                }, IntPtr.Zero);
                if(main==IntPtr.Zero) Thread.Sleep(100);
            }
            Check(main!=IntPtr.Zero, "独立 EXE 启动，主窗口出现于私有桌面");
            Check(PostMessage(main,0x0010,IntPtr.Zero,IntPtr.Zero), "关闭独立进程主窗口");
            Check(WaitForSingleObject(app.process,5000)==0, "独立 EXE 响应关闭");
            uint code; GetExitCodeProcess(app.process,out code); Check(code==0, "EXE 退出码为零");
        } finally {
            if(WaitForSingleObject(app.process,0)!=0) TerminateProcess(app.process,47);
            CloseHandle(app.process);
        }
    }
    static string Dump(Control[] controls)
    {
        return string.Join(" / ",controls.Where(c=>c.Visible && (c is Label || c is Button)).Select(c=>c.Text));
    }
    static void TestRejectedText(Form f, Control[] controls, TextBox input, Button arm, string sample)
    {
        input.Text=sample; UIEvents();
        if(arm.Enabled)
        {
            // 如果校验采用阻塞对话框，由同一测试线程关闭其自身线程上的窗口。
            var pid=(uint)Process.GetCurrentProcess().Id;
            using(var closer=new System.Windows.Forms.Timer { Interval=40 })
            {
                closer.Tick+=delegate {
                    EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()),delegate(IntPtr w,IntPtr ignored){
                        uint windowPid; var thread=GetWindowThreadProcessId(w,out windowPid);
                        if(windowPid==pid && thread==GetCurrentThreadId() && w!=f.Handle) {
                            var caption=new StringBuilder(512); GetWindowText(w,caption,512);
                            if(caption.Length>0) PostMessage(w,0x0010,IntPtr.Zero,IntPtr.Zero);
                        }
                        return true;
                    },IntPtr.Zero);
                };
                closer.Start(); arm.PerformClick(); closer.Stop();
            }
            UIEvents();
        }
        Check(input.Enabled && !input.ReadOnly && !controls.OfType<Button>().Any(x=>x.Visible && x.Enabled && (x.Text.Contains("取消") || x.Text.Contains("停止"))), "无效文本未进入发送或准备状态");
        Log("拒绝文本后的提示 " + Dump(controls));
    }
    static void TestForm(string path)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var a = Assembly.LoadFrom(path);
        Type t = a.GetTypes().Single(x=>x!=typeof(Form) && typeof(Form).IsAssignableFrom(x));
        using (Form f=(Form)Activator.CreateInstance(t,true))
        {
            f.Show(); UIEvents();
            var c=Descendants(f).ToArray();
            Log("界面 " + Dump(c));
            var input=c.OfType<TextBox>().Single(x=>x.Multiline);
            var delay=c.OfType<NumericUpDown>().Single(x=>x.AccessibleName=="字符间隔（毫秒）");
            var mode=c.OfType<ComboBox>().Single(x=>x.AccessibleName=="输入方式");
            var arm=c.OfType<Button>().Single(x=>x.Text.Contains("准备输入"));
            Check(input.Visible && delay.Visible && mode.Visible && arm.Visible, "文本、速度、模式和准备按钮可见");
            Check(mode.Items.Count==2, "两种输入模式");
            mode.SelectedIndex=1; Check(mode.SelectedIndex==1,"可选择直接发送字符"); mode.SelectedIndex=0;
            decimal prior=delay.Value;
            delay.Value=delay.Maximum;
            Check(delay.Value==delay.Maximum, "速度可调"); delay.Value=prior;
            using(var image=new Bitmap(f.Width,f.Height)){
                f.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
                image.Save(Path.Combine(Path.GetDirectoryName(report),"qa-form.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            TestRejectedText(f,c,input,arm,"A中");
            input.Text="a\tb"; UIEvents();
            Check(arm.Enabled, "含制表符文本可准备");
            input.Text="a\r\nb"; UIEvents();
            Check(arm.Enabled, "含换行文本可准备");
            input.Text="Ab3-7![]{}"; UIEvents();
            Check(arm.Enabled, "有效文本可准备");
            arm.PerformClick(); UIEvents();
            Log("已准备 " + Dump(c) + "，输入框可用=" + input.Enabled+"，只读="+input.ReadOnly);
            var stop=c.OfType<Button>().FirstOrDefault(x=>x.Enabled && x.Visible && (x.Text.Contains("取消") || x.Text.Contains("停止")));
            Check(stop!=null, "已准备时可取消或停止");
            stop.PerformClick(); UIEvents();
            Check(input.Enabled && !input.ReadOnly && arm.Enabled, "取消后恢复编辑与准备操作");
            arm.PerformClick(); UIEvents();
            SendMessage(f.Handle,0x0312,(IntPtr)1102,IntPtr.Zero); UIEvents();
            Check(!input.ReadOnly && Dump(c).Contains("已停止"),"停止快捷键消息可解除准备");
            // 仅在已验证的私有桌面内注册冲突的测试热键。
            foreach(uint key in new uint[] { 0x77,0x78 })
            {
                Check(RegisterHotKey(IntPtr.Zero,4522,0x4003,key),"创建模拟冲突热键");
                try {
                    arm.PerformClick(); UIEvents();
                    Check(!input.ReadOnly && Dump(c).Contains("无法注册"), "热键冲突会明确提示并保持可编辑");
                } finally { UnregisterHotKey(IntPtr.Zero,4522); }
            }
            arm.PerformClick(); UIEvents();
            Check(input.ReadOnly && Dump(c).Contains("已就绪"),"热键冲突解除后可再次准备");
            // 直接构造已经失去焦点的状态。零句柄保证校验失败，不能进入按键发送分支。
            var member=BindingFlags.NonPublic|BindingFlags.Instance;
            var stage=t.GetField("phase",member);
            stage.SetValue(f,Enum.Parse(stage.FieldType,"Typing"));
            t.GetField("targetWindow",member).SetValue(f,IntPtr.Zero);
            t.GetField("targetFocus",member).SetValue(f,IntPtr.Zero);
            t.GetMethod("OnTick",member).Invoke(f,new object[] { null,EventArgs.Empty });
            Check(!input.ReadOnly && Dump(c).Contains("焦点已切换") && Dump(c).Contains("已发送 0"), "目标失效时在发出字符前停止并恢复编辑");
            f.Close(); UIEvents();
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        bool worker=args.Length==4 && args[0]=="--worker";
        try {
            if(worker) {
                string desk=args[1]; string path=args[2]; report=args[3];
                var assigned=GetThreadDesktop(GetCurrentThreadId());
                Check(NameOf(assigned)==desk, "测试线程绑定唯一私有桌面 "+desk);
                var input=OpenInputDesktop(0,false,1);
                if(input!=IntPtr.Zero) {
                    try { Check(NameOf(input)!=desk,"输入桌面与测试桌面相互独立"); } finally { CloseDesktop(input); }
                }
                if(path=="--probe") return 0;
                TestSeparateProcess(path,desk,assigned);
                TestForm(path);
                return 0;
            }
            if(args.Length!=1) throw new Exception("需要目标 EXE 的路径");
            var binary=args[0]=="--probe" ? args[0] : Path.GetFullPath(args[0]);
            report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"qa-desktop-report.txt");
            File.WriteAllText(report,"",Encoding.UTF8);
            string privateDesk="AsciiTyperQA_"+Guid.NewGuid().ToString("N");
            IntPtr deskHandle=CreateDesktop(privateDesk,IntPtr.Zero,IntPtr.Zero,0,0x10000000,IntPtr.Zero);
            if(deskHandle==IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            try {
                var self=Assembly.GetExecutingAssembly().Location;
                var child=Spawn(self,"--worker " + privateDesk + " \"" + binary + "\" \"" + report + "\"",privateDesk);
                try {
                    if(WaitForSingleObject(child.process,30000)!=0) { TerminateProcess(child.process,60); throw new TimeoutException("独立桌面测试超时"); }
                    uint code; GetExitCodeProcess(child.process,out code);
                    Console.OutputEncoding=Encoding.UTF8;
                    Console.Write(File.ReadAllText(report));
                    return (int)code;
                } finally { CloseHandle(child.process); }
            } finally { CloseDesktop(deskHandle); }
        } catch(Exception ex){
            if(worker) Log(ex.ToString());
            else Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
