@echo off
setlocal
cd /d "%~dp0"
if not exist "node_modules\.bin\electron.cmd" set "needsInstall=1"
if not exist "node_modules\@codemirror\merge\package.json" set "needsInstall=1"
if defined needsInstall (
  call npm.cmd ci --no-audit --no-fund
  if errorlevel 1 goto failed
)
call npm.cmd start
if not errorlevel 1 exit /b 0
:failed
pause
exit /b 1
