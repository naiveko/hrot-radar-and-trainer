@echo off
setlocal
set "GAME_DIR=G:\HROT"
set "GAME=%GAME_DIR%\HROT.exe"
set "CE=C:\Program Files (x86)\PORTABLE\Cheat Engine\cheatengine-x86_64-SSE4-AVX2.exe"
set "TABLE="
for %%F in ("%~dp0*.CT") do set "TABLE=%%~fF"
if not defined TABLE (
  echo [ERROR] No .CT table found next to this script.
  pause
  exit /b 1
)
if not exist "%CE%" (
  echo [ERROR] Cheat Engine not found: "%CE%"
  pause
  exit /b 1
)
if not exist "%GAME%" (
  echo [ERROR] Game not found: "%GAME%"
  pause
  exit /b 1
)
tasklist /FI "IMAGENAME eq HROT.exe" 2>nul | find /I "HROT.exe" >nul
if errorlevel 1 (
  echo Starting HROT ...
  set "__COMPAT_LAYER=RunAsInvoker"
  start "" /D "%GAME_DIR%" "%GAME%"
  timeout /t 12 /nobreak >nul
)
echo Load a level in the game first; the trainer needs an active level.
echo Loading Cheat Engine table: "%TABLE%"
start "" "%CE%" "%TABLE%"
endlocal