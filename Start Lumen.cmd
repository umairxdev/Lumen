@echo off
setlocal
cd /d "%~dp0"
if exist "artifacts\beta05-final\app\Lumen.exe" (
  start "" "artifacts\beta05-final\app\Lumen.exe"
  exit /b
)
if exist "artifacts\Lumen-win-x64\Lumen.exe" (
  start "" "artifacts\Lumen-win-x64\Lumen.exe"
  exit /b
)
if exist ".tools\dotnet\dotnet.exe" set "DOTNET_ROOT=%CD%\.tools\dotnet"
if exist "src\Desktop\bin\Release\net10.0-windows\Lumen.exe" (
  start "" "src\Desktop\bin\Release\net10.0-windows\Lumen.exe"
  exit /b
)
powershell.exe -NoProfile -File "%CD%\build.ps1" run
if errorlevel 1 pause
