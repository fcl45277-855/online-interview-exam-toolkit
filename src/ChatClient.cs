using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class ChatClient : Form
{
    public static string ThreadId { get; private set; }
    public static string ChatTitle { get; private set; }
    private static readonly string SavedFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SlashShot","bound-chat.txt");
    private static readonly string LegacyFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"target.txt");
    private static bool legacy;
    public static string Target { get { return ThreadId==null ? "https://chatgpt.com/" : "https://chatgpt.com/c/" + ThreadId; } }
    public static string ModelLabel { get { return legacy ? "GPT-6.3 Astra Medium" : "使用网页当前模型"; } }
    public event Action BindingChanged;
    public static void LoadBinding()
    {
        var path=File.Exists(LegacyFile) ? LegacyFile : SavedFile;
        if(!File.Exists(path)) return;
        Configure(File.ReadAllLines(path));
        legacy=path==LegacyFile;
    }
    internal static bool ValidBinding(string source,string title)
    {
        Guid id;
        return Guid.TryParseExact(ExtractThread(source),"D",out id) && id!=Guid.Empty &&
            !string.IsNullOrWhiteSpace(title) && title.IndexOfAny(new[]{'\r','\n','\0'})<0 &&
            title.Trim()!="ChatGPT";
    }
    private void BindCurrent()
    {
        if (sending || !started || legacy) return;
        var page=web.CoreWebView2;
        string url=page.Source, title=page.DocumentTitle.Trim();
        if(!ValidBinding(url,title))
        {
            UpdateStatus("请先登录并打开一条已有的 ChatGPT 对话。");
            return;
        }
        var id=ExtractThread(url);
        if(MessageBox.Show(this,"将截图内容发送到「"+title+"」？\r\n\r\nhttps://chatgpt.com/c/"+id+
            "\r\n\r\n使用网页当前模型。绑定后仍需按 F8 开启。","确认接收对话",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
        if(sending || !Visible || page.Source!=url || page.DocumentTitle.Trim()!=title) return;
        try {
            var lines=new[]{"https://chatgpt.com/c/"+id,title};
            Directory.CreateDirectory(Path.GetDirectoryName(SavedFile));
            File.WriteAllLines(SavedFile,lines);
            Configure(lines);
            legacy=false;
            version++;
            UpdateStatus("正在核对接收对话");
            if(BindingChanged!=null) BindingChanged();
            timer.Start();
        } catch(Exception error) { MessageBox.Show(this,error.Message,"无法保存对话"); }
    }
    public static void Configure(string[] lines)
    {
        Guid id;
        if (lines.Length < 2 || string.IsNullOrWhiteSpace(lines[1]) ||
            !Guid.TryParseExact(ExtractThread(lines[0].Trim()), "D", out id) || id == Guid.Empty)
            throw new FormatException("请填写有效的 chatgpt.com 对话地址和非空标题。");
        legacy=true;
        ThreadId = id.ToString("D");
        ChatTitle = lines[1].Trim();
    }
    private readonly WebView2 web = new WebView2();
    private readonly Label hint = new Label();
    private readonly Button back = new Button();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval=1500 };
    private readonly string script;
    private bool started, loading, checking, sending;
    private int version;
    public bool Ready { get; private set; }
    public string Status { get; private set; }

    public ChatClient()
    {
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("composer.js")))
            script = reader.ReadToEnd().Trim();
        Font = new Font("Microsoft YaHei UI", 10f);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(Math.Min(1100, Screen.PrimaryScreen.WorkingArea.Width), Math.Min(820, Screen.PrimaryScreen.WorkingArea.Height));
        MinimumSize = new Size(720,380);
        var bar = new Panel { Height=62, Dock=DockStyle.Top, BackColor=Color.White, Padding=new Padding(10,6,10,6) };
        back.Text = "返回目标对话";
        back.Dock = DockStyle.Right;
        back.Width = 125;
        back.Click += delegate { if (started) web.CoreWebView2.Navigate(Target); else InitializeBrowser(); };
        var close = new Button { Text="收起到托盘", Dock=DockStyle.Right, Width=120 };
        close.Click += delegate { Hide(); };
        hint.Dock = DockStyle.Fill;
        hint.TextAlign = ContentAlignment.MiddleLeft;
        hint.AutoEllipsis = true;
        bar.Controls.Add(hint);
        if (!legacy)
        {
            var bind=new Button { Text="绑定当前对话", Dock=DockStyle.Right, Width=128 };
            bind.Click += delegate { BindCurrent(); };
            bar.Controls.Add(bind);
        }
        bar.Controls.Add(back);
        bar.Controls.Add(close);
        web.Dock = DockStyle.Fill;
        Controls.Add(web);
        Controls.Add(bar);
        timer.Tick += async delegate { await Check(); };
        UpdateStatus("等待加载");
    }
    public void OpenChat()
    {
        if (sending) return;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        if (!started && !loading) InitializeBrowser();
    }
    private async void InitializeBrowser()
    {
        if (loading || started) return;
        loading = true;
        UpdateStatus("正在打开 ChatGPT");
        try
        {
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlashShot", "ChatGPTWeb");
            var env = await CoreWebView2Environment.CreateAsync(null, profile);
            if (IsDisposed) return;
            await web.EnsureCoreWebView2Async(env);
            if (IsDisposed) return;
            var core = web.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e) {
                Uri u;
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out u) || u.Scheme != "https") { e.Cancel=true; return; }
                version++;
                UpdateStatus("正在加载 " + u.Host);
            };
            core.SourceChanged += delegate { version++; UpdateStatus("正在核对对话"); };
            core.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e) {
                if (!e.IsSuccess) UpdateStatus("网页加载失败 " + e.WebErrorStatus + "，请点击返回目标对话重试");
                else { UpdateStatus("正在核对对话"); timer.Start(); }
            };
            started = true;
            core.Navigate(Target);
        }
        catch (Exception ex) { if (!IsDisposed) UpdateStatus("无法打开网页 " + ex.GetBaseException().Message); }
        finally { loading=false; }
    }
    private void UpdateStatus(string s)
    {
        Status = s;
        Ready = s == Describe("ready");
        Text = (ChatTitle ?? "SlashShot") + "  |  " + s;
        var url = web.Source;
        hint.Text = "目标　" + (ChatTitle ?? "尚未绑定") + "     " + (url == null ? "" : url.Host) + "\r\n" + s;
    }
    private static string ExtractThread(string url)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
            uri.Host!="chatgpt.com" || uri.UserInfo.Length!=0) return null;
        var path = uri.AbsolutePath.TrimEnd('/').Split('/');
        return (path.Length==3 || (path.Length==5 && path[1]=="g" && path[2].Length>0))
            && path[path.Length-2]=="c" ? path[path.Length-1] : null;
    }
    internal static bool IsTarget(string url)
    {
        return ThreadId != null && ExtractThread(url) == ThreadId;
    }
    private async Task<string> Run(string action, string payload)
    {
        if (!started || IsDisposed) return "waiting";
        if(ThreadId==null) return "unbound";
        string source = web.CoreWebView2.Source;
        if (!IsTarget(source)) return source.Contains("/auth") || source.Contains("login") ? "login" : "wrong";
        int now = version;
        var titleJson = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(ChatTitle);
        string value = await web.ExecuteScriptAsync(script + "('" + action + "','" + ThreadId + "','" + payload + "'," + titleJson + "," + (legacy ? "true":"false") + ")");
        return now == version ? value.Trim('"') : "changed";
    }
    private static string Describe(string result)
    {
        switch (result)
        {
            case "ready": return "已就绪　" + ModelLabel + "　按 F8 开启 / 键截图";
            case "modelWaiting": return "等待确认 GPT-6.3 Astra Medium，请关闭模型菜单";
            case "modelMismatch": return "截图已暂停，请在输入框选择 GPT-6.3 Astra，强度选「中」（Medium）";
            case "unbound": return "登录后打开已有对话，点击「绑定当前对话」。";
            case "login": return "请登录同一 ChatGPT 账号，再点击返回目标对话";
            case "wrong": return "请登录 ChatGPT，并点击返回目标对话";
            case "wrongTitle": return "尚未核对到「" + ChatTitle + "」，请确认登录账号与标题";
            case "draft": return "对话里有草稿或附件，请先处理";
            case "busy": return "对话正在生成回答，请稍后再试";
            case "dialog": return "请先处理网页中的弹窗";
            case "waiting": return "等待输入框，请确认登录状态或重新加载对话";
            case "changed": return "页面或输入内容变化，请打开对话检查";
            case "empty": return "未识别到有效文字，未发送。";
            case "failed": return "提交出错，请打开对话检查";
            default: return "无法确认网页状态，请打开对话检查";
        }
    }
    private async Task Check()
    {
        if (checking || sending || IsDisposed || !started || (!Visible && Ready)) return;
        checking = true;
        try
        {
            string state = await Run("ready", "");
            if (!IsDisposed && !sending) UpdateStatus(Describe(state));
        }
        catch { if (!IsDisposed) UpdateStatus("网页不可用，请重新打开工具"); }
        finally { checking=false; }
    }
    private async Task WaitFor(string step, string expected, int count, CancellationToken stop)
    {
        for(int i=0; i<count; i++)
        {
            await Task.Delay(400, stop);
            var state=await Run(step, "");
            if (state==expected) return;
            if (state!="pending") throw new InvalidOperationException(Describe(state));
        }
        throw new TimeoutException("等待网页提交超时，请检查对话草稿。");
    }
    public async Task Explain(Func<byte[]> capture, CancellationToken stop, Action<string> report, bool textOnly=false, int ocrMode=0)
    {
        byte[] bytes = null;
        sending=true;
        bool clicked=false;
        try
        {
            var result=await Run("ready","");
            stop.ThrowIfCancellationRequested();
            if (result!="ready") throw new InvalidOperationException(Describe(result));
            bytes=capture();
            if (textOnly)
            {
                report("正在本机识别，原图不会上传。\r\n" + DocumentOcr.Modes[ocrMode]);
                string content=await DocumentOcr.ReadAsync(bytes,ocrMode,stop);
                Array.Clear(bytes,0,bytes.Length);
                bytes=null;
                stop.ThrowIfCancellationRequested();
                report("已识别 " + content.Length + " 个字符，正在提交文字。");
                byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(content);
                try { result=await Run("ocr",Convert.ToBase64String(utf8)); }
                finally { Array.Clear(utf8,0,utf8.Length); }
                if (result!="filled") throw new InvalidOperationException(Describe(result));
            }
            else
            {
                report("正在上传到「" + ChatTitle + "」。请勿重复按 / 键。");
                result=await Run("attach",Convert.ToBase64String(bytes));
                if (result!="attaching") throw new InvalidOperationException(Describe(result));
                await WaitFor("fill","filled",30,stop);
            }
            await WaitFor("send","clicked",textOnly ? 35 : 225,stop);
            clicked=true;
            report("已点击发送，正在核对对话记录。");
            await WaitFor("confirmed","sent",40,stop);
        }
        catch
        {
            if (!IsDisposed) UpdateStatus("请打开对话检查状态");
            if (clicked) throw new InvalidOperationException("已点击发送，结果未确认。请先查看对话，避免重复发送。");
            throw;
        }
        finally
        {
            if(bytes!=null) Array.Clear(bytes,0,bytes.Length);
            sending=false;
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; Hide(); }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
