@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "MEND_RESULT=1"
set "MEND_NO_PAUSE="
if /i "%~1"=="--no-pause" set "MEND_NO_PAUSE=1"
where powershell.exe >nul 2>&1
if errorlevel 1 goto :powershell_missing
if not exist "%~dp0scripts\Build-Windows.ps1" goto :sources_missing
if defined MEND_NO_PAUSE goto :automated
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Windows.ps1"
set "MEND_RESULT=%ERRORLEVEL%"
goto :finish
:automated
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Windows.ps1" -NoInstall
set "MEND_RESULT=%ERRORLEVEL%"
goto :finish
:powershell_missing
echo ERROR: Windows PowerShell 5.1 is required. Run on Windows 10/11 with powershell.exe on PATH.
goto :finish
:sources_missing
echo ERROR: Missing scripts\Build-Windows.ps1. Extract the complete source folder first.
:finish
if not defined MEND_NO_PAUSE pause
exit /b %MEND_RESULT%
