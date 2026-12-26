@echo off
rem Double-click to remove the Jaguar missions. The crafts in your saves stay.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" -Uninstall %*
echo.
pause
