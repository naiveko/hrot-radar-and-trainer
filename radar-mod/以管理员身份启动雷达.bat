@echo off
setlocal
set "RADAR_EXE=%~dp0HrotRadar.exe"
if exist "%RADAR_EXE%" goto run
set "RADAR_EXE=%~dp0bin\HrotRadar.exe"
if exist "%RADAR_EXE%" goto run
echo HrotRadar.exe not found.
pause
exit /b 1
:run
powershell -NoProfile -Command "Start-Process -FilePath '%RADAR_EXE%' -Verb RunAs"
