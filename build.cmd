@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
if not exist bin mkdir bin
set "FLAGS=/nologo /optimize+ /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll"
"%CSC%" %FLAGS% /target:winexe /win32icon:app.ico /win32manifest:app.manifest /out:bin\TempMonitor.exe Monitor.cs SensorPolicy.cs || exit /b 1
"%CSC%" %FLAGS% /main:Tests /out:bin\Tests.exe Monitor.cs SensorPolicy.cs Tests.cs || exit /b 1
bin\Tests.exe || exit /b 1
