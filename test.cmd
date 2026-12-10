@echo off
setlocal
cd /d "%~dp0"
if not exist CatFeeder.exe exit /b 1
start "" /wait CatFeeder.exe --test
set "RESULT=%ERRORLEVEL%"
if exist test-results.txt type test-results.txt
echo.
pause
exit /b %RESULT%
