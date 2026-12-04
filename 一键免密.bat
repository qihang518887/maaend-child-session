@echo off
setlocal
chcp 65001 >nul
"%~dp0MaaEnd-Tools.exe" --setup-cred
set "rc=%errorlevel%"
pause
exit /b %rc%

