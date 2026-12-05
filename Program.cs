using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("逐字输入")]
[assembly: AssemblyDescription("将可打印的 ASCII 文本逐字输入到所选 Windows 窗口")]
[assembly: AssemblyProduct("逐字输入")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace AsciiTyper
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal sealed class MainForm : Form
    {
        private enum Phase { Editing, Armed, Releasing, Typing }
        private const int StartId = 1101;
        private const int StopId = 1102;
        private const int HotkeyMessage = 0x0312;
        private static readonly Color Ink = Color.FromArgb(28, 42, 54);
        private static readonly Color Muted = Color.FromArgb(76, 91, 100);
        private static readonly Color Accent = Color.FromArgb(0, 99, 94);
        private static readonly Color ErrorInk = Color.FromArgb(154, 57, 28);

        private readonly TextBox source = new TextBox();
        private readonly NumericUpDown interval = new NumericUpDown();
        private readonly ComboBox mode = new ComboBox();
        private readonly CheckBox skipTab = new CheckBox();
        private readonly CheckBox deleteTail = new CheckBox();
        private readonly ComboBox deleteMode = new ComboBox();
        private readonly NumericUpDown deleteCount = new NumericUpDown();
        private readonly Button action = new Button();
        private readonly Label count = new Label();
        private readonly Label status = new Label();
        private readonly Timer timer = new Timer();
        private readonly Stopwatch releaseClock = new Stopwatch();
        private Phase phase;
        private bool keysRegistered;
        private string pending = String.Empty;
        private int sent;
        private int generation;
        private IntPtr targetWindow;
        private IntPtr targetFocus;

        internal MainForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9F);
            ForeColor = Ink;
            BackColor = Color.FromArgb(248, 250, 249);
            Text = "逐字输入";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 408);
            MinimumSize = new Size(514, 411);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(22, 14, 22, 16);
            body.ColumnCount = 1;
            body.RowCount = 7;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (float size in new float[] {32, 0, 124, 30, 1, 46, 42})
                body.RowStyles.Add(size == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, size));

            Panel heading = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            Label caption = MakeLabel("输入内容", ContentAlignment.MiddleLeft);
            caption.Font = new Font(Font, FontStyle.Bold);
            count.Dock = DockStyle.Right;
            count.AutoSize = false;
            count.Width = 160;
            count.TextAlign = ContentAlignment.MiddleRight;
            count.ForeColor = Muted;
            heading.Controls.Add(caption);
            heading.Controls.Add(count);
            body.Controls.Add(heading, 0, 0);

            source.AccessibleName = "输入内容";
            source.Multiline = true;
            source.MaxLength = 0;
            source.ScrollBars = ScrollBars.Vertical;
            source.WordWrap = true;
            source.Font = new Font("Consolas", 11F);
            source.BorderStyle = BorderStyle.FixedSingle;
            source.Dock = DockStyle.Fill;
            source.Margin = new Padding(0, 1, 0, 0);
            source.TextChanged += delegate { RefreshEditor(); };
            body.Controls.Add(source, 0, 1);

            TableLayoutPanel settings = new TableLayoutPanel();
            settings.Margin = new Padding(0, 10, 0, 0);
            settings.Dock = DockStyle.Fill;
            settings.ColumnCount = 2;
            settings.RowCount = 5;
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            settings.Controls.Add(MakeLabel("字符间隔（毫秒）", ContentAlignment.MiddleLeft), 0, 0);
            settings.Controls.Add(MakeLabel("输入方式", ContentAlignment.MiddleLeft), 1, 0);
            interval.AccessibleName = "字符间隔（毫秒）";
            interval.Minimum = 10;
            interval.Maximum = 1000;
            interval.Value = 60;
            interval.Increment = 10;
            interval.Dock = DockStyle.Top;
            interval.Margin = new Padding(0, 1, 18, 0);
            settings.Controls.Add(interval, 0, 1);
            mode.AccessibleName = "输入方式";
            mode.DropDownStyle = ComboBoxStyle.DropDownList;
            mode.Items.AddRange(new object[] { "模拟按键（推荐）", "直接发送字符" });
            mode.SelectedIndex = 0;
            mode.Margin = new Padding(0, 1, 0, 0);
            mode.Dock = DockStyle.Top;
            settings.Controls.Add(mode, 1, 1);
            skipTab.AccessibleName = "跳过行首缩进";
            skipTab.Text = "回车自动补缩进（跳过行首缩进）";
            skipTab.AutoSize = true;
            skipTab.Margin = new Padding(0, 5, 0, 0);
            skipTab.Dock = DockStyle.Top;
            settings.Controls.Add(skipTab, 0, 2);
            settings.SetColumnSpan(skipTab, 2);
            deleteTail.AccessibleName = "删除光标后补全";
            deleteTail.Text = "输入完后删除光标后补全（按 Delete）";
            deleteTail.AutoSize = true;
            deleteTail.Margin = new Padding(0, 4, 0, 0);
            deleteTail.Dock = DockStyle.Top;
            settings.Controls.Add(deleteTail, 0, 3);
            settings.SetColumnSpan(deleteTail, 2);
            deleteMode.AccessibleName = "删除方式";
            deleteMode.DropDownStyle = ComboBoxStyle.DropDownList;
            deleteMode.Items.AddRange(new object[] { "自动（×1.5）", "手动（自定义次数）" });
            deleteMode.SelectedIndex = 0;
            deleteMode.Margin = new Padding(0, 2, 12, 0);
            deleteMode.Dock = DockStyle.Top;
            deleteMode.SelectedIndexChanged += delegate { deleteCount.Enabled = deleteMode.SelectedIndex == 1; };
            settings.Controls.Add(deleteMode, 0, 4);
            deleteCount.AccessibleName = "手动删除次数";
            deleteCount.Minimum = 1;
            deleteCount.Maximum = 500;
            deleteCount.Value = 10;
            deleteCount.Increment = 1;
            deleteCount.Enabled = false;
            deleteCount.Margin = new Padding(0, 2, 0, 0);
            deleteCount.Dock = DockStyle.Top;
            settings.Controls.Add(deleteCount, 1, 4);
            body.Controls.Add(settings, 0, 2);

            Label shortcuts = MakeLabel("开始  Ctrl + Alt + F8       停止  Ctrl + Alt + F9", ContentAlignment.MiddleLeft);
            shortcuts.ForeColor = Muted;
            body.Controls.Add(shortcuts, 0, 3);
            body.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(210, 220, 219), Margin = Padding.Empty }, 0, 4);
            Panel statusRow = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            status.AccessibleName = "输入状态";
            status.Dock = DockStyle.Fill;
            status.Margin = Padding.Empty;
            status.TextAlign = ContentAlignment.MiddleLeft;
            Label credit = new Label();
            credit.Text = "Created by 雨霁明";
            credit.AutoSize = true;
            credit.Dock = DockStyle.Right;
            credit.TextAlign = ContentAlignment.MiddleRight;
            credit.ForeColor = Color.FromArgb(120, 130, 127);
            credit.Font = new Font(Font.FontFamily, 8F);
            credit.Padding = new Padding(4, 0, 2, 0);
            statusRow.Controls.Add(status);
            statusRow.Controls.Add(credit);
            body.Controls.Add(statusRow, 0, 5);
            action.AutoSize = false;
            action.Text = "准备输入";
            action.Size = new Size(124, 34);
            action.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            action.FlatStyle = FlatStyle.Flat;
            action.FlatAppearance.BorderSize = 0;
            action.UseVisualStyleBackColor = false;
            action.BackColor = Accent;
            action.ForeColor = Color.White;
            action.Margin = Padding.Empty;
            action.Click += OnActionClick;
            body.Controls.Add(action, 0, 6);
            Controls.Add(body);
            timer.Tick += OnTick;
            ActiveControl = source;
            RefreshEditor();
            ResumeLayout(true);
        }

        private static Label MakeLabel(string text, ContentAlignment align)
        {
            return new Label { Text = text, TextAlign = align, Dock = DockStyle.Fill, Margin = Padding.Empty, UseMnemonic = false };
        }

        private static string NormalizeNewlines(string text)
        {
            return text.Replace("\r\n", "\n").Replace("\r", "\n");
        }

        private string FilterSkippable(string text)
        {
            if (!skipTab.Checked)
                return text;
            System.Text.StringBuilder result = new System.Text.StringBuilder(text.Length);
            bool lineStart = true;
            foreach (char c in text)
            {
                if (lineStart && (c == ' ' || c == '\t'))
                    continue;

                result.Append(c);
                if (c == '\n')
                    lineStart = true;
                else if (c != ' ' && c != '\t')
                    lineStart = false;
            }
            return result.ToString();
        }

        private static int CountAutoClosed(string text)
        {
            int count = 0;
            foreach (char c in text)
            {
                if (c == '{')
                    count++;
            }
            return count;
        }

        private void RefreshEditor()
        {
            if (phase != Phase.Editing) return;
            string value = source.Text;
            count.Text = value.Length.ToString("N0") + " 个字符";
            string error = TypingEngine.Validate(value);
            action.Enabled = error == null;
            if (value.Length == 0)
                SetStatus("请在上方输入或粘贴 ASCII 文字，可含空格、半角符号、换行和制表符。", false);
            else
                SetStatus(error ?? "点击「准备输入」，然后切换到目标输入框。", error != null);
        }

        private void SetStatus(string message, bool error)
        {
            status.ForeColor = error ? ErrorInk : Muted;
            status.Text = message;
        }

        private void OnActionClick(object sender, EventArgs e)
        {
            if (phase != Phase.Editing)
            {
                Finish("已取消。", false);
                return;
            }
            string error = TypingEngine.Validate(source.Text);
            if (error != null) { SetStatus(error, true); return; }
            pending = FilterSkippable(NormalizeNewlines(source.Text));
            if (pending.Length == 0)
            {
                SetStatus("勾选的跳过规则移除了全部字符，请调整内容或取消勾选。", true);
                return;
            }
            if (!DesktopGuard.Register(Handle, StartId, (uint)Keys.F8))
            {
                SetStatus("无法注册开始快捷键 Ctrl + Alt + F8，请关闭占用该组合键的程序后重试。", true);
                return;
            }
            if (!DesktopGuard.Register(Handle, StopId, (uint)Keys.F9))
            {
                DesktopGuard.Unregister(Handle, StartId);
                SetStatus("无法注册停止快捷键 Ctrl + Alt + F9，请关闭占用该组合键的程序后重试。", true);
                return;
            }
            keysRegistered = true;
            phase = Phase.Armed;
            sent = 0;
            source.ReadOnly = true;
            mode.Enabled = interval.Enabled = skipTab.Enabled = deleteTail.Enabled = deleteMode.Enabled = deleteCount.Enabled = false;
            action.Text = "取消准备";
            SetStatus("已就绪。点一下目标输入框，按 Ctrl + Alt + F8 开始。", false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == HotkeyMessage && keysRegistered)
            {
                int id = m.WParam.ToInt32();
                if (id == StopId)
                {
                    Finish("已停止，已发送 " + sent + " 个字符。", false);
                    return;
                }
                if (id == StartId && phase == Phase.Armed)
                {
                    if (!DesktopGuard.TryCaptureTarget(Handle, out targetWindow, out targetFocus))
                    {
                        SetStatus("请先点一下其他窗口中的输入框，再按开始快捷键。", true);
                        return;
                    }
                    phase = Phase.Releasing;
                    action.Text = "停止输入";
                    SetStatus("已选中目标。松开快捷键后开始输入。", false);
                    releaseClock.Restart();
                    timer.Interval = 25;
                    timer.Start();
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private void OnTick(object sender, EventArgs e)
        {
            timer.Stop();
            if (phase != Phase.Releasing && phase != Phase.Typing) return;
            if (!DesktopGuard.IsSameTarget(targetWindow, targetFocus))
            {
                Finish("目标窗口或输入焦点已切换，已停止。已发送 " + sent + " 个字符。", false);
                return;
            }
            if (!DesktopGuard.ModifiersReleased())
            {
                if (phase == Phase.Releasing && releaseClock.ElapsedMilliseconds < 5000)
                    timer.Start();
                else
                    Finish("检测到修饰键仍被按住，已停止。已发送 " + sent + " 个字符。", false);
                return;
            }
            phase = Phase.Typing;
            int activeGeneration = generation;
            try
            {
                TypingEngine.Send(pending[sent], mode.SelectedIndex == 0);
            }
            catch (Exception ex)
            {
                if (generation == activeGeneration)
                    Finish("发送失败（此前已发送 " + sent + " 个字符）。" + ex.Message, true);
                return;
            }
            if (generation != activeGeneration || phase != Phase.Typing) return;
            sent++;
            if (sent == pending.Length)
            {
                if (deleteTail.Checked)
                {
                    int deletions = deleteMode.SelectedIndex == 0
                        ? (int)Math.Ceiling(CountAutoClosed(pending) * 1.5)
                        : (int)deleteCount.Value;
                    TypingEngine.SendDelete(deletions, mode.SelectedIndex == 0);
                    Finish("输入结束，已发送 " + sent + " 个字符，已删除光标后 " + deletions + " 个补全。", false);
                }
                else
                {
                    Finish("输入结束，已发送 " + sent + " 个字符。", false);
                }
            }
            else
            {
                SetStatus("正在输入，已发送 " + sent + " / " + pending.Length + " 个字符。", false);
                timer.Interval = (int)interval.Value;
                timer.Start();
            }
        }

        private void Finish(string message, bool error)
        {
            timer.Stop();
            ReleaseKeys();
            generation++;
            phase = Phase.Editing;
            pending = String.Empty;
            targetWindow = targetFocus = IntPtr.Zero;
            source.ReadOnly = false;
            mode.Enabled = interval.Enabled = skipTab.Enabled = deleteTail.Enabled = deleteMode.Enabled = true;
            deleteCount.Enabled = deleteMode.SelectedIndex == 1;
            action.Text = "准备输入";
            action.Enabled = true;
            SetStatus(message, error);
        }

        private void ReleaseKeys()
        {
            if (!keysRegistered) return;
            DesktopGuard.Unregister(Handle, StartId);
            DesktopGuard.Unregister(Handle, StopId);
            keysRegistered = false;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (keysRegistered) Finish("窗口已关闭或重建，输入已停止。", false);
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                generation++;
                timer.Stop();
                ReleaseKeys();
                timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
