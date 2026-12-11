@echo off
rem QQ农场一键长草（微信版）· 内嵌小工具编译
rem 编完直接落到 ..\..\assets\farm\，桌宠再跑 src\build_single.ps1 就会把它打进 exe。
chcp 65001 >nul
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [x] 没找到系统自带的 C# 编译器 csc.exe
    pause
    exit /b 1
)

set "WPF=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF"
if not exist "%WPF%\UIAutomationClient.dll" set "WPF=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF"

set "OUT=%~dp0..\..\assets\farm"
if not exist "%OUT%" mkdir "%OUT%"
if not exist "%OUT%\素材" mkdir "%OUT%\素材"
copy /y "素材\*.png" "%OUT%\素材\" >nul

set "REFS=/r:%WPF%\UIAutomationClient.dll /r:%WPF%\UIAutomationTypes.dll /r:%WPF%\WindowsBase.dll"
set "ICON="
if exist "app.ico" set "ICON=/win32icon:app.ico"

"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ %ICON% %REFS% /out:"%OUT%\QQ农场一键长草.exe" "WeChatLauncher.cs"

if errorlevel 1 (
    echo [x] 编译失败
) else (
    echo [ok] 已生成 %OUT%\QQ农场一键长草.exe
)
pause
