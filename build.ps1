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
$buildArgs=$ocrRefs+@('/utf8output',"$src\Ui.cs","$src\LocalOcr.cs","$src\DocumentOcr.cs",'/reference:System.Net.Http.dll','/nologo','/optimize+','/platform:x64','/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll',
    "/reference:$bin\Microsoft.Web.WebView2.Core.dll","/reference:$bin\Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$src\composer.js,composer.js","$src\ChatClient.cs","$src\EnterShot.cs")
$apps=@('线上面试笔试神器.exe','Online Interview & Exam Toolkit.exe')
$docs=@('target.example.txt','ocr-engine.example.txt','README.md','README.en.md')
foreach ($doc in $docs) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $doc) -Destination $bin -Force }
foreach ($app in $apps) {
    $defines=@('/define:CHINESE')
    $testName='Offline.exe'
    if ($app -eq $apps[1]) {
        $defines=@('/define:ENGLISH')
        $testName='Offline.en.exe'
    }
    & $compiler '/target:winexe' @defines "/out:$bin\$app" @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $app" }
    Write-Host "Built $bin\$app"
    if ($Test) {
        & $compiler '/target:exe' @defines '/main:Offline' "/out:$bin\$testName" @buildArgs "$PSScriptRoot\tests\Offline.cs"
        if ($LASTEXITCODE -ne 0) { throw "Test build failed for $app" }
        & "$bin\$testName"
        if ($LASTEXITCODE -ne 0) { throw "Offline tests failed for $app" }
    }
}
if ($Package) {
    $dist=Join-Path $PSScriptRoot 'dist'
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    # Explicit allowlist keeps personal settings and browser data out of releases.
    $files=$apps + $docs + @($deps.Values)
    $paths=$files | ForEach-Object { Join-Path $bin $_ }
    $output=Join-Path $dist 'Online-Interview-Exam-Toolkit-win-x64.zip'
    Compress-Archive -LiteralPath $paths -DestinationPath $output -Force
    Get-FileHash -LiteralPath $output -Algorithm SHA256
}
