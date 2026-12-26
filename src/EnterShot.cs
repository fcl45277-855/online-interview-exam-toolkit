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
    private readonly ToolStripMenuItem trayAnswer = new ToolStripMenuItem(Ui.Pick("打开对话", "Open chat"));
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
        Text = Ui.Name;
        Icon = pausedIcon;
        trayMenu.Items.Add(Ui.Pick("显示窗口", "Show window"), null, delegate { RestorePanel(); });
        trayToggle.Click += delegate { SetArmed(!armed); };
        trayMenu.Items.Add(trayToggle);
        trayAnswer.Click += delegate { RestorePanel(); OpenChat(); };
        trayMenu.Items.Add(trayAnswer);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(Ui.Pick("退出", "Exit"), null, delegate { Close(); });
        tray.ContextMenuStrip = trayMenu;
        tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) RestorePanel();
        };
        tray.BalloonTipClicked += delegate { RestorePanel(); };
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(448, 256);
        status.SetBounds(16, 10, 280, 29);
        status.Font = new Font(Font.FontFamily, 12, FontStyle.Bold);
        destination.SetBounds(17, 42, 414, 23);
        chat.BindingChanged += RefreshTarget;
        RefreshTarget();
        destination.AutoEllipsis = true;
        destination.UseMnemonic = false;
        detail.UseMnemonic = false;

        screens.SetBounds(17, 72, 272, 30);
        screens.DropDownStyle = ComboBoxStyle.DropDownList;
        screens.Items.Add(Ui.Pick("鼠标所在屏幕", "Screen under the pointer"));
        foreach (var screen in originalScreens)
            screens.Items.Add((screen.Primary ? Ui.Pick("主屏 ", "Primary ") : Ui.Pick("副屏 ", "Display ")) + screen.DeviceName.Replace(@"\\.\DISPLAY","") +
                "  " + screen.Bounds.Width + " × " + screen.Bounds.Height);
        screens.SelectedIndex = 0;
        show.SetBounds(302, 70, 129, 31);
        show.Text = Ui.Pick("打开对话", "Open chat");
        show.Enabled = true;
        show.Click += delegate { OpenChat(); };
        toggle.SetBounds(302, 9, 129, 34);
        toggle.FlatStyle = FlatStyle.Flat;
        toggle.FlatAppearance.BorderSize = 0;
        toggle.ForeColor = Color.White;
        toggle.Click += delegate { SetArmed(!armed); };
        textOnly.SetBounds(17, 106, 415, 29);
        textOnly.Text = Ui.Pick("仅发送识别文字（本机 OCR，不上传原图）", "Send recognized text only (local OCR, no image)");
        textOnly.Checked = true;
        textOnly.CheckedChanged += delegate { RefreshPanel(); };
        ocrMode.SetBounds(17, 139, 414, 30);
        ocrMode.DropDownStyle = ComboBoxStyle.DropDownList;
        ocrMode.Items.Add(DocumentOcr.Modes[0]);
        if (DocumentOcr.Configured)
            for(int i=1; i<DocumentOcr.Modes.Length; i++) ocrMode.Items.Add(DocumentOcr.Modes[i]);
        ocrMode.SelectedIndex = DocumentOcr.Configured ? 1 : 0;
        ocrMode.SelectedIndexChanged += delegate { RefreshPanel(); };
        detail.SetBounds(16, 178, 420, 70);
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
        destination.Text = ChatClient.ThreadId==null ? Ui.Pick("请在网页窗口中绑定接收对话", "Open the web window and link a chat.") :
            Ui.Pick("发送到「", "Send to “") + ChatClient.ChatTitle + Ui.Pick("」　","”    ") + ChatClient.ModelLabel;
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
        if (!hasToggle) Report(Ui.Pick("F8 已被占用。请用面板按钮开启和暂停。", "F8 is in use. Use the buttons to start or pause."));
    }
    private void RefreshTray()
    {
        tray.Icon = armed ? armedIcon : pausedIcon;
        tray.Text = Ui.Name + " · " + (textOnly.Checked ? (ocrMode.SelectedIndex > 0 ? "GLM-OCR  " : "Windows OCR  ") : Ui.Pick("原图  ", "Image  ")) + (armed ? Ui.Pick("已开启", "On") : Ui.Pick("已暂停", "Paused")) + (busy ? Ui.Pick("  正在处理", "  Busy") : "");
        trayToggle.Text = (armed ? Ui.Pick("暂停截图", "Pause capture") : Ui.Pick("开启截图", "Enable capture")) + (hasToggle ? "  (F8)" : "");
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
        status.Text = armed ? Ui.Pick("已开启　按 / 发送", "On    Press / to send") : Ui.Pick("已暂停", "Paused");
        status.ForeColor = armed ? Color.FromArgb(161, 57, 20) : Accent;
        toggle.BackColor = armed ? Color.FromArgb(153, 51, 26) : Accent;
        toggle.Text = (armed ? Ui.Pick("暂停", "Pause") : Ui.Pick("开启", "Enable")) + (hasToggle ? "   F8" : "");
        screens.Enabled = !busy;
        textOnly.Enabled = !busy && !armed;
        ocrMode.Enabled = textOnly.Checked && !busy && !armed;
        if (!busy)
            Report(textOnly.Checked
                ? Ui.Pick("开启后按 / 自动发送所选屏幕的全部识别文字，\r\n请先移开敏感内容。更换模式前请先暂停。", "Press / to send all text on the selected screen.\r\nHide sensitive content first. Pause to change modes.")
                : Ui.Pick("开启后按 / 自动发送所选屏幕的完整截图和\r\n“解释一下图片”。更换模式前请先暂停。", "Press / to send the entire selected screen\r\nwith “Please explain this image.”"));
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
            Report(Ui.Pick("/ 键已被占用，未开启。请关闭冲突的热键工具再试。", "The / key is in use. Close the conflicting app and try again."));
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
        NotifyHidden(armed ? (textOnly.Checked ? Ui.Pick("已开启，按 / 自动发送识别文字。", "Press / to send recognized text automatically.") : Ui.Pick("已开启，按 / 发送原图。", "Press / to send the screenshot.")) : Ui.Pick("已暂停，/ 键已恢复正常输入。", "Paused. You can type / normally again."));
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
            if (index < 0) throw new InvalidOperationException(Ui.Pick("请先选择屏幕。", "Select a screen first."));
            var screen = index == 0 ? Screen.FromPoint(Cursor.Position) : originalScreens[index-1];
            Report(Ui.Pick("正在核对「", "Checking “") + ChatClient.ChatTitle + Ui.Pick("」。处理期间会忽略重复按下的 / 键。", "”. Extra presses of / will be ignored."));
            await chat.Explain(delegate {
                if (Array.Find(Screen.AllScreens, s => s.DeviceName == screen.DeviceName && s.Bounds == screen.Bounds) == null)
                    throw new InvalidOperationException(Ui.Pick("显示器布局已更改，请重新打开工具。", "The display layout changed. Restart the app."));
                return CaptureScreen(screen.Bounds);
            }, current.Token, Report, textOnly.Checked, ocrMode.SelectedIndex);
            if (IsDisposed) return;
            Report((textOnly.Checked ? Ui.Pick("文字", "Text") : Ui.Pick("截图", "Screenshot")) + Ui.Pick("已发送到「", " sent to “") + ChatClient.ChatTitle + Ui.Pick("」，可点击“打开对话”查看回答。", "”. Select Open chat to see the reply."));
            NotifyHidden(detail.Text);
        }
        catch (Exception error)
        {
            if (IsDisposed) return;
            SetArmed(false);
            Report(Ui.Pick("已暂停。", "Paused. ") + (error is OperationCanceledException ? Ui.Pick("请检查对话中是否留有草稿。", "Check the chat for an unsent draft.") : error.GetBaseException().Message));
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
            if (!first) { MessageBox.Show(Ui.Pick("工具已经打开，双击系统托盘里的截图解释图标即可显示窗口。", "The app is already running. Double-click its tray icon to open it.")); return; }
            try { ChatClient.LoadBinding(); }
            catch (Exception error) {
                MessageBox.Show(Ui.Pick("对话配置无效。请检查旧版 target.txt 或移除它后重新绑定。\r\n", "Invalid chat settings. Check target.txt or remove it to link a chat again.\r\n") + error.Message, Ui.Name);
                return;
            }
            Application.Run(new EnterShot());
            GC.KeepAlive(mutex);
        }
    }
}
