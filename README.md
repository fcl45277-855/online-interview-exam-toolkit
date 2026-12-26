# 线上面试笔试神器

[English](README.en.md) · Online Interview & Exam Toolkit

两个下载包都含中英文版。切换语言时，在托盘菜单中退出程序，再打开另一语言的启动程序。两版共用模型、登录状态和对话绑定，界面与解释请求使用所选语言。

在 Windows 上按 `/` 识别屏幕文字，请你选定的 ChatGPT 对话解释。程序启动时暂停，默认只发文字。完整包开箱即用，模型在本机运行。

## 下载

| Windows x64 | 适用场景 |
| --- | --- |
| **[完整版，内置 GLM-OCR](https://github.com/fcl45277-855/online-interview-exam-toolkit/releases/latest/download/Online-Interview-Exam-Toolkit-GLM-OCR-win-x64.zip)** | 推荐。含模型、视觉投影器、Vulkan 及 CPU 运行组件。无需手动配置模型或显卡。 |
| [轻量版](https://github.com/fcl45277-855/online-interview-exam-toolkit/releases/latest/download/Online-Interview-Exam-Toolkit-win-x64.zip) | 使用 Windows OCR，需有对应语言包。可接入已有的 GLM-OCR。 |

需要 64 位 Windows 10/11、.NET Framework 4.8、[WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/) 和 [Visual C++ x64 运行库](https://aka.ms/vs/17/release/vc_redist.x64.exe)。大多数近期 Windows 电脑已安装这些组件。程序未签名。建议为完整包的下载与解压预留 4 GB。

## 首次使用

1. 将 ZIP **完整解压到本机新文件夹**，双击 `线上面试笔试神器.exe`（中文）或 `Online Interview & Exam Toolkit.exe`（英文）。不要从压缩包里直接运行，也不要单独移动 EXE。
2. 在程序的网页窗口登录自己的 ChatGPT 账号，打开已有对话，点「绑定当前对话」并核对标题和地址。如需使用新对话，先在网页中发一条消息，等标题生成后再绑定。
3. 显示「已就绪」后按 **F8** 开启。确认所选屏幕没有敏感信息，单按主键盘 **/** 即可发送。再按 **F8** 暂停。主面板最小化后可通过托盘图标操作。
4. 如要换对话，暂停后打开网页窗口，选另一条对话并重新绑定。新绑定使用网页当前模型。ChatGPT 登录和请求解释需要联网。

绑定信息保存在当前 Windows 用户的 `%LOCALAPPDATA%\SlashShot\bound-chat.txt`，不随程序分享。旧版程序目录内的 `target.txt` 优先于本机绑定，并继续限定 GPT-6.3 Astra Medium。要使用新绑定功能，请在新文件夹解压并启动，不复制旧配置。完整包自带的 `ocr` 目录优先于外置引擎配置。

## 识别方式

- **综合** 为完整包默认模式，适合混合文字、公式和表格的页面。
- **公式专用** 以 LaTeX 表达公式，**表格专用** 以 HTML 文本保留行列。专用模式适合单一内容，可能遗漏周围文字。小字号、上下标、合并单元格仍可能识别有误，请核对关键数据。
- **Windows OCR** 适合普通文字。轻量版没有外置引擎时默认使用此模式。
- 暂停后可切换模式。若取消勾选「仅发送识别文字」，工具将改发完整截图和「解释一下图片」。重启后恢复文字模式。

本地 GLM-OCR 会优先尝试显存充足的独立显卡。未发现合适的 Vulkan 设备或显卡推理进程启动失败时，完整版会尝试 CPU，速度可能较慢。每次使用仅在本机回环地址启动短时推理进程，使用一次性凭据。模型文件不会在首次运行时另行下载。识别失败或结果为空时，工具会暂停，不会改发原图。

## 轻量版接入外置 GLM-OCR（可选）

完整包请跳过此节。要使用公式和表格识别，请准备支持 Vulkan 的显卡，并下载下列三个文件，总下载量约 1.47 GB。请勿使用他人提供的可执行文件或配置。

| 已测试的文件 | 放置位置 | SHA-256 |
| --- | --- | --- |
| [GLM-OCR-Q8_0.gguf](https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578/GLM-OCR-Q8_0.gguf) | 保存至模型目录 | `45bc244a6446aff850521dc41f18bc8d7105ad5f0c2c8c28af04e7cc4f4d50b1` |
| [mmproj-GLM-OCR-Q8_0.gguf](https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578/mmproj-GLM-OCR-Q8_0.gguf) | 保存至模型目录 | `9c4b58e33e316ed142eb5dcb41abec3844d3e6e5dc361ffb782c3fa9d175141f` |
| [llama-b13712-bin-win-vulkan-x64.zip](https://github.com/ggml-org/llama.cpp/releases/download/b13712/llama-b13712-bin-win-vulkan-x64.zip) | 解压至模型目录下的 `runtime` 子目录 | `af10159ab94a14ed420f0b47107d6e912bf9385e6729e8991a0d27692c9e865b` |

1. 新建一个本地模型目录，把两个 GGUF 文件放在一起。解压运行包后，确保模型目录内有 `runtime\llama-server.exe` 和配套 DLL。
2. 在模型目录打开 PowerShell，运行 `.\runtime\llama-server.exe --list-devices`，记下需要的显卡编号。多显卡设备上要根据显卡名称选择，编号不一定是 `Vulkan0`。
3. 在程序目录复制 `ocr-engine.example.txt` 为 `ocr-engine.txt`，第一行填写模型目录的绝对路径，第二行填写显卡编号。不要加引号。配置仅供本机使用。
4. 重启应用，确认下拉框显示「GLM-OCR · 综合」。暂停后可切换识别方式。若显卡不可用，可选 Windows OCR。

## 使用边界

- 开启时 `/` 是全局快捷键，按下即触发，无二次确认。输入路径或网址前先暂停。回车和 `Shift + /` 保持正常输入。
- 文字模式会发送全屏识别内容，包括其他窗口和通知中的文字。原图模式会上传完整截图。请先确认整块屏幕都能分享，避免泄露密码、私信或第三方资料。只在允许截图及使用 AI 的场合使用。
- 对话地址、标题或旧版固定模型不匹配，已有草稿，或正在生成回答时，工具会阻止发送。发生错误时请检查对话和可能保留的附件。若已点击发送但无法确认结果，程序不会自动重发。暂停不能撤回已上传的内容。
- 应用在内存中生成 PNG，不主动写入截图文件。网页会话和缓存由 WebView2 保存在 `%LOCALAPPDATA%\SlashShot\ChatGPTWeb`。不要分享这个目录或个人 `target.txt`。
- 本工具依赖 ChatGPT 网页控件，网页更新或界面语言变化可能导致识别失败。支持中文和英文界面的部分控件。它不是 OpenAI 官方客户端。

## 从源码构建

从源码编译需要预先安装 Windows 10 或 11 SDK（含 Windows.winmd），运行发布包无需 SDK。请在仓库根目录打开 PowerShell，执行以下命令。构建脚本会从 NuGet 下载指定版本的 WebView2 SDK，核验 SHA-256，调用 Windows 自带的 .NET Framework C# 编译器。

```powershell
.\build.ps1 -Test -Package
```

两个启动程序都位于 `bin` 目录，压缩包位于 `dist\Online-Interview-Exam-Toolkit-win-x64.zip`。只执行 `.\build.ps1` 可跳过测试与打包。重新编译前先退出工具。

离线测试使用独立 WebView2 配置目录、本地模拟表单和生成的测试 PNG，拦截页面请求，不截取桌面，也不向真实会话发送消息。测试覆盖目标校验、模型核对、草稿保护、本地识别、文字和原图两条发送路径、空白截图拦截及单次提交。

发布包附带 Microsoft WebView2 的许可和声明文件。

如需自行制作完整包，先运行以上构建命令，再运行 `.\package-full.ps1`。默认从固定的上游版本下载并校验模型及运行时。可用 `-Cache` 指定依赖缓存位置，`-Output` 指定输出目录。完整包包含 [GLM-OCR](https://huggingface.co/zai-org/GLM-OCR) 的 GGUF 权重、[llama.cpp](https://github.com/ggml-org/llama.cpp) 和 LLVM OpenMP，授权文件在 `ocr/licenses` 和对应的运行组件目录中。
