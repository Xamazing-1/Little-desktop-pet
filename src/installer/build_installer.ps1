# 小小桌宠 安装包构建（Setup.cs 内嵌 payload.zip + uninstall.exe）
# 用法： pwsh -File <仓库>\src\installer\build_installer.ps1 [-Version 1.2] [-OutDir <输出目录>]
param(
    [string]$Version = "1.10.21",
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
$mainExe = "$Root\小小桌宠.exe"
if ((Get-Item $mainExe).Length -lt 50MB) {
    throw "主程序还是外部素材版（$((Get-Item $mainExe).Length) 字节）。请先运行 src\build_single.ps1 生成单文件 exe。"
}
Copy-Item $mainExe $Stage
# 主程序的素材、字体、图标、对话框、说明、WebView2/NAudio 托管依赖都已经在 exe 里，
# 安装包只额外带视频理解辅助进程和 whisper 运行时（这两块体积大，按需保留）。
New-Item -ItemType Directory -Path "$Stage\runtime\video" -Force | Out-Null
Copy-Item "$Root\runtime\video\videohelper.exe" "$Stage\runtime\video\videohelper.exe"
New-Item -ItemType Directory -Path "$Stage\runtime\whisper" -Force | Out-Null
Copy-Item "$Root\runtime\whisper\*" "$Stage\runtime\whisper\" -Recurse -Force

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
$payloadMB = [math]::Round((Get-Item $Payload).Length / 1MB, 1)
Remove-Item $Payload -Force -ErrorAction SilentlyContinue
$fi = Get-Item $OutExe
"payload files : $payloadFiles  zip " + $payloadMB + "MB"
"installer     : " + $fi.FullName + "  " + [math]::Round($fi.Length / 1MB, 1) + "MB  " + $fi.LastWriteTime
