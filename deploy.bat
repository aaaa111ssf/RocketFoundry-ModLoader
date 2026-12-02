@echo off
rem One-click deploy for RfLoader
cd /d "%~dp0"

where py >nul 2>nul
if %errorlevel%==0 (
    py -3 deploy.py %*
    goto end
)

where python >nul 2>nul
if %errorlevel%==0 (
    python deploy.py %*
    goto end
)

echo Python not found. Install Python 3 first.
pause

:end
pause
