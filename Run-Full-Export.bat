@echo off
setlocal
cd /d "%~dp0"
title medi0cr3extractsv2 - Non-Graphical Export
medi0cr3extractsv2.exe doctor
if errorlevel 1 goto failed
echo.
set /p CONFIRM=Start the complete non-graphical Data.p4k export? [Y/N]: 
if /I not "%CONFIRM%"=="Y" if /I not "%CONFIRM%"=="YES" goto cancelled
medi0cr3extractsv2.exe full
if errorlevel 1 goto failed
echo.
echo EXPORT COMPLETE. Press any key to close.
pause >nul
exit /b 0
:cancelled
echo Export cancelled.
pause
exit /b 0
:failed
echo.
echo EXPORT FAILED. Review the error above.
pause
exit /b 1
