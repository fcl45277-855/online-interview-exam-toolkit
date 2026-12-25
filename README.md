# SlashShot 斜杠截图解释

一个 Windows 托盘小工具。开启后，单按主键盘的 `/`，把所选屏幕的完整截图和「解释一下图片」发送到你指定的 ChatGPT 对话。启动时默认暂停。

## 使用

1. 从仓库的 Releases 下载并解压 `SlashShot-win-x64.zip`。保留同一目录中的 DLL。需要 64 位 Windows、.NET Framework 4.8 和 [Microsoft Edge WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)。
2. 在程序目录复制 `target.example.txt`，将副本命名为 `target.txt`，用 UTF-8 保存。第一行填写已有对话的完整网址，第二行填写对话标题。示例里的全零 ID 无效。支持 `https://chatgpt.com/c/<UUID>` 以及 `https://chatgpt.com/g/<项目>/c/<UUID>` 格式，不接受分享链接。
3. 运行 `SlashShot.exe`。首次使用要在独立的 WebView2 窗口登录可访问该对话的 ChatGPT 账号，再点「返回目标对话」。在网页上选择 GPT-6.3 Astra，强度选「中」（Medium）。程序会核对模型，不会自动改动模型或切换到其他模型。账号没有对应选项时无法启用。
4. 选择屏幕，默认为鼠标所在屏幕。显示已就绪后按 **F8** 开启。主面板最小化后保留托盘图标。再次按 **F8** 暂停，或右键托盘图标打开对话、暂停、退出。更改目标后请退出并重启。

## 使用边界

- 开启时 `/` 是全局快捷键，按下即触发，无二次确认。输入路径或网址前先暂停。回车和 `Shift + /` 保持正常输入。
- 图片会发送到 ChatGPT。请先确认整块屏幕都能分享，避免泄露密码、私信或第三方资料。只在允许截图及使用 AI 的场合使用。
- 对话地址、标题、模型不匹配，已有草稿，或正在生成回答时，工具会阻止发送。发生错误时请检查对话和可能保留的附件。若已点击发送但无法确认结果，程序不会自动重发。暂停不能撤回已上传的内容。
- 应用在内存中生成 PNG，不主动写入截图文件。网页会话和缓存由 WebView2 保存在 `%LOCALAPPDATA%\SlashShot\ChatGPTWeb`。不要分享这个目录或个人 `target.txt`。
- 本工具依赖 ChatGPT 网页控件，网页更新或界面语言变化可能导致识别失败。支持中文和英文界面的部分控件。它不是 OpenAI 官方客户端。

## 从源码构建

在仓库根目录打开 PowerShell，执行以下命令。构建脚本会从 NuGet 下载指定版本的 WebView2 SDK，核验 SHA-256，调用 Windows 自带的 .NET Framework C# 编译器。

```powershell
.\build.ps1 -Test -Package
```

程序位于 `bin\SlashShot.exe`，压缩包位于 `dist\SlashShot-win-x64.zip`。只执行 `.\build.ps1` 可跳过测试与打包。重新编译前先退出工具。

离线测试使用独立 WebView2 配置目录、本地模拟表单和一张测试 PNG，拦截页面请求，不截取桌面，也不向真实会话发送消息。测试覆盖目标校验、模型核对、草稿保护、上传、单次提交与重复发送拦截。

发布包附带 Microsoft WebView2 的许可和声明文件。
