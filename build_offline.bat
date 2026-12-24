@echo off
setlocal
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if exist "%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe" set "PS=%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
"%PS%" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0build.ps1" -Offline %*
if errorlevel 1 (
  echo [ERROR] Offline build or restart failed. See the message above.
  if "%~1"=="" timeout /t 10 >nul 2>nul
  exit /b 1
)
exit /b 0
