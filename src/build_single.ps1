# 小小桌宠 · 单文件构建
# 把运行时素材、WebView2/NAudio 托管依赖和 WebView2Loader 原生 DLL 全部嵌进 exe。
# 产物目录默认 dist\single，里面只需要一个 小小桌宠.exe。
# 模型 models\ 与 llama/whisper runtime 体积太大，仍作为可选外部运行库。

param(
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $Root "dist\single" }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# 依赖 DLL 默认在 lib\；旧工作区如果还是放在根目录，也能直接编。
$LibDir = Join-Path $Root "lib"
if (-not (Test-Path (Join-Path $LibDir "NAudio.dll"))) { $LibDir = $Root }

$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$Gac = "C:\Windows\Microsoft.NET\assembly\GAC_MSIL"
$OutExe = Join-Path $OutDir "小小桌宠.exe"
if (-not (Test-Path $Csc)) { throw "找不到 csc.exe：$Csc" }

# 1) 生成 assets.zip（只含运行时会用到的资源）
& (Join-Path $PSScriptRoot "pack_assets.ps1") -Root $Root
$AssetsPak = Join-Path $PSScriptRoot "build\assets.pak"
if (-not (Test-Path $AssetsPak)) { throw "assets.pak 生成失败" }

$refs = @(
    "$Gac\System\v4.0_4.0.0.0__b77a5c561934e089\System.dll",
    "$Gac\System.Core\v4.0_4.0.0.0__b77a5c561934e089\System.Core.dll",
    "$Gac\System.Xaml\v4.0_4.0.0.0__b77a5c561934e089\System.Xaml.dll",
    "$Gac\System.Windows.Forms\v4.0_4.0.0.0__b77a5c561934e089\System.Windows.Forms.dll",
    "$Gac\System.Drawing\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Drawing.dll",
    "$Wpf\WindowsBase.dll",
    "$Wpf\PresentationCore.dll",
    "$Wpf\PresentationFramework.dll",
    "$LibDir\Microsoft.Web.WebView2.Core.dll",
    "$LibDir\Microsoft.Web.WebView2.Wpf.dll",
    "$LibDir\NAudio.dll"
)

$sources = Get-ChildItem (Join-Path $Root "src") -Filter "*.cs" -File | ForEach-Object { $_.FullName }
$cscArgs = @(
    "/nologo", "/noconfig", "/target:winexe", "/platform:x64", "/optimize+", "/codepage:65001",
    "/out:$OutExe",
    "/win32icon:$Root\assets\tray.ico",
    "/win32manifest:$Root\src\app.manifest"
)
foreach ($r in $refs) { $cscArgs += "/r:$r" }
$cscArgs += "/resource:$AssetsPak,assets.pak"
$cscArgs += "/resource:$LibDir\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll"
$cscArgs += "/resource:$LibDir\Microsoft.Web.WebView2.Wpf.dll,Microsoft.Web.WebView2.Wpf.dll"
$cscArgs += "/resource:$LibDir\NAudio.dll,NAudio.dll"
$cscArgs += "/resource:$LibDir\WebView2Loader.dll,WebView2Loader.dll"
$cscArgs += $sources

& $Csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc 编译失败，退出码 $LASTEXITCODE" }

$fi = Get-Item $OutExe
Write-Output ("single exe: {0}" -f $fi.FullName)
Write-Output ("size: {0} MB" -f [math]::Round($fi.Length / 1MB, 1))
Write-Output ("assets.pak: {0} MB" -f [math]::Round((Get-Item $AssetsPak).Length / 1MB, 1))
