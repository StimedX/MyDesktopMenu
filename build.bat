@echo off
setlocal
cd /d "%~dp0"
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WPFLIB=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /out:MyDesktopMenu.exe ^
 /win32manifest:app.manifest /win32icon:assets\app.ico ^
 /r:"%WPFLIB%\PresentationFramework.dll" ^
 /r:"%WPFLIB%\PresentationCore.dll" ^
 /r:"%WPFLIB%\WindowsBase.dll" ^
 /r:"%WPFLIB%\UIAutomationClient.dll" ^
 /r:"%WPFLIB%\UIAutomationTypes.dll" ^
 /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll ^
 src\*.cs

if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK