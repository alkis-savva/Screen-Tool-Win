@echo off
rem Builds ScreenToolWin.exe with the C# compiler that is part of Windows. Nothing to install.
rem Exit the running tool first (right-click its tray icon, Exit), or the exe cannot be replaced.
cd /d "%~dp0"
rem Windows parts used to read text in pictures (src\Ocr.cs)
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WINMD=%WINDIR%\System32\WinMetadata
set OCR=/r:"%NET%\System.Runtime.dll" /r:"%NET%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.Media.winmd" /r:"%WINMD%\Windows.Graphics.winmd" /r:"%WINMD%\Windows.Globalization.winmd" /r:"%WINMD%\Windows.Storage.winmd" /r:"%WINMD%\Windows.Security.winmd"
"%NET%\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /warn:4 ^
  /out:ScreenToolWin.exe /win32manifest:src\app.manifest /win32icon:src\app.ico ^
  /r:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll %OCR% src\*.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
echo Built ScreenToolWin.exe
