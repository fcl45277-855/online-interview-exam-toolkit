[CmdletBinding()]
param(
    [string]$Cache=(Join-Path $env:LOCALAPPDATA 'SlashShot\packages\glm-q8'),
    [string]$Output=(Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$lite=Join-Path $PSScriptRoot 'dist\Online-Interview-Exam-Toolkit-win-x64.zip'
if (!(Test-Path -LiteralPath $lite)) {throw 'Run .\build.ps1 -Test -Package first.'}
New-Item -ItemType Directory -Force -Path $Cache,$Output | Out-Null
$Cache=(Resolve-Path -LiteralPath $Cache).Path
$Output=(Resolve-Path -LiteralPath $Output).Path
$hf='https://huggingface.co/ggml-org/GLM-OCR-GGUF/resolve/65a42de1148dbed2297e922b5dbc7d9b70c36578'
$github='https://github.com/ggml-org/llama.cpp/releases/download/b13712'
$files=@(
    @('GLM-OCR-Q8_0.gguf','45bc244a6446aff850521dc41f18bc8d7105ad5f0c2c8c28af04e7cc4f4d50b1',$hf,''),
    @('mmproj-GLM-OCR-Q8_0.gguf','9c4b58e33e316ed142eb5dcb41abec3844d3e6e5dc361ffb782c3fa9d175141f',$hf,''),
    @('llama-b13712-bin-win-vulkan-x64.zip','af10159ab94a14ed420f0b47107d6e912bf9385e6729e8991a0d27692c9e865b',$github,'runtime'),
    @('llama-b13712-bin-win-cpu-x64.zip','6581956c33d377e206cb29090cbc36266412b47c2e9a20f710739e7f1ab3957a',$github,'cpu')
)
foreach($f in $files) {
    $path=Join-Path $Cache $f[0]
    if (!(Test-Path -LiteralPath $path)) {
        $tempFile=$path+'.partial'
        curl.exe --fail --location --retry 3 --show-error --silent --output $tempFile "$($f[2])/$($f[0])"
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $tempFile).Hash -ne $f[1]) {throw "Download failed: $($f[0])"}
        Move-Item -LiteralPath $tempFile -Destination $path
    }
    if ((Get-FileHash -LiteralPath $path).Hash -ne $f[1]) {throw "Hash mismatch: $($f[0])"}
    Write-Host "Verified $($f[0])"
}
$outFile=Join-Path $Output 'Online-Interview-Exam-Toolkit-GLM-OCR-win-x64.zip'
$stageFile=$outFile+'.partial'
$level=[IO.Compression.CompressionLevel]::Fastest
function Copy-ArchiveFiles($inputPath,$prefix,$filter) {
    $inputZip=[IO.Compression.ZipFile]::OpenRead($inputPath)
    try {
        foreach($e in $inputZip.Entries) {
            if ($e.FullName -cnotmatch $filter){continue}
            $target=$zip.CreateEntry($prefix+$e.FullName,$level)
            $from=$e.Open()
            $to=$target.Open()
            try { $from.CopyTo($to) } finally { $to.Dispose(); $from.Dispose() }
        }
    } finally { $inputZip.Dispose() }
}
$stream=[IO.File]::Open($stageFile,[IO.FileMode]::Create)
try {
    $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
    try {
        Copy-ArchiveFiles $lite '' '^(线上面试笔试神器\.exe|Online Interview & Exam Toolkit\.exe|README(?:\.en)?\.md|(?:target|ocr-engine)\.example\.txt|Microsoft\.Web\.WebView2\.(Core|WinForms)\.dll|WebView2Loader\.dll|WebView2-(LICENSE|NOTICE)\.txt)$'
        foreach($doc in 'llama.cpp.txt','GLM-OCR.txt') {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$PSScriptRoot\licenses\$doc","ocr/licenses/$doc",$level)
        }
        foreach($f in $files){
            $path=Join-Path $Cache $f[0]
            if ($f[3]) {
                Copy-ArchiveFiles $path "ocr/$($f[3])/" '^(llama-server\.exe|LICENSE-LLVM-OpenMP|(?:ggml(?:-base|-cpu-[a-z0-9]+|-vulkan)?|llama(?:-common|-server-impl)?|mtmd|libomp)\.dll)$'
            } else {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,"ocr/$($f[0])",$level)
            }
        }
    } finally { $zip.Dispose() }
} finally { $stream.Dispose() }
$check=[IO.Compression.ZipFile]::OpenRead($stageFile)
try {
    foreach ($item in '线上面试笔试神器.exe','Online Interview & Exam Toolkit.exe','README.md','README.en.md','ocr/runtime/llama-server.exe','ocr/cpu/llama-server.exe','ocr/runtime/ggml-vulkan.dll','ocr/runtime/LICENSE-LLVM-OpenMP','ocr/cpu/LICENSE-LLVM-OpenMP'){
        if(!$check.GetEntry($item)){throw "Incomplete package: $item"}
    }
} finally {$check.Dispose()}
Move-Item -LiteralPath $stageFile -Destination $outFile -Force
Get-FileHash -LiteralPath $outFile -Algorithm SHA256 | Format-List Hash,Path
