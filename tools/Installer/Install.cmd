@echo off
rem Double-click to install the Jaguar missions into Kerbal Space Program.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
echo.
pause
