@echo off
chcp 65001 >nul
rem larp 简体中文启动器 - 以 Xbox Series S 启动（汉化：A-FEI- / GBTGame 网盘 pan.gbtgame.me）
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0launcher.ps1" -Action play-s %*
set "LARP_RC=%ERRORLEVEL%"
echo.
pause
exit /b %LARP_RC%
