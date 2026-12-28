@echo off
rem Zero Hour Remastered setup: builds bin\ZeroHourRemastered-Setup.exe and bin\SetupTests.exe with the C# compiler that
rem ships with Windows (.NET Framework 4.x); nothing to install. Low priority, one compiler at a time.
rem The download key is the launcher's (..\launcher\src\UpdateKey.cs, written by tools\new-update-key.ps1): rebuild after making it.
rem The icon is the launcher's (..\launcher\res\ZeroHourRemastered.ico, made by launcher\build.cmd).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
cd /d "%~dp0"
if not exist bin mkdir bin
set "SRC=src\ZeroHourFiles.cs src\Scanner.cs src\SourceCheck.cs src\Package.cs src\Install.cs src\WebSetup.cs ..\launcher\src\UpdateKey.cs src\Look.cs src\SetupForm.cs src\AssemblyInfo.cs"
set "REFS=/r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Core.dll /r:System.Web.Extensions.dll"
start "" /LOW /B /WAIT "%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /out:bin\ZeroHourRemastered-Setup.exe /win32manifest:app.manifest /win32icon:..\launcher\res\ZeroHourRemastered.ico %REFS% %SRC% src\Program.cs
if errorlevel 1 exit /b 1
start "" /LOW /B /WAIT "%CSC%" /nologo /target:exe /platform:anycpu /optimize+ /warn:4 /out:bin\SetupTests.exe /main:ZeroHourRemastered.Setup.Tests.SetupTests %REFS% %SRC% src\Program.cs tests\SetupTests.cs
if errorlevel 1 exit /b 1
echo built bin\ZeroHourRemastered-Setup.exe and bin\SetupTests.exe
