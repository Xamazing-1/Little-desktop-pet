@echo off
rem 小小桌宠 · 重新编译脚本（只用到系统自带的 .NET Framework 4.8 编译器，无需装 SDK）
rem 单元测试另外跑：pwsh -NoProfile -File "%~dp0tests\run_tests.ps1"
chcp 65001 >nul
setlocal

set "ROOT=%~dp0.."
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "GAC=C:\Windows\Microsoft.NET\assembly\GAC_MSIL"

if not exist "%CSC%" (
  echo 找不到 C# 编译器：%CSC%
  pause
  exit /b 1
)

rem 用通配符收全部 .cs：以前这里手写文件列表，加了 Pet.Guard.cs / Logic.cs 忘了补，脚本就编不过
"%CSC%" /nologo /noconfig /target:winexe /platform:x64 /optimize+ /codepage:65001 ^
 /out:"%ROOT%\小小桌宠.exe" ^
 /win32icon:"%ROOT%\assets\tray.ico" ^
 /win32manifest:"%ROOT%\src\app.manifest" ^
 /r:"%GAC%\System\v4.0_4.0.0.0__b77a5c561934e089\System.dll" ^
 /r:"%GAC%\System.Core\v4.0_4.0.0.0__b77a5c561934e089\System.Core.dll" ^
 /r:"%GAC%\System.Xaml\v4.0_4.0.0.0__b77a5c561934e089\System.Xaml.dll" ^
 /r:"%GAC%\System.Windows.Forms\v4.0_4.0.0.0__b77a5c561934e089\System.Windows.Forms.dll" ^
 /r:"%GAC%\System.Drawing\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Drawing.dll" ^
 /r:"%WPF%\WindowsBase.dll" ^
 /r:"%WPF%\PresentationCore.dll" ^
 /r:"%WPF%\PresentationFramework.dll" ^
 /r:"%ROOT%\Microsoft.Web.WebView2.Core.dll" ^
 /r:"%ROOT%\Microsoft.Web.WebView2.Wpf.dll" ^
 /r:"%ROOT%\NAudio.dll" ^
 "%ROOT%\src\*.cs"

if errorlevel 1 (
  echo.
  echo 编译失败。
  pause
  exit /b 1
)

rem 视频理解辅助进程：只用 Windows 自带 Media Foundation / OCR / 语音识别，
rem 所以单独编成 runtime\video\videohelper.exe，不把 WinRT 引用带进主程序。
set "WINMD=%WINDIR%\System32\WinMetadata"
set "RTREF=C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\Facades\System.Runtime.dll"
if not exist "%ROOT%\runtime\video" mkdir "%ROOT%\runtime\video"
"%CSC%" /nologo /noconfig /target:exe /platform:x64 /optimize+ /codepage:65001 ^
 /out:"%ROOT%\runtime\video\videohelper.exe" ^
 /r:"%RTREF%" ^
 /r:"%WINMD%\Windows.Foundation.winmd" ^
 /r:"%WINMD%\Windows.Globalization.winmd" ^
 /r:"%WINMD%\Windows.Media.winmd" ^
 /r:"%WINMD%\Windows.Graphics.winmd" ^
 /r:"%WINMD%\Windows.Storage.winmd" ^
 /r:"%GAC%\System\v4.0_4.0.0.0__b77a5c561934e089\System.dll" ^
 /r:"%GAC%\System.Core\v4.0_4.0.0.0__b77a5c561934e089\System.Core.dll" ^
 /r:"%GAC%\System.Drawing\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Drawing.dll" ^
 /r:"%GAC%\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll" ^
 "%ROOT%\src\video\VideoProbe.cs"

if errorlevel 1 (
  echo.
  echo 视频辅助进程编译失败。
  pause
  exit /b 1
)

echo.
echo 编译完成：%ROOT%\小小桌宠.exe
echo 视频辅助：%ROOT%\runtime\video\videohelper.exe
pause
