@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
  echo.
  echo Install failed with exit code %RC%.
  if "%~1"=="" pause
)
if "%~1"=="" if "%RC%"=="0" pause
exit /b %RC%
