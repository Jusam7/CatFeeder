@echo off
cd /d "%~dp0"
start /wait "" CatFeeder.exe --test
type test-results.txt
pause
