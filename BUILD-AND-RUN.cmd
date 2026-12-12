@echo off
setlocal EnableExtensions
cd /d "%~dp0"
title Siam Network Monitor - Build and Run
set "PROJECT=%~dp0SiamNetworkMonitor.csproj"
if not exist "%PROJECT%" (
  for /r "%~dp0" %%F in (SiamNetworkMonitor.csproj) do if not exist "%PROJECT%" set "PROJECT=%%~fF"
)
echo ============================================================
echo  SIAM NETWORK MONITOR - BUILD AND RUN
 echo ============================================================
if not exist "%PROJECT%" (
  echo ERROR: SiamNetworkMonitor.csproj was not found in the extracted source.
  echo Extract the complete ZIP before running this script.
  pause
  exit /b 1
)
echo Project: "%PROJECT%"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET SDK is not installed.
  pause
  exit /b 1
)
dotnet --version
for %%F in ("%PROJECT%") do set "PROJECTDIR=%%~dpF"
cd /d "%PROJECTDIR%"
echo Stopping Siam Network Monitor...
taskkill /F /IM SiamNetworkMonitor.exe >nul 2>nul
echo Restoring project...
dotnet restore "%PROJECT%"
if errorlevel 1 goto failed
echo Building Release...
dotnet build "%PROJECT%" -c Release --no-restore
if errorlevel 1 goto failed
set "APP=%PROJECTDIR%bin\Release\net8.0-windows\SiamNetworkMonitor.exe"
if not exist "%APP%" (
  echo ERROR: Build succeeded but executable is missing: "%APP%"
  pause
  exit /b 1
)
echo Build succeeded. Starting as administrator...
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath $env:APP -Verb RunAs -Wait"
echo Siam Network Monitor closed.
pause
exit /b 0
:failed
echo BUILD FAILED. See the error above.
pause
exit /b 1
