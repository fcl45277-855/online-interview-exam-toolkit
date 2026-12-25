# SlashShot 斜杠截图解释

一个 Windows 托盘小工具。开启后，单按主键盘的 `/`，在本机识别所选屏幕上的文字，自动把文字和解释请求发送到指定 ChatGPT 对话。启动时默认暂停，默认选择文字模式。

[下载 Windows x64 最新版](https://github.com/fcl45277-855/slash-shot/releases/latest/download/SlashShot-win-x64.zip) · [版本记录](https://github.com/fcl45277-855/slash-shot/releases)

**从 v1.0.0 升级**　退出托盘程序，解压到新文件夹，将原有的 `target.txt` 复制过去。新版启动后默认只发送识别文字。需要继续发送截图时，在暂停状态下取消勾选「仅发送识别文字」。

## 使用

1. 从仓库的 Releases 下载并解压 `SlashShot-win-x64.zip`。保留同一目录中的 DLL。需要 64 位 Windows、.NET Framework 4.8 和 [Microsoft Edge WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)。
2. 在程序目录复制 `target.example.txt`，将副本命名为 `target.txt`，用 UTF-8 保存。第一行填写已有对话的完整网址，第二行填写对话标题。示例里的全零 ID 无效。支持 `https://chatgpt.com/c/<UUID>` 以及 `https://chatgpt.com/g/<项目>/c/<UUID>` 格式，不接受分享链接。
3. 运行 `SlashShot.exe`。首次使用要在独立的 WebView2 窗口登录可访问该对话的 ChatGPT 账号，再点「返回目标对话」。在网页上选择 GPT-6.3 Astra，强度选「中」（Medium）。程序会核对模型，不会自动改动模型或切换到其他模型。账号没有对应选项时无法启用。
4. 选择屏幕，默认为鼠标所在屏幕。显示已就绪后按 **F8** 开启。主面板最小化后保留托盘图标。再次按 **F8** 暂停，或右键托盘图标打开对话、暂停、退出。更改目标后请退出并重启。

## 两种发送模式

- **仅文字（默认）**：按 `/` 后自动识别整屏，直接发送解释请求和识别文字，无预览、不附加原图。图片在本机内存中处理。若识别为空或出错，工具会暂停，不会改发原图。中文、英文、数字支持情况取决于本机 OCR 语言包。图表、公式、代码缩进及多栏排版可能丢失或误识别。
- **原图**：暂停时取消勾选「仅发送识别文字」，重新开启后按 `/` 会发送整张截图和「解释一下图片」。重新启动应用会回到文字模式。

## 可选的本地 GLM-OCR

没有配置 GLM-OCR 时，程序使用 Windows OCR，需要安装对应的 Windows 文字识别语言包。要使用公式和表格识别，请准备支持 Vulkan 的显卡，并下载下列三个文件，总下载量约 1.47 GB。请勿使用他人提供的可执行文件或配置。

| 已测试的文件 | 放置位置 | SHA-256 |
| --- | --- | --- |
| [GLM-OCR-Q8_0.gguf](https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578/GLM-OCR-Q8_0.gguf) | 保存至模型目录 | `45bc244a6446aff850521dc41f18bc8d7105ad5f0c2c8c28af04e7cc4f4d50b1` |
| [mmproj-GLM-OCR-Q8_0.gguf](https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578/mmproj-GLM-OCR-Q8_0.gguf) | 保存至模型目录 | `9c4b58e33e316ed142eb5dcb41abec3844d3e6e5dc361ffb782c3fa9d175141f` |
| [llama-b13712-bin-win-vulkan-x64.zip](https://github.com/ggml-org/llama.cpp/releases/download/b13712/llama-b13712-bin-win-vulkan-x64.zip) | 解压至模型目录下的 `runtime` 子目录 | `af10159ab94a14ed420f0b47107d6e912bf9385e6729e8991a0d27692c9e865b` |

1. 新建一个本地模型目录，把两个 GGUF 文件放在一起。解压运行包后，确保模型目录内有 `runtime\llama-server.exe` 和配套 DLL。
2. 在模型目录打开 PowerShell，运行 `.\runtime\llama-server.exe --list-devices`，记下需要的显卡编号。多显卡设备上要根据显卡名称选择，编号不一定是 `Vulkan0`。
3. 在程序目录复制 `ocr-engine.example.txt` 为 `ocr-engine.txt`，第一行填写模型目录的绝对路径，第二行填写显卡编号。不要加引号。配置仅供本机使用。
4. 重启应用，确认下拉框显示「GLM-OCR · 综合」。暂停后可切换识别方式。若显卡不可用，可选 Windows OCR。

- 综合模式用于文字、公式与表格混排。公式和表格专用模式适合以单个公式或一张表格为主的画面，可能漏掉其他文字。公式可输出 LaTeX，表格可输出 HTML 文本。
- 每次识别会启动只监听本机回环地址的短时推理进程，使用一次性凭据。结束后释放显存。模型文件不随程序打包。
- 小字号、密集多列、合并单元格和上下标仍可能识别错误，模型也可能生成图片中没有的内容。请核对关键数字和公式。

## 使用边界

- 开启时 `/` 是全局快捷键，按下即触发，无二次确认。输入路径或网址前先暂停。回车和 `Shift + /` 保持正常输入。
- 文字模式会发送全屏识别内容，包括其他窗口和通知中的文字。原图模式会上传完整截图。请先确认整块屏幕都能分享，避免泄露密码、私信或第三方资料。只在允许截图及使用 AI 的场合使用。
- 对话地址、标题、模型不匹配，已有草稿，或正在生成回答时，工具会阻止发送。发生错误时请检查对话和可能保留的附件。若已点击发送但无法确认结果，程序不会自动重发。暂停不能撤回已上传的内容。
- 应用在内存中生成 PNG，不主动写入截图文件。网页会话和缓存由 WebView2 保存在 `%LOCALAPPDATA%\SlashShot\ChatGPTWeb`。不要分享这个目录或个人 `target.txt`。
- 本工具依赖 ChatGPT 网页控件，网页更新或界面语言变化可能导致识别失败。支持中文和英文界面的部分控件。它不是 OpenAI 官方客户端。

## 从源码构建

从源码编译需要预先安装 Windows 10 或 11 SDK（含 Windows.winmd），运行发布包无需 SDK。请在仓库根目录打开 PowerShell，执行以下命令。构建脚本会从 NuGet 下载指定版本的 WebView2 SDK，核验 SHA-256，调用 Windows 自带的 .NET Framework C# 编译器。

```powershell
.\build.ps1 -Test -Package
```

程序位于 `bin\SlashShot.exe`，压缩包位于 `dist\SlashShot-win-x64.zip`。只执行 `.\build.ps1` 可跳过测试与打包。重新编译前先退出工具。

离线测试使用独立 WebView2 配置目录、本地模拟表单和生成的测试 PNG，拦截页面请求，不截取桌面，也不向真实会话发送消息。测试覆盖目标校验、模型核对、草稿保护、本地识别、文字和原图两条发送路径、空白截图拦截及单次提交。

发布包附带 Microsoft WebView2 的许可和声明文件。
