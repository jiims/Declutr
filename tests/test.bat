@echo off
rem Usage: test.bat <new work folder>   Makes dummy files there and tests the app on them, never on real ones.
setlocal
cd /d "%~dp0.."
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:System.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:"%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Media.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Storage.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Data.winmd" /r:System.Runtime.WindowsRuntime.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /r:System.IO.Compression.dll /r:System.Xaml.dll /r:"%NET%\WPF\WindowsBase.dll" /r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\PresentationFramework.dll" /resource:fonts\HostGrotesk-Medium.ttf,HostGrotesk-Medium.ttf /resource:fonts\HostGrotesk-Bold.ttf,HostGrotesk-Bold.ttf /resource:fonts\OFL.txt,OFL.txt
if "%~1"=="" (echo Give a work folder. & exit /b 1)
if not exist "%~1" mkdir "%~1"
"%NET%\csc.exe" /nologo /codepage:65001 /main:Declutr.Tests /target:exe /platform:x64 /out:"%~1\tests.exe" /win32manifest:app.manifest %REFS% src\*.cs tests\Tests.cs || exit /b 1
rem These parts don't share any files, so they run side by side.
start "" /b cmd /c "python tests\make_dummies.py "%~1\media2" && "%~1\tests.exe" "%~1\media2" "%~1\data2" "%~1\shots" screens > "%~1\screens.txt" 2>&1 & echo done>> "%~1\screens.txt""
start "" /b cmd /c "python tests\make_many.py "%~1\many" 40000 && "%~1\tests.exe" "%~1\many" "%~1\data3" "%~1\shots" speed > "%~1\speed.txt" 2>&1 & echo done>> "%~1\speed.txt""
start "" /b cmd /c "python tests\make_dummies.py "%~1\media4" && "%~1\tests.exe" "%~1\media4" "%~1\data4" "%~1\shots-videos" videos > "%~1\videos.txt" 2>&1 & echo done>> "%~1\videos.txt""
start "" /b cmd /c "python tests\make_big.py "%~1\big" && "%~1\tests.exe" "%~1\big" "%~1\data5" "%~1\shots-shrink" shrink > "%~1\shrink.txt" 2>&1 & echo done>> "%~1\shrink.txt""
start "" /b cmd /c ""%~1\tests.exe" "%~1" "%~1\data6" "%~1\shots-stats" stats > "%~1\stats.txt" 2>&1 & echo done>> "%~1\stats.txt""
start "" /b cmd /c "python tests\make_dummies.py "%~1\media7" && "%~1\tests.exe" "%~1\media7" "%~1\data7" "%~1\shots-browse" browse > "%~1\browse.txt" 2>&1 & echo done>> "%~1\browse.txt""
start "" /b cmd /c "python tests\make_dummies.py "%~1\media9" && "%~1\tests.exe" "%~1\media9" "%~1\data9" "%~1\shots-bin" bin > "%~1\bin.txt" 2>&1 & echo done>> "%~1\bin.txt""
start "" /b cmd /c ""%~1\tests.exe" "%~1\folders" "%~1\data11" "%~1\shots-back" back > "%~1\back.txt" 2>&1 & echo done>> "%~1\back.txt""
start "" /b cmd /c "python tests\make_trim.py "%~1\trim" && "%~1\tests.exe" "%~1\trim" "%~1\data12" "%~1\shots-trim" trim > "%~1\trim.txt" 2>&1 & echo done>> "%~1\trim.txt""
start "" /b cmd /c "python tests\make_docs.py "%~1\docs" && "%~1\tests.exe" "%~1\docs" "%~1\data14" "%~1\shots-one" one > "%~1\one.txt" 2>&1 & echo done>> "%~1\one.txt""
start "" /b cmd /c "python tests\make_moments.py "%~1\moments" && "%~1\tests.exe" "%~1\moments" "%~1\data15" "%~1\shots-moments" moments > "%~1\moments.txt" 2>&1 & echo done>> "%~1\moments.txt""
python tests\make_dummies.py "%~1\media" && "%~1\tests.exe" "%~1\media" "%~1\data" "%~1\shots"
if errorlevel 1 echo THE CORE PART FAILED
:wait
ping -n 2 127.0.0.1 >nul
findstr /b done "%~1\screens.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\speed.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\videos.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\shrink.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\browse.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\bin.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\back.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\trim.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\stats.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\one.txt" >nul 2>&1 || goto wait
findstr /b done "%~1\moments.txt" >nul 2>&1 || goto wait
rem These measure how quick the app is, so they run one at a time.
cmd /c "python tests\make_photos.py "%~1\ahead" 400 && "%~1\tests.exe" "%~1\ahead" "%~1\data13" "%~1\shots-ahead" ahead > "%~1\ahead.txt" 2>&1"
cmd /c "python tests\make_photos.py "%~1\photos" 2000 && "%~1\tests.exe" "%~1\photos" "%~1\data8" "%~1\shots" full > "%~1\full.txt" 2>&1"
cmd /c "python tests\make_long.py "%~1\long" && "%~1\tests.exe" "%~1\long" "%~1\data10" "%~1\shots-time" time > "%~1\time.txt" 2>&1"
type "%~1\moments.txt" & type "%~1\one.txt" & type "%~1\ahead.txt" & type "%~1\trim.txt" & type "%~1\back.txt" & type "%~1\time.txt" & type "%~1\bin.txt" & type "%~1\full.txt" & type "%~1\browse.txt" & type "%~1\stats.txt" & type "%~1\shrink.txt" & type "%~1\videos.txt" & type "%~1\screens.txt" & type "%~1\speed.txt"
