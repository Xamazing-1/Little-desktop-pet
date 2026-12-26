# 小小桌宠 · 单元测试
# 用法：pwsh -NoProfile -File <仓库>\src\tests\run_tests.ps1
#
# 不依赖任何测试框架/NuGet：用系统自带的 csc 直接把 Logic.cs + Settings.cs + Lines.cs + Tests.cs
# 编译成一个临时 exe 跑一遍，打印 PASS/FAIL 并返回退出码（0 全过，1 有失败，其它=编译失败）。
# 因为这三个文件都不引用 WPF，这里不需要任何 WPF 引用，编得也很快（1~2 秒）。

param([switch]$Keep)   # -Keep 保留临时 exe，方便调试

$ErrorActionPreference = "Stop"

$src  = Split-Path -Parent $PSScriptRoot          # ...\src
$csc  = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$gac  = Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL"
$out  = Join-Path $env:TEMP ("xiaoxiao_tests_" + [guid]::NewGuid().ToString("N").Substring(0, 6) + ".exe")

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
    (Join-Path $src "DouyinReplyLogic.cs"),
    (Join-Path $src "DouyinPreferenceLogic.cs"),
    (Join-Path $src "MiniJson.cs"),
    (Join-Path $src "SelfUpdateLogic.cs"),
    (Join-Path $src "SelfUpdateConfig.cs"),
    (Join-Path $src "SelfUpdateProposal.cs"),
    (Join-Path $src "SelfUpdateGenerated.cs"),
    (Join-Path $src "SelfUpdateGeneratedRuntime.cs"),
    (Join-Path $src "StickerLogic.cs"),
    (Join-Path $src "SocialPingLogic.cs"),
    (Join-Path $src "HolidayLogic.cs"),
    (Join-Path $src "FarmLogic.cs"),
    (Join-Path $src "VideoLogic.cs"),
    (Join-Path $PSScriptRoot "Tests.cs")
)

foreach ($f in $files) { if (-not (Test-Path -LiteralPath $f)) { Write-Host "缺少源文件：$f" -ForegroundColor Red; exit 2 } }

$cscArgs = @("/nologo", "/noconfig", "/target:exe", "/platform:x64", "/optimize+", "/codepage:65001", "/out:$out")
foreach ($r in $refs) { $cscArgs += "/r:$r" }
$cscArgs += $files

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { Write-Host "编译失败（退出码 $LASTEXITCODE）" -ForegroundColor Red; exit $LASTEXITCODE }

& $out
$code = $LASTEXITCODE

if (-not $Keep) { Remove-Item -LiteralPath $out -Force -ErrorAction SilentlyContinue }
exit $code
