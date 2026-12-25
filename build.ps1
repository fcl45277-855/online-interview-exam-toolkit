[CmdletBinding()]
param([switch]$Test,[switch]$Package)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '需要 64 位 Windows 和 .NET Framework 4.8。' }
$version='1.0.4402.50'
$hash='CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
$cache=Join-Path $env:LOCALAPPDATA "SlashShot\packages\$version"
$bin=Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $cache,$bin | Out-Null
$pkg=Join-Path $cache 'webview2.nupkg'
if (!(Test-Path -LiteralPath $pkg) -or (Get-FileHash -LiteralPath $pkg -Algorithm SHA256).Hash -ne $hash) {
    $url="https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
    Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $pkg
}
if ((Get-FileHash -LiteralPath $pkg -Algorithm SHA256).Hash -ne $hash) { throw 'WebView2 包校验失败。' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$deps=@{
  'lib/net462/Microsoft.Web.WebView2.Core.dll'='Microsoft.Web.WebView2.Core.dll'
  'lib/net462/Microsoft.Web.WebView2.WinForms.dll'='Microsoft.Web.WebView2.WinForms.dll'
  'runtimes/win-x64/native/WebView2Loader.dll'='WebView2Loader.dll'
  'LICENSE.txt'='WebView2-LICENSE.txt'
  'NOTICE.txt'='WebView2-NOTICE.txt'
}
$zip=[IO.Compression.ZipFile]::OpenRead($pkg)
try {
    foreach ($entry in $deps.Keys) {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($entry),(Join-Path $bin $deps[$entry]),$true)
    }
} finally { $zip.Dispose() }
$src=Join-Path $PSScriptRoot 'src'
$sdkRoot=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
$winmd=Get-ChildItem -LiteralPath $sdkRoot -Filter 'Windows.winmd' -Recurse -ErrorAction SilentlyContinue |
    Where-Object {$_.Directory.Name -match '^10\.0\.\d+\.\d+$'} |
    Sort-Object {[version]$_.Directory.Name} -Descending | Select-Object -First 1
if (!$winmd) { throw '编译 OCR 模块需要 Windows 10 或 11 SDK（Windows.winmd）。' }
$ocrRefs=@('/reference:System.Runtime.dll','/reference:System.Runtime.WindowsRuntime.dll','/reference:System.Runtime.InteropServices.WindowsRuntime.dll',"/reference:$($winmd.FullName)")
$buildArgs=$ocrRefs+@('/utf8output',"$src\LocalOcr.cs","$src\DocumentOcr.cs",'/reference:System.Net.Http.dll','/nologo','/optimize+','/platform:x64','/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll',
    "/reference:$bin\Microsoft.Web.WebView2.Core.dll","/reference:$bin\Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$src\composer.js,composer.js","$src\ChatClient.cs","$src\EnterShot.cs")
& $compiler '/target:winexe' "/out:$bin\SlashShot.exe" @buildArgs
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
Copy-Item -LiteralPath "$PSScriptRoot\target.example.txt","$PSScriptRoot\ocr-engine.example.txt","$PSScriptRoot\README.md" -Destination $bin -Force
Write-Host "Built $bin\SlashShot.exe"
if ($Test) {
    & $compiler '/target:exe' '/main:Offline' "/out:$bin\Offline.exe" @buildArgs "$PSScriptRoot\tests\Offline.cs"
    if ($LASTEXITCODE -ne 0) { throw '测试编译失败。' }
    & "$bin\Offline.exe"
    if ($LASTEXITCODE -ne 0) { throw '离线测试失败。' }
}
if ($Package) {
    $dist=Join-Path $PSScriptRoot 'dist'
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    # Explicit allowlist keeps personal settings and browser data out of releases.
    $files=@('SlashShot.exe','target.example.txt','ocr-engine.example.txt','README.md') + @($deps.Values)
    $paths=$files | ForEach-Object { Join-Path $bin $_ }
    $output=Join-Path $dist 'SlashShot-win-x64.zip'
    Compress-Archive -LiteralPath $paths -DestinationPath $output -Force
    Get-FileHash -LiteralPath $output -Algorithm SHA256
}
