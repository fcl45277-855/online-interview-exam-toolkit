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
          window.calls=0;
          editor.addEventListener('paste',e=>{
            e.preventDefault();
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
            editor.innerText='';document.querySelector('#file').remove();btn.disabled=true;
          };
          </script>";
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
        Verify(await w.ExecuteScriptAsync("window.calls===1 && document.querySelector('[data-user-message-bubble]').innerText==='解释一下图片'")=="true","hidden WebView one PNG + exact prompt, one click");
        Verify(await js("send")=="changed","no replay");
        await w.ExecuteScriptAsync("history.replaceState({},'', '/c/another');");
        Verify(await js("ready")=="wrong","refuse navigation");
    }
}
