@echo off
setlocal
chcp 65001 >nul
"%~dp0maaend后台.exe" --setup-cred
set "rc=%errorlevel%"
pause
exit /b %rc%

