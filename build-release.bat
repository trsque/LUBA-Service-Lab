@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 8 SDK is not installed. Install Visual Studio 2022 with .NET desktop development.
  pause
  exit /b 1
)

tasklist /FI "IMAGENAME eq LubaLinkInspector.exe" 2>nul | find /I "LubaLinkInspector.exe" >nul
if not errorlevel 1 (
  echo LubaLinkInspector.exe is still running.
  echo Close the application and run this build again so the old EXE is not left in artifacts.
  pause
  exit /b 1
)

dotnet publish "src\LubaLinkInspector\LubaLinkInspector.csproj" ^
  --configuration Release ^
  --runtime win-x64 ^
  --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:DebugType=None ^
  --output "artifacts\win-x64"

if errorlevel 1 (
  echo Build failed.
  pause
  exit /b 1
)

echo.
echo Ready: artifacts\win-x64\LubaLinkInspector.exe
pause
