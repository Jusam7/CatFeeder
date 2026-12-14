@echo off
setlocal
cd /d "%~dp0"
set "OUTPUT=CatFeeder.exe"
if /i "%~1"=="--demo" (
  if not exist "bin\Demo" mkdir "bin\Demo"
  set "OUTPUT=bin\Demo\CatFeeder.exe"
)
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /target:winexe /out:"%OUTPUT%" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll Models.cs Program.cs Overview.cs Tests.cs
exit /b %errorlevel%
