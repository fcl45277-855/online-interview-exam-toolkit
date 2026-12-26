# Online Interview & Exam Toolkit

[简体中文](README.md) · 线上面试笔试神器

Press `/` to read the selected screen and ask a linked ChatGPT conversation to explain it. The app starts paused in text-only mode. OCR runs locally. Sending the result to ChatGPT requires internet access.

## Download for Windows x64

| Package | What's included |
| --- | --- |
| [Full package with GLM-OCR](https://github.com/fcl45277-855/online-interview-exam-toolkit/releases/latest/download/Online-Interview-Exam-Toolkit-GLM-OCR-win-x64.zip) | Both languages, model weights, vision projector, Vulkan and CPU runtimes. No model setup or separate model download. |
| [Lite package](https://github.com/fcl45277-855/online-interview-exam-toolkit/releases/latest/download/Online-Interview-Exam-Toolkit-win-x64.zip) | Both languages and support for Windows OCR. Install the relevant Windows language pack or connect an external GLM-OCR runtime. |

Requires 64-bit Windows 10 or 11, .NET Framework 4.8, [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) and [Visual C++ x64 Redistributable](https://aka.ms/vs/17/release/vc_redist.x64.exe). The executables are unsigned. Allow 4 GB for the full download and extraction.

## Get started

1. Extract the entire ZIP to a new local folder. Run **`Online Interview & Exam Toolkit.exe`** for English or **`线上面试笔试神器.exe`** for Chinese. Keep the executables with the other files. To change languages, exit from the tray menu and launch the other edition. Both editions share the same model, login and linked conversation. The app language controls the explanation prompt. ChatGPT's website has its own language settings.
2. Sign in to ChatGPT in the app's web window. Open an existing conversation, select **Link this chat** and verify its title and address. For a new conversation, first send a message and wait for a title.
3. When the app says **Ready**, press **F8** to enable capture. Check that the entire selected screen is safe to share. Press **/** on the main keyboard to send immediately. Press **F8** again to pause. Minimize the main window to use the tray controls.
4. To change the destination, pause, select **Open chat**, open a different conversation and link it. Newly linked chats use the model selected on the website.

The binding stays in `%LOCALAPPDATA%\SlashShot\bound-chat.txt` for compatibility. A legacy `target.txt` next to the executable overrides this binding and requires GPT-6.3 Astra Medium. For a fresh setup, extract to a new folder without copying old settings. The bundled `ocr` folder takes priority over external engine settings.

## Choose a recognition mode

Pause capture before changing the mode.

- **Mixed text, math and tables** is the default with the full package.
- **Formula** extracts LaTeX. **Table** preserves rows and columns as HTML. These modes can omit surrounding text. Check small symbols, subscripts, superscripts and merged cells.
- **Windows OCR** reads plain text. The lite package uses this by default without an external engine.
- Clear **Send recognized text only** to send the full image with “Please explain this image.” Restarting restores text-only mode.

The full package tries a dedicated Vulkan GPU with sufficient memory, then falls back to CPU if necessary. CPU processing can take longer. GLM-OCR runs a short-lived server on the loopback interface with a one-time credential. Empty or failed recognition pauses capture without sending the image.

## Optional external GLM-OCR for the lite package

Skip this section for the full package. The external setup requires a Vulkan GPU. Download the following files from their upstream sources and verify the SHA-256 values.

| Tested file | Location | SHA-256 |
| --- | --- | --- |
| [GLM-OCR-Q8_0.gguf](https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578/GLM-OCR-Q8_0.gguf) | Model folder | `45bc244a6446aff850521dc41f18bc8d7105ad5f0c2c8c28af04e7cc4f4d50b1` |
| [mmproj-GLM-OCR-Q8_0.gguf](https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578/mmproj-GLM-OCR-Q8_0.gguf) | Model folder | `9c4b58e33e316ed142eb5dcb41abec3844d3e6e5dc361ffb782c3fa9d175141f` |
| [llama-b13712-bin-win-vulkan-x64.zip](https://github.com/ggml-org/llama.cpp/releases/download/b13712/llama-b13712-bin-win-vulkan-x64.zip) | Extract to the `runtime` subfolder | `af10159ab94a14ed420f0b47107d6e912bf9385e6729e8991a0d27692c9e865b` |

1. Place both GGUF files in the same folder. Check that `runtime\llama-server.exe` and its DLLs are present.
2. In PowerShell in the model folder, run `.\runtime\llama-server.exe --list-devices`. Identify your GPU by name and note its device ID.
3. Copy `ocr-engine.example.txt` to `ocr-engine.txt` next to the application. Put the full model directory path on line one and the device ID on line two, without quotes. Keep this file private.
4. Restart and check for **GLM-OCR · Mixed text, math and tables**. If the GPU is unavailable, select Windows OCR.

## Privacy and limits

- Only use the tool where screen capture and AI assistance are permitted. When enabled, `/` is a global shortcut with no confirmation. Pause before typing paths or URLs. Enter and Shift + / retain their normal behavior.
- Text mode can send text from every visible window and notification on the selected screen. Image mode uploads the full screen. Remove sensitive information and third-party data first.
- The app checks the linked address, title, legacy model, draft and response state. If something goes wrong, inspect the chat and any remaining attachment before retrying. The app will not automatically resend after an uncertain submission. Pausing cannot recall data already uploaded.
- PNGs are created in memory. WebView2 keeps browser data under `%LOCALAPPDATA%\SlashShot\ChatGPTWeb`. Do not share this directory or personal configuration files.
- This independent app relies on website controls that may change. It recognizes selected English and Chinese controls.

## Build and test

Install the Windows 10 or 11 SDK including Windows.winmd to build from source. Close the app and run these commands in PowerShell from the repository root.

```powershell
.\build.ps1 -Test -Package
# Optional full package
.\package-full.ps1
```

The build verifies a pinned WebView2 SDK from NuGet and uses the .NET Framework C# compiler. Both executables go into `bin` and archives into `dist`. Run `.\build.ps1` alone to skip tests and packaging. The full packager accepts `-Cache` and `-Output` and checks the model and runtime hashes.

Offline tests use an isolated WebView2 profile, a local simulated form and generated PNGs. They test chat and model checks, drafts, recognition, blank images, localized prompts and single submission without capturing the desktop or messaging a real conversation.

The archives include Microsoft WebView2 license and notice files. The full package includes [GLM-OCR](https://huggingface.co/zai-org/GLM-OCR) GGUF weights, [llama.cpp](https://github.com/ggml-org/llama.cpp) and LLVM OpenMP. See `ocr/licenses` and the runtime folders for license files.
