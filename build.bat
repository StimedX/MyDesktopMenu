@echo off
setlocal
cd /d "%~dp0"
dotnet build winui\MyDesktopMenu.csproj -c Release
if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK