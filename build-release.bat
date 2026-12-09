@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 8 SDK is not installed. Install Visual Studio 2022 with .NET desktop development.
  pause
  exit /b 1
)

tasklist /FI "IMAGENAME eq LUBA Service Lab.exe" 2>nul | find /I "LUBA Service Lab.exe" >nul
if not errorlevel 1 (
  echo LUBA Service Lab.exe is still running.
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
echo Ready: artifacts\win-x64\LUBA Service Lab.exe
pause
