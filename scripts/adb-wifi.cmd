@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0adb-wifi.ps1" %*
exit /b %ERRORLEVEL%
