# 小小桌宠 安装包构建（Setup.cs 内嵌 payload.zip + uninstall.exe）
# 用法： pwsh -File <仓库>\src\installer\build_installer.ps1 [-Version 1.2] [-OutDir <输出目录>]
param(
    [string]$Version = "1.2",
    [string]$OutDir = ""
)
$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $Root "dist" }
$Inst = "$Root\src\installer"
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Gac = "C:\Windows\Microsoft.NET\assembly\GAC_MSIL"
$Ico = "$Root\assets\tray.ico"

$refs = @(
    "$Gac\System\v4.0_4.0.0.0__b77a5c561934e089\System.dll",
    "$Gac\System.Core\v4.0_4.0.0.0__b77a5c561934e089\System.Core.dll",
    "$Gac\System.Windows.Forms\v4.0_4.0.0.0__b77a5c561934e089\System.Windows.Forms.dll",
    "$Gac\System.Drawing\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Drawing.dll",
    "$Gac\System.IO.Compression\v4.0_4.0.0.0__b77a5c561934e089\System.IO.Compression.dll",
    "$Gac\System.IO.Compression.FileSystem\v4.0_4.0.0.0__b77a5c561934e089\System.IO.Compression.FileSystem.dll"
)

# 1) 卸载程序
& $Csc /nologo /noconfig /target:winexe /platform:anycpu /codepage:65001 /optimize+ `
    "/out:$Inst\uninstall.exe" "/win32icon:$Ico" ($refs | ForEach-Object { "/r:$_" }) "$Inst\Uninstall.cs"
if ($LASTEXITCODE -ne 0) { throw "Uninstall.cs 编译失败 ($LASTEXITCODE)" }

# 2) 收集 payload
$Stage = Join-Path $env:TEMP ("pet_payload_" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $Stage -Force | Out-Null
Copy-Item "$Root\小小桌宠.exe" $Stage
# 抖音网页窗口用 WebView2；运行时已装在 Windows，托管的三个文件跟主程序放一起
Copy-Item "$Root\Microsoft.Web.WebView2.Core.dll" $Stage
Copy-Item "$Root\Microsoft.Web.WebView2.Wpf.dll" $Stage
Copy-Item "$Root\WebView2Loader.dll" $Stage
Copy-Item "$Root\NAudio.dll" $Stage
# 视频理解辅助进程（Windows 自带 Media Foundation / OCR；语音用随包的 whisper.cpp）
New-Item -ItemType Directory -Path "$Stage\runtime\video" -Force | Out-Null
Copy-Item "$Root\runtime\video\videohelper.exe" "$Stage\runtime\video\videohelper.exe"
New-Item -ItemType Directory -Path "$Stage\runtime\whisper" -Force | Out-Null
Copy-Item "$Root\runtime\whisper\*" "$Stage\runtime\whisper\" -Recurse -Force
Copy-Item "$Root\使用说明.txt" $Stage
New-Item -ItemType Directory -Path "$Stage\assets\fx" -Force | Out-Null
Copy-Item "$Ico" "$Stage\assets\tray.ico"
Copy-Item "$Root\assets\fx\puff.png" "$Stage\assets\fx\puff.png"
# 对话面板背景（蕾丝对话框）；本地模型与 llama.cpp 运行时太大，不进安装包，见「使用说明.txt」
New-Item -ItemType Directory -Path "$Stage\assets\ui" -Force | Out-Null
Copy-Item "$Root\assets\ui\dialog_panel.png" "$Stage\assets\ui\dialog_panel.png"
New-Item -ItemType Directory -Path "$Stage\assets\body_v1" -Force | Out-Null
# 只打包 Pet.cs 里 FrameNames 真正会用到的帧（白名单），body_v1 里多出来的图片一律不进包
$src = Get-Content "$Root\src\Pet.cs" -Raw -Encoding UTF8
$block = [regex]::Match($src, 'FrameNames[^=]*=\s*new string\[\]\s*\{(?<body>[\s\S]*?)\};').Groups['body'].Value
$wanted = [regex]::Matches($block, '"([a-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$missing = @()
foreach ($n in $wanted) {
    $f = "$Root\assets\body_v1\$n.png"
    if (Test-Path $f) { Copy-Item $f "$Stage\assets\body_v1\$n.png" } else { $missing += $n }
}
if ($missing.Count -gt 0) { throw ("缺少帧: " + ($missing -join ",")) }
# 坐下/站起序列帧 + 坐姿常态图（不在 FrameNames 里，按前缀收集）
$seq = @(Get-ChildItem "$Root\assets\body_v1" -Filter 'sit_*.png') + @(Get-ChildItem "$Root\assets\body_v1" -Filter 'up_*.png') + @(Get-ChildItem "$Root\assets\body_v1" -Filter 'sitidle*.png')
if ($seq.Count -lt 127) { throw ("坐下/站起帧不完整，只有 " + $seq.Count + " 个") }
foreach ($f in $seq) { Copy-Item $f.FullName "$Stage\assets\body_v1\$($f.Name)" }
Copy-Item "$Root\assets\body_v1\frames.txt" "$Stage\assets\body_v1\frames.txt"
New-Item -ItemType Directory -Path "$Stage\assets\fonts" -Force | Out-Null
Copy-Item "$Root\assets\fonts\zcool_kuaile.ttf" "$Stage\assets\fonts\zcool_kuaile.ttf"
Copy-Item "$Root\assets\fonts\OFL.txt" "$Stage\assets\fonts\OFL.txt"

$Payload = "$Inst\payload.zip"
Remove-Item $Payload -Force -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($Stage, $Payload, [System.IO.Compression.CompressionLevel]::Optimal, $false)
$payloadFiles = (Get-ChildItem $Stage -Recurse -File).Count
Remove-Item $Stage -Recurse -Force

# 3) 安装程序
$OutExe = Join-Path $OutDir ("小小桌宠_安装程序_" + $Version + ".exe")
& $Csc /nologo /noconfig /target:winexe /platform:anycpu /codepage:65001 /optimize+ `
    "/out:$OutExe" "/win32icon:$Ico" ($refs | ForEach-Object { "/r:$_" }) `
    "/resource:$Payload,payload.zip" "/resource:$Inst\uninstall.exe,uninstall.exe" "$Inst\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw "Setup.cs 编译失败 ($LASTEXITCODE)" }

Remove-Item "$Inst\uninstall.exe" -Force -ErrorAction SilentlyContinue
$fi = Get-Item $OutExe
"payload files : $payloadFiles  zip " + [math]::Round((Get-Item $Payload).Length / 1MB, 1) + "MB"
"installer     : " + $fi.FullName + "  " + [math]::Round($fi.Length / 1MB, 1) + "MB  " + $fi.LastWriteTime
