using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

internal sealed class EnterShot : Form
{
    [DllImport("user32.dll", SetLastError=true)]
    internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window, uint mode);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    const int HotKeyMessage = 0x0312, ToggleKey = 1, SendKey = 2;
    internal const uint NoRepeat = 0x4000;
    private bool armed, busy, hasToggle;
    private readonly ChatClient chat = new ChatClient();
    private CancellationTokenSource current;
    private readonly CancellationTokenSource stop = new CancellationTokenSource();
    private readonly Label status = new Label(), detail = new Label(), destination = new Label();
    private readonly Button toggle = new Button(), show = new Button();
    private readonly ComboBox ocrMode = new ComboBox();
    private readonly CheckBox textOnly = new CheckBox();
    private readonly ComboBox screens = new ComboBox();
    private readonly ToolTip tip = new ToolTip();
    private static readonly Color Accent = Color.FromArgb(0, 95, 107);
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly ToolStripMenuItem trayToggle = new ToolStripMenuItem();
    private readonly ToolStripMenuItem trayAnswer = new ToolStripMenuItem("打开对话");
    private readonly Icon pausedIcon = MakeIcon(false), armedIcon = MakeIcon(true);

    private static Icon MakeIcon(bool enabled)
    {
        using (var bitmap = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bitmap))
        using (var background = new SolidBrush(enabled ? Color.FromArgb(188, 65, 19) : Accent))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(background, 1, 1, 30, 30);
            if (enabled)
                g.FillPolygon(Brushes.White, new[] { new Point(12, 8), new Point(24, 16), new Point(12, 24) });
            else
            {
                g.FillRectangle(Brushes.White, 10, 9, 4, 14);
                g.FillRectangle(Brushes.White, 18, 9, 4, 14);
            }
            IntPtr handle = bitmap.GetHicon();
            try { return (Icon)Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    public EnterShot()
    {
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        BackColor = Color.White;
        ForeColor = Color.FromArgb(26, 42, 53);
        Text = "斜杠截图解释";
        Icon = pausedIcon;
        trayMenu.Items.Add("显示窗口", null, delegate { RestorePanel(); });
        trayToggle.Click += delegate { SetArmed(!armed); };
        trayMenu.Items.Add(trayToggle);
        trayAnswer.Click += delegate { RestorePanel(); OpenChat(); };
        trayMenu.Items.Add(trayAnswer);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("退出", null, delegate { Close(); });
        tray.ContextMenuStrip = trayMenu;
        tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) RestorePanel();
        };
        tray.BalloonTipClicked += delegate { RestorePanel(); };
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(398, 248);
        status.SetBounds(16, 10, 245, 29);
        status.Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
        destination.SetBounds(17, 42, 370, 23);
        chat.BindingChanged += RefreshTarget;
        RefreshTarget();
        destination.AutoEllipsis = true;

        screens.SetBounds(17, 72, 222, 30);
        screens.DropDownStyle = ComboBoxStyle.DropDownList;
        screens.Items.Add("鼠标所在屏幕");
        foreach (var screen in originalScreens)
            screens.Items.Add((screen.Primary ? "主屏 " : "副屏 ") + screen.DeviceName.Replace(@"\\.\DISPLAY","") +
                "  " + screen.Bounds.Width + " × " + screen.Bounds.Height);
        screens.SelectedIndex = 0;
        show.SetBounds(252, 70, 129, 31);
        show.Text = "打开对话";
        show.Enabled = true;
        show.Click += delegate { OpenChat(); };
        toggle.SetBounds(252, 9, 129, 34);
        toggle.FlatStyle = FlatStyle.Flat;
        toggle.FlatAppearance.BorderSize = 0;
        toggle.ForeColor = Color.White;
        toggle.Click += delegate { SetArmed(!armed); };
        textOnly.SetBounds(17, 106, 365, 29);
        textOnly.Text = "仅发送识别文字（本机 OCR，不上传原图）";
        textOnly.Checked = true;
        textOnly.CheckedChanged += delegate { RefreshPanel(); };
        ocrMode.SetBounds(17, 139, 364, 30);
        ocrMode.DropDownStyle = ComboBoxStyle.DropDownList;
        ocrMode.Items.Add(DocumentOcr.Modes[0]);
        if (DocumentOcr.Configured)
            for(int i=1; i<DocumentOcr.Modes.Length; i++) ocrMode.Items.Add(DocumentOcr.Modes[i]);
        ocrMode.SelectedIndex = DocumentOcr.Configured ? 1 : 0;
        ocrMode.SelectedIndexChanged += delegate { RefreshPanel(); };
        detail.SetBounds(16, 178, 370, 62);
        detail.ForeColor = Color.FromArgb(55, 73, 86);
        detail.AutoEllipsis = true;
        Controls.AddRange(new Control[]{status, destination, screens, show, toggle, textOnly, ocrMode, detail});
        var area = Screen.PrimaryScreen.WorkingArea;
        using (var g = CreateGraphics())
        {
            float factor = g.DpiX / 96f;
            if (factor != 1) Scale(new SizeF(factor, factor));
        }
        Location = new Point(area.Right - Width - 24, area.Bottom - Height - 24);
        Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged;
    }

    private void RefreshTarget()
    {
        destination.Text = ChatClient.ThreadId==null ? "请在网页窗口中绑定接收对话" :
            "发送到「" + ChatClient.ChatTitle + "」　" + ChatClient.ModelLabel;
        tip.SetToolTip(destination, ChatClient.ChatTitle + "\r\n" + ChatClient.Target);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Keep our control panel out of screenshots on supported Windows versions.
        SetWindowDisplayAffinity(Handle, 0x11);
        hasToggle = RegisterHotKey(Handle, ToggleKey, NoRepeat, (uint)Keys.F8);
        RefreshPanel();
        tray.Visible = true;
        chat.OpenChat();
        if (!hasToggle) Report("F8 已被占用。请用面板按钮开启和暂停。");
    }
    private void RefreshTray()
    {
        tray.Icon = armed ? armedIcon : pausedIcon;
        tray.Text = "SlashShot · " + (textOnly.Checked ? (ocrMode.SelectedIndex > 0 ? "GLM-OCR  " : "Windows OCR  ") : "原图  ") + (armed ? "已开启" : "已暂停") + (busy ? "  正在处理" : "");
        trayToggle.Text = (armed ? "暂停截图" : "开启截图") + (hasToggle ? "  (F8)" : "");
        trayAnswer.Enabled = show.Enabled;
    }
    private void RestorePanel()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }
    private void NotifyHidden(string text)
    {
        if (!Visible && tray.Visible)
            tray.ShowBalloonTip(2500, Text, text, ToolTipIcon.Info);
    }
    void SessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock && IsHandleCreated)
            BeginInvoke(new Action(delegate { SetArmed(false); }));
    }
    private void Report(string text)
    {
        detail.Text = text;
        tip.SetToolTip(detail,text);
    }
    private void RefreshPanel()
    {
        RefreshTray();
        TopMost = armed;
        status.Text = armed ? "已开启　按 / 发送" : "已暂停";
        status.ForeColor = armed ? Color.FromArgb(161, 57, 20) : Accent;
        toggle.BackColor = armed ? Color.FromArgb(153, 51, 26) : Accent;
        toggle.Text = (armed ? "暂停" : "开启") + (hasToggle ? "   F8" : "");
        screens.Enabled = !busy;
        textOnly.Enabled = !busy && !armed;
        ocrMode.Enabled = textOnly.Checked && !busy && !armed;
        if (!busy)
            Report(textOnly.Checked
                ? "开启后按 / 自动发送所选屏幕的全部识别文字，\r\n请先移开敏感内容。更换模式前请先暂停。"
                : "开启后按 / 自动发送所选屏幕的完整截图和\r\n“解释一下图片”。更换模式前请先暂停。");
    }
    private void SetArmed(bool enable)
    {
        if (enable == armed || (busy && enable)) return;
        if (enable && !chat.Ready)
        {
            Report(chat.Status);
            NotifyHidden(detail.Text);
            chat.OpenChat();
            return;
        }
        if (enable && !RegisterHotKey(Handle, SendKey, NoRepeat, (uint)Keys.OemQuestion))
        {
            Report("/ 键已被占用，未开启。请关闭冲突的热键工具再试。");
            NotifyHidden(detail.Text);
            return;
        }
        if (!enable) {
            UnregisterHotKey(Handle, SendKey);
            if (current != null) current.Cancel();
        }
        else chat.Hide();
        armed = enable;
        RefreshPanel();
        NotifyHidden(armed ? (textOnly.Checked ? "已开启，按 / 自动发送识别文字。" : "已开启，按 / 发送原图。") : "已暂停，/ 键已恢复正常输入。");
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Hiding preserves the window handle that owns the registered hotkeys.
        if (WindowState == FormWindowState.Minimized && Visible && tray.Visible)
            Hide();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.Escape && armed) { SetArmed(false); return true; }
        return base.ProcessCmdKey(ref msg, key);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == HotKeyMessage)
        {
            if (m.WParam.ToInt32() == ToggleKey) SetArmed(!armed);
            if (m.WParam.ToInt32() == SendKey && armed && !busy) SendScreenshot();
            return;
        }
        base.WndProc(ref m);
    }

    internal static byte[] CaptureScreen(Rectangle rect)
    {
        using (var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format24bppRgb))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var buffer = new MemoryStream())
        {
            graphics.CopyFromScreen(rect.Location, Point.Empty, rect.Size, CopyPixelOperation.SourceCopy);
            bitmap.Save(buffer, ImageFormat.Png);
            return buffer.ToArray();
        }
    }
    private readonly Screen[] originalScreens = Screen.AllScreens;
    private async void SendScreenshot()
    {
        busy = true;
        screens.Enabled = false;
        ocrMode.Enabled = false;
        show.Enabled = false;
        RefreshTray();
        current = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        try
        {
            int index = screens.SelectedIndex;
            if (index < 0) throw new InvalidOperationException("请先选择屏幕。");
            var screen = index == 0 ? Screen.FromPoint(Cursor.Position) : originalScreens[index-1];
            Report("正在核对「" + ChatClient.ChatTitle + "」。处理期间会忽略重复按下的 / 键。");
            await chat.Explain(delegate {
                if (Array.Find(Screen.AllScreens, s => s.DeviceName == screen.DeviceName && s.Bounds == screen.Bounds) == null)
                    throw new InvalidOperationException("显示器布局已更改，请重新打开工具。");
                return CaptureScreen(screen.Bounds);
            }, current.Token, Report, textOnly.Checked, ocrMode.SelectedIndex);
            if (IsDisposed) return;
            Report((textOnly.Checked ? "文字" : "截图") + "已发送到「" + ChatClient.ChatTitle + "」，可点击“打开对话”查看回答。");
            NotifyHidden(detail.Text);
        }
        catch (Exception error)
        {
            if (IsDisposed) return;
            SetArmed(false);
            Report("已暂停。" + (error is OperationCanceledException ? "请检查对话中是否留有草稿。" : error.GetBaseException().Message));
            NotifyHidden(detail.Text);
        }
        finally
        {
            current.Dispose();
            current=null;
            busy=false;
            if (!IsDisposed) {
                show.Enabled=true; screens.Enabled=true;
                textOnly.Enabled=!armed;
                ocrMode.Enabled=textOnly.Checked && !armed;
                RefreshTray();
            }
        }
    }
    private void OpenChat()
    {
        if (busy) return;
        SetArmed(false);
        chat.OpenChat();
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        tray.Visible = false;
        tray.Dispose();
        trayMenu.Dispose();
        Icon = null;
        pausedIcon.Dispose();
        armedIcon.Dispose();
        if (armed) UnregisterHotKey(Handle, SendKey);
        if (hasToggle) UnregisterHotKey(Handle, ToggleKey);
        Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged;
        stop.Cancel();
        chat.Dispose();
        tip.Dispose();
    }

    [STAThread]
    public static void Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var mutex = new Mutex(true, @"Local\EnterShotDesktop", out first))
        {
            if (!first) { MessageBox.Show("工具已经打开，双击系统托盘里的截图解释图标即可显示窗口。"); return; }
            try { ChatClient.LoadBinding(); }
            catch (Exception error) {
                MessageBox.Show("对话配置无效。请检查旧版 target.txt 或移除它后重新绑定。\r\n" + error.Message, "SlashShot");
                return;
            }
            Application.Run(new EnterShot());
            GC.KeepAlive(mutex);
        }
    }
}
