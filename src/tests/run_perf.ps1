# 小小桌宠 · 性能基准
# 用法：pwsh -NoProfile -File <仓库>\src\tests\run_perf.ps1
# 只编译纯逻辑（不碰 WPF / WebView2 / 模型），输出 LRU、轮询、提示词、
# 记忆归档、临时文件清理的耗时和内存变化，便于改前/改后对比。

param([switch]$Keep)

$ErrorActionPreference = "Stop"
$src = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$gac = Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL"
$out = Join-Path $env:TEMP ("xiaoxiao_perf_" + [guid]::NewGuid().ToString("N").Substring(0, 6) + ".exe")

$refs = @(
    (Join-Path $gac "System\v4.0_4.0.0.0__b77a5c561934e089\System.dll"),
    (Join-Path $gac "System.Core\v4.0_4.0.0.0__b77a5c561934e089\System.Core.dll")
)
$files = @(
    (Join-Path $src "Logic.cs"),
    (Join-Path $src "Settings.cs"),
    (Join-Path $src "Lines.cs"),
    (Join-Path $src "ChatPersona.cs"),
    (Join-Path $src "ChatLogic.cs"),
    (Join-Path $src "PerfCore.cs"),
    (Join-Path $src "AskLogic.cs"),
    (Join-Path $src "DouyinConfig.cs"),
    (Join-Path $src "DouyinChatLog.cs"),
    (Join-Path $src "DouyinShareLogic.cs"),
    (Join-Path $src "DouyinAutoLogic.cs"),
    (Join-Path $src "VideoLogic.cs"),
    (Join-Path $PSScriptRoot "PerfHarness.cs")
)
foreach ($f in $files) { if (-not (Test-Path -LiteralPath $f)) { Write-Host "缺少源文件：$f" -ForegroundColor Red; exit 2 } }

$argsList = @("/nologo", "/noconfig", "/target:exe", "/platform:x64", "/optimize+", "/codepage:65001", "/out:$out")
foreach ($r in $refs) { $argsList += "/r:$r" }
$argsList += $files
& $csc @argsList
if ($LASTEXITCODE -ne 0) { Write-Host "编译失败（退出码 $LASTEXITCODE）" -ForegroundColor Red; exit $LASTEXITCODE }
& $out
$code = $LASTEXITCODE
if (-not $Keep) { Remove-Item -LiteralPath $out -Force -ErrorAction SilentlyContinue }
exit $code
