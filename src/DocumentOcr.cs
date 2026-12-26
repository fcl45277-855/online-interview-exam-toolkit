using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class DocumentOcr
{
    private static readonly string Config = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocr-engine.txt");
    private static readonly string Bundle=Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ocr");
    internal static bool Bundled { get { return Directory.Exists(Bundle); } }
    public static bool Configured { get { return Bundled || File.Exists(Config); } }
    private static string cachedDevice;
    internal static string PickDevice(string output)
    {
        string best=null;
        long top=-1;
        foreach(Match m in Regex.Matches(output,@"(?m)^\s*(Vulkan\d+):\s*(.*?)\s*\((\d+) MiB,\s*(\d+) MiB free\)"))
        {
            int free;
            if(!int.TryParse(m.Groups[4].Value,out free) || free<3000) continue;
            string name=m.Groups[2].Value;
            long score=free;
            if(Regex.IsMatch(name,@"GeForce|RTX|Quadro|Radeon.*\bRX\b|Arc.*\b[AB]\d{3}",RegexOptions.IgnoreCase)) score+=100000;
            if(score>top) { top=score; best=m.Groups[1].Value; }
        }
        return best ?? "none";
    }
    private static string Detect(string server)
    {
        if(!File.Exists(server) || !File.Exists(Path.Combine(Environment.SystemDirectory,"vulkan-1.dll"))) return "none";
        var psi = new ProcessStartInfo(server,"--list-devices") {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true,
            WorkingDirectory=Path.GetDirectoryName(server)
        };
        try
        {
            using(var p=Process.Start(psi))
            {
                var stdout=p.StandardOutput.ReadToEndAsync();
                var stderr=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(8000)) { p.Kill(); return "none"; }
                return PickDevice(stdout.Result+"\n"+stderr.Result);
            }
        }
        catch(System.ComponentModel.Win32Exception) { return "none"; }
        catch(IOException) { return "none"; }
    }
    public static readonly string[] Modes = { Ui.Pick("Windows OCR  ·  普通文字", "Windows OCR  ·  Plain text"), Ui.Pick("GLM-OCR  ·  综合（文字、公式、表格）", "GLM-OCR  ·  Mixed text, math and tables"),
        Ui.Pick("GLM-OCR  ·  公式专用（LaTeX）", "GLM-OCR  ·  Formula (LaTeX)"), Ui.Pick("GLM-OCR  ·  表格专用（保留行列）", "GLM-OCR  ·  Table (rows and columns)") };
    private static readonly string[] Tasks = { "", "Text Recognition:", "Formula Recognition:", "Table Recognition:" };

    // A new, authenticated loopback worker handles one request. No image is written to disk.
    public static async Task<string> ReadAsync(byte[] png, int mode, CancellationToken stop)
    {
        if(mode == 0) return await LocalOcr.ReadAsync(png,stop);
        if(mode<1 || mode>=Tasks.Length || !Configured)
            throw new InvalidOperationException(Ui.Pick("未配置 GLM-OCR，请检查本机模型或选择 Windows OCR。", "GLM-OCR is unavailable. Check the model or select Windows OCR."));
        stop.ThrowIfCancellationRequested();
        string root, device;
        await Task.Run(delegate { CheckImage(png); },stop);
        if(Bundled)
        {
            root=Bundle;
            if(cachedDevice==null) cachedDevice=await Task.Run(()=>Detect(Path.Combine(root,"runtime","llama-server.exe")),stop);
            device=cachedDevice;
        }
        else
        {
            var cfg=File.ReadAllLines(Config);
            if(cfg.Length<2 || !Path.IsPathRooted(cfg[0]) || !Regex.IsMatch(cfg[1],@"^Vulkan[0-9]+$"))
                throw new InvalidOperationException(Ui.Pick("请检查 ocr-engine.txt 中的模型路径和显卡编号。", "Check the model path and GPU ID in ocr-engine.txt."));
            root=Path.GetFullPath(cfg[0]);
            device=cfg[1];
        }
        if(new Uri(root).IsUnc || !File.Exists(Path.Combine(root,"GLM-OCR-Q8_0.gguf")) ||
           !File.Exists(Path.Combine(root,"mmproj-GLM-OCR-Q8_0.gguf")))
            throw new InvalidOperationException(Ui.Pick("本机 GLM-OCR 文件不完整，请完整解压程序。", "Missing model files. Extract the complete archive."));
        try { return await Infer(png,mode,root,device,stop); }
        catch(Exception error)
        {
            stop.ThrowIfCancellationRequested();
            // Only retry a local hardware failure. The chat page has not received any content yet.
            if(!Bundled || device=="none" || !(error is System.ComponentModel.Win32Exception ||
                error is HttpRequestException || error is TimeoutException || error is WorkerFailure)) throw;
            cachedDevice="none";
        }
        return await Infer(png,mode,root,"none",stop);
    }
    private sealed class WorkerFailure : Exception { public WorkerFailure(string message) : base(message) {} }
    private static async Task<string> Infer(byte[] png,int mode,string root,string device,CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        bool cpu=device=="none";
        var server=Path.Combine(root,cpu?"cpu":"runtime","llama-server.exe");
        if(!File.Exists(server)) throw new WorkerFailure(Ui.Pick("未找到本机识别组件，请完整解压程序。", "Missing OCR components. Extract the complete archive."));
        int port;
        var listener=new TcpListener(IPAddress.Loopback,0);
        try { listener.Start(); port=((IPEndPoint)listener.LocalEndpoint).Port; }
        finally {listener.Stop();}
        string key=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var start=new ProcessStartInfo {
            FileName=server, WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true,
            WindowStyle=ProcessWindowStyle.Hidden,
            Arguments="-m GLM-OCR-Q8_0.gguf --mmproj mmproj-GLM-OCR-Q8_0.gguf "+
              (cpu ? "--device none -ngl 0 --no-mmproj-offload" : "--device "+device+" --mmproj-device "+device+" -ngl 99")+
              " -c 8192 -np 1 --image-max-tokens 4096"+
              " --host 127.0.0.1 --port "+port+" --offline --no-webui --no-slots --no-cache-prompt --no-warmup --log-disable"
        };
        start.EnvironmentVariables["LLAMA_API_KEY"]=key;
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop))
        using(var client=new HttpClient(new HttpClientHandler { UseProxy=false,AllowAutoRedirect=false,UseCookies=false }))
        using(var worker=Process.Start(start))
        using(stop.Register(delegate { try { if (!worker.HasExited) worker.Kill(); } catch(InvalidOperationException) {} }))
        {
            try
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(cpu ? 300 : 120));
                var token=timeout.Token;
                client.BaseAddress=new Uri("http://127.0.0.1:"+port+"/");
                client.Timeout=TimeSpan.FromSeconds(cpu ? 300 : 120);
                await WaitForWorker(worker,client,key,token);
                if(worker.HasExited) throw new WorkerFailure(Ui.Pick("本机识别进程意外退出。", "The local OCR process exited unexpectedly."));
                var json=new JavaScriptSerializer { MaxJsonLength=64000000 };
                var req=new { temperature=0, stream=false, max_tokens=3500,
                    messages=new[] { new { role="user", content=new object[] {
                        new {type="image_url",image_url=new {url="data:image/png;base64,"+Convert.ToBase64String(png)}},
                        new {type="text",text=Tasks[mode]}
                    } } }
                };
                using(var data=new StringContent(json.Serialize(req),Encoding.UTF8,"application/json"))
                using(var response=await client.PostAsync("v1/chat/completions",data,token))
                {
                    if((int)response.StatusCode>=500) throw new WorkerFailure(Ui.Pick("本机推理失败，未发送。", "Local inference failed. Nothing was sent."));
                    if(!response.IsSuccessStatusCode)
                        throw new InvalidOperationException(Ui.Pick("本机识别失败，请减少屏幕中的内容后重试。", "OCR failed. Reduce the amount of visible content and retry."));
                    var result=json.Deserialize<Answer>(await response.Content.ReadAsStringAsync());
                    if(result==null || result.choices==null || result.choices.Length!=1 ||
                        result.choices[0].finish_reason!="stop" || result.choices[0].message==null)
                        throw new InvalidOperationException(Ui.Pick("识别结果不完整，未发送。请缩小识别范围。", "Incomplete result. Nothing was sent. Try a smaller region."));
                    var text=(result.choices[0].message.content??"").Trim();
                    if(string.IsNullOrWhiteSpace(text) || Regex.IsMatch(text,@"(.{6,160})\1{15,}",RegexOptions.Singleline,TimeSpan.FromMilliseconds(500)))
                        throw new InvalidOperationException(Ui.Pick("识别结果为空或异常重复，未发送。", "Empty or repetitive OCR result. Nothing was sent."));
                    token.ThrowIfCancellationRequested();
                    return text;
                }
            }
            catch(OperationCanceledException) {
                if(!stop.IsCancellationRequested)throw new TimeoutException(Ui.Pick("本机模型识别超时，未发送。", "Local OCR timed out. Nothing was sent."));
                throw;
            }
            finally { if(!worker.HasExited) { try { worker.Kill(); } catch(InvalidOperationException) {} } }
        }
    }

    static async Task WaitForWorker(Process worker,HttpClient client,string key,CancellationToken token)
    {
        for(int i=0;i<180;i++)
        {
            await Task.Delay(200,token);
            if(worker.HasExited) throw new WorkerFailure(Ui.Pick("GLM-OCR 无法启动，请检查 Visual C++ x64 运行库，或切换 Windows OCR。", "GLM-OCR could not start. Check the Visual C++ x64 runtime or choose Windows OCR."));
            try
            {
                using(var health=await client.GetAsync("health",token))
                    if(!health.IsSuccessStatusCode)continue;
                using(var probe=await client.GetAsync("v1/models",token))
                    if(probe.StatusCode!=HttpStatusCode.Unauthorized)
                        throw new InvalidOperationException(Ui.Pick("未确认本地模型的访问限制，已停止。", "Local access controls could not be confirmed. Stopped."));
                client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
                using(var models=await client.GetAsync("v1/models",token))
                    if(!models.IsSuccessStatusCode)throw new InvalidOperationException(Ui.Pick("无法验证本机识别进程。", "Could not verify the local OCR process."));
                return;
            }
            catch(HttpRequestException){client.DefaultRequestHeaders.Authorization=null;}
        }
        throw new TimeoutException(Ui.Pick("本机模型启动超时，请稍后重试。", "The model took too long to start. Please try again."));
    }
    static void CheckImage(byte[] png)
    {
        using(var ms=new MemoryStream(png))
        using(var b=new Bitmap(ms))
        {
            int lo=255,hi=0;
            for(int y=0;y<b.Height;y+=Math.Max(1,b.Height/240))
                for(int x=0;x<b.Width;x+=Math.Max(1,b.Width/320))
                {
                    var p=b.GetPixel(x,y);
                    int v=(p.R+p.G+p.B)/3;
                    lo=Math.Min(lo,v);hi=Math.Max(hi,v);
                    if(hi-lo>=12)return;
                }
        }
        throw new InvalidOperationException(Ui.Pick("截图空白或对比度过低，未发送。", "Blank or low-contrast image. Nothing was sent."));
    }
    public sealed class Answer {public Choice[] choices {get;set;}}
    public sealed class Choice {public string finish_reason {get;set;} public Message message {get;set;}}
    public sealed class Message {public string content {get;set;}}
}
