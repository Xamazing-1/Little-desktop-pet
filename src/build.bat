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
 "%ROOT%\src\*.cs"

if errorlevel 1 (
  echo.
  echo 编译失败。
) else (
  echo.
  echo 编译完成：%ROOT%\小小桌宠.exe
)
pause
