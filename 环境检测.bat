@echo off
setlocal
chcp 65001 >nul
"%~dp0maaend后台.exe" --check
set "rc=%errorlevel%"
pause
exit /b %rc%

