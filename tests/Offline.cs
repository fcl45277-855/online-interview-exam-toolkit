using System;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
class Offline
{
    static void Verify(bool ok,string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS "+name); }
    const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        Verify(!ChatClient.ValidBinding("https://chatgpt.com/","ChatGPT"),"no binding to home page");
        Verify(!ChatClient.ValidBinding("https://other.invalid/c/11111111-1111-4111-8111-111111111111","Title"),"reject outside host");
        Verify(ChatClient.ValidBinding("https://chatgpt.com/c/11111111-1111-4111-8111-111111111111","示例对话"),"existing chat can be bound");
        Verify(DocumentOcr.PickDevice("  Vulkan0: AMD Radeon(TM) 610M (16496 MiB, 15671 MiB free)\n  Vulkan1: NVIDIA GeForce RTX 5070 Ti (11944 MiB, 11176 MiB free)")=="Vulkan1","prefer discrete GPU");
        Verify(DocumentOcr.PickDevice("no devices")=="none","CPU fallback");
        Verify(DocumentOcr.PickDevice("  Vulkan0: NVIDIA (4096 MiB, 1200 MiB free)")=="none","avoid low-memory devices");
        foreach (string invalid in new[] { "https://chatgpt.com.evil.invalid/c/11111111-1111-4111-8111-111111111111", "https://chatgpt.com/c/00000000-0000-0000-0000-000000000000", "https://chatgpt.com/c/not-a-guid" })
        {
            try { ChatClient.Configure(new[] { invalid, "示例对话" }); throw new Exception("Accepted invalid configuration"); }
            catch (FormatException) { Console.WriteLine("PASS invalid target rejected"); }
        }
        ChatClient.Configure(new[] { "https://chatgpt.com/g/g-p-demo/c/11111111-1111-4111-8111-111111111111", "示例对话" });
        using (var f = new ChatClient())
        {
            f.StartPosition=FormStartPosition.Manual;
            f.Location=new Point(-7000,-7000);
            f.Shown += async delegate {
                try { await Run(f); }
                catch (Exception e) {Console.WriteLine(e.ToString()); Environment.ExitCode=1;}
                finally { Application.ExitThread(); }
            };
            Application.Run(f);
        }
    }
    private static byte[] Make(string text)
    {
        using(var image=new Bitmap(1300,210))
        using(var g=Graphics.FromImage(image))
        using(var font=new Font("Microsoft YaHei UI",30))
        using(var ms=new MemoryStream())
        {
            g.Clear(Color.White);
            g.DrawString(text,font,Brushes.Black,38,30);
            image.Save(ms,System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
    }
    static async Task Run(ChatClient f)
    {
        var url = ChatClient.Target;
        Verify(url=="https://chatgpt.com/c/11111111-1111-4111-8111-111111111111","exact thread");
        Verify(ChatClient.IsTarget(url) && ChatClient.IsTarget(url.Replace("/c/","/g/g-p-test/c/")),"standard and project URL");
        Verify(!ChatClient.IsTarget(url+"1") && !ChatClient.IsTarget(url.Replace("com","com.invalid")) && !ChatClient.IsTarget(url.Replace("https","http")),"reject other thread and origin");
        var w=(WebView2)typeof(ChatClient).GetField("web",flags).GetValue(f);
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Path.GetTempPath(),"SlashShot-OfflineTest"));
        await w.EnsureCoreWebView2Async(env);
        var core=w.CoreWebView2;
        core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        string fixture=@"<!doctype html><meta charset=utf-8><title>示例对话</title>
          <form><button type=button id=modelPicker aria-label=""选择 ChatGPT 模型"">6.3 Astra 中</button><div contenteditable=true role=textbox class=ProseMirror><p data-placeholder data-empty-paragraph><span contenteditable=false aria-hidden=true class=ProseMirror-widget>提示文字</span><br></p></div><button id=submitTest type=submit aria-label=发送 disabled>Send</button></form>
          <script>
          let editor=document.querySelector('.ProseMirror'), btn=document.querySelector('#submitTest');
          window.calls=0;window.uploads=0;
          editor.addEventListener('paste',e=>{
            e.preventDefault();window.uploads++;
            let file=e.clipboardData.files[0];
            if(file.type!='image/png'||file.size<20) return;
            editor.insertAdjacentHTML('afterend','<button type=button aria-label=移除 id=file>PNG</button>');
          });
          editor.addEventListener('input',()=>btn.disabled=false);
          btn.onclick=(e)=>{e.preventDefault();
            window.calls++;
            const msg=document.createElement('div');
            msg.dataset.userMessageBubble='true'; msg.dataset.messageId='m'+window.calls;
            msg.innerText=editor.innerText;
            document.body.appendChild(msg);
            editor.innerText='';document.querySelector('#file')?.remove();btn.disabled=true;
          };
          </script>";
        if (Ui.English) fixture=fixture.Replace("选择 ChatGPT 模型","Select ChatGPT model").Replace("6.3 Astra 中","6.3 Astra Medium").Replace("aria-label=发送","aria-label=Send").Replace("aria-label=移除","aria-label=Remove");
        core.WebResourceRequested += delegate(object s,CoreWebView2WebResourceRequestedEventArgs e) {
            e.Response=env.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(fixture)),200,"OK","Content-Type: text/html; charset=utf-8");
        };
        var ready=new TaskCompletionSource<bool>();
        core.NavigationCompleted+=delegate { ready.TrySetResult(true); };
        core.Navigate(url);
        await ready.Task;
        typeof(ChatClient).GetField("started",flags).SetValue(f,true);
        Func<string,Task<string>> js=a=>(Task<string>)typeof(ChatClient).GetMethod("Run",flags).Invoke(f,new object[]{a,""});
        Verify(await js("ready")=="ready","Astra Medium ready");
        await w.ExecuteScriptAsync("document.querySelector('#modelPicker').innerText='6.3 Astra 高'");
        Verify(await js("ready")=="modelMismatch" && await js("attach")=="modelMismatch" && await js("send")=="modelMismatch","block high before capture, upload and submission");
        await w.ExecuteScriptAsync("document.querySelector('#modelPicker').innerText='6.2 Sol 中'");
        Verify(await js("ready")=="modelMismatch","reject different model with Medium");
        await w.ExecuteScriptAsync("document.querySelector('#modelPicker').hidden=true");
        Verify(await js("ready")=="modelWaiting","unavailable picker never sends");
        var legacy=typeof(ChatClient).GetField("legacy",BindingFlags.Static|BindingFlags.NonPublic);
        legacy.SetValue(null,false);
        Verify(await js("ready")=="ready","new binding follows web model without picker");
        legacy.SetValue(null,true);
        await w.ExecuteScriptAsync("document.querySelector('#modelPicker').hidden=false;document.querySelector('#modelPicker').innerText='GPT-6.3 Astra Medium'");
        await w.ExecuteScriptAsync("document.title='另一个对话'");
        Verify(await js("ready")=="wrongTitle","reject wrong title");
        await w.ExecuteScriptAsync("document.title='示例对话';editor.firstChild.append('unfinished')");
        Verify(await js("ready")=="draft","protect draft");
        await w.ExecuteScriptAsync("editor.innerText='';document.body.insertAdjacentHTML('beforeend','<button data-testid=stop-button>Stop</button>')");
        Verify(await js("ready")=="busy","block during response");
        await w.ExecuteScriptAsync("document.querySelector('[data-testid=stop-button]').remove()");
        f.Hide();
        await f.Explain(()=>Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a5KsAAAAASUVORK5CYII="), CancellationToken.None, Console.WriteLine);
        Verify(await w.ExecuteScriptAsync("window.calls===1 && document.querySelector('[data-user-message-bubble]').innerText==='" + Ui.Pick("解释一下图片","Please explain this image.") + "'")=="true","hidden WebView one PNG + exact prompt, one click");
        Verify(await js("send")=="changed","no replay");
        var card = Make(Ui.Pick("请解释这个问题，数据分析是什么？\r\nHello World ABC 12345","What is data analysis?\r\nHello World ABC 12345"));
        var recognized = await LocalOcr.ReadAsync(card,CancellationToken.None);
        Console.WriteLine("Test OCR: " + recognized);
        Verify(recognized.Contains("12345"), "OCR reads test digits");
        await f.Explain(()=> (byte[])card.Clone(), CancellationToken.None, Console.WriteLine, true);
        Verify(await w.ExecuteScriptAsync("window.calls===2 && window.uploads===1 && !document.querySelector('#file') && document.querySelectorAll('[data-user-message-bubble]')[1].innerText.includes('12345') && document.querySelectorAll('[data-user-message-bubble]')[1].innerText.startsWith('" + Ui.Pick("请解释","Please explain") + "')")=="true","OCR sends only text and an explanation request");
        try {
            await f.Explain(()=>Make(""), CancellationToken.None, Console.WriteLine, true);
            throw new Exception("Blank screenshot must not be sent");
        } catch (InvalidOperationException error) { Verify(error.Message.Contains(Ui.Pick("未识别到","No text found")), "blank screenshot rejected"); }
        Verify(await w.ExecuteScriptAsync("window.calls===2 && window.uploads===1 && editor.innerText.trim()===''")=="true","no image fallback or blank draft");
        await w.ExecuteScriptAsync("editor.innerText='draft'");
        bool captured=false;
        try {
            await f.Explain(()=>{captured=true;return (byte[])card.Clone();},CancellationToken.None,Console.WriteLine,true);
            throw new Exception("Draft must not be changed");
        } catch(InvalidOperationException) { Verify(!captured,"draft prevents OCR capture"); }
        await w.ExecuteScriptAsync("editor.innerText=''");
        if (DocumentOcr.Configured)
        {
            await f.Explain(()=> (byte[])card.Clone(),CancellationToken.None,Console.WriteLine,true,1);
            Verify(await w.ExecuteScriptAsync("window.calls===3 && window.uploads===1 && document.querySelectorAll('[data-user-message-bubble]')[2].innerText.includes('12345')")=="true","GLM sends recognized text only");
            try {
                await f.Explain(()=>Make(""),CancellationToken.None,Console.WriteLine,true,1);
                throw new Exception("Blank GLM frame accepted");
            } catch(InvalidOperationException error) { Verify(error.Message.Contains(Ui.Pick("空白","Blank")),"GLM rejects blank frames"); }
        }
        await w.ExecuteScriptAsync("history.replaceState({},'', '/c/another');");
        Verify(await js("ready")=="wrong","refuse navigation");
    }
}
