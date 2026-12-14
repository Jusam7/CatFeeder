@echo off
cd /d "%~dp0"
call build.cmd --demo
if errorlevel 1 (
  pause
  exit /b 1
)
start "" "bin\Demo\CatFeeder.exe" --demo
