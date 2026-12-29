@echo off
rem Builds Declutr.exe with the C# compiler that is already part of Windows. Nothing to install.
setlocal
set OUT=%~2
if "%~2"=="" set OUT=Declutr.exe
cd /d "%~dp0"
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:System.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:"%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Media.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Storage.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Data.winmd" /r:System.Runtime.WindowsRuntime.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.IO.Compression.dll /r:System.Xaml.dll /r:"%NET%\WPF\WindowsBase.dll" /r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\PresentationFramework.dll" /resource:fonts\HostGrotesk-Medium.ttf,HostGrotesk-Medium.ttf /resource:fonts\HostGrotesk-Bold.ttf,HostGrotesk-Bold.ttf /resource:fonts\OFL.txt,OFL.txt
"%NET%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /out:"%OUT%" /win32icon:declutr.ico /win32manifest:app.manifest %REFS% src\*.cs
if errorlevel 1 (
  echo The build failed.
  if not "%1"=="quiet" pause
  exit /b 1
)
echo Built %OUT%
if not "%1"=="quiet" pause
