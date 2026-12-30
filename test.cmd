@echo off
rem Builds and runs the tests. They use a made-up screen and do not touch the real one.
cd /d "%~dp0"
rem Windows parts used to read text in pictures (src\Ocr.cs)
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WINMD=%WINDIR%\System32\WinMetadata
set OCR=/r:"%NET%\System.Runtime.dll" /r:"%NET%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.Media.winmd" /r:"%WINMD%\Windows.Graphics.winmd" /r:"%WINMD%\Windows.Globalization.winmd" /r:"%WINMD%\Windows.Storage.winmd" /r:"%WINMD%\Windows.Security.winmd"
if not exist "%TEMP%\ScreenshotToolTests" mkdir "%TEMP%\ScreenshotToolTests"
"%NET%\csc.exe" /nologo /codepage:65001 /target:exe /main:ScreenshotTool.Tests ^
  /out:"%TEMP%\ScreenshotToolTests\Tests.exe" /win32manifest:src\app.manifest ^
  /r:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll %OCR% src\*.cs tests\*.cs
if errorlevel 1 exit /b 1
if not "%1"=="" (
  if not exist "%TEMP%\ScreenshotToolTests\%1" mkdir "%TEMP%\ScreenshotToolTests\%1"
  "%TEMP%\ScreenshotToolTests\Tests.exe" "%TEMP%\ScreenshotToolTests\%1" %1
  exit /b
)
rem Without a name: the three quick parts at the same time. Others: hour (about 90 seconds), live (uses the real screen and sound), frame (shows the red border on the real screen).
powershell -NoProfile -Command "$d=$env:TEMP+'\ScreenshotToolTests'; $p='main','ui','recorder' | %% { $null=New-Item -ItemType Directory -Force ($d+'\'+$_); $x=Start-Process ($d+'\Tests.exe') -ArgumentList ('\"'+$d+'\'+$_+'\"'),$_ -NoNewWindow -PassThru -RedirectStandardOutput ($d+'\'+$_+'.txt') -RedirectStandardError ($d+'\'+$_+'.err'); $null=$x.Handle; $x }; $p | Wait-Process; Get-Content ($d+'\main.txt'),($d+'\ui.txt'),($d+'\recorder.txt'),($d+'\main.err'),($d+'\ui.err'),($d+'\recorder.err'); exit ($p | Measure-Object ExitCode -Maximum).Maximum"
