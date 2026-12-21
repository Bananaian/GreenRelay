@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "w=%fx%\WPF"
if not exist bin mkdir bin
"%fx%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:bin\GreenRelay.exe /win32icon:art\mark.ico /resource:art\mark.png,mark.png /resource:Import.xaml,Import.xaml /resource:Main.xaml,Main.xaml /r:"%w%\PresentationCore.dll" /r:"%w%\PresentationFramework.dll" /r:"%w%\WindowsBase.dll" /r:System.Xaml.dll /r:System.ServiceProcess.dll /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Web.dll GreenRelay.cs Import.cs Dialog.cs Probe.cs
exit /b %errorlevel%
