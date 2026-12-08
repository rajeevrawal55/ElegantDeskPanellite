@echo off
setlocal enabledelayedexpansion

set "SCRIPT_DIR=%~dp0"
set "DIST_DIR=%SCRIPT_DIR%dist"

set "DOTNET_CMD=dotnet"
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "%LocalAppData%\Microsoft\dotnet\dotnet.exe" (
        set "DOTNET_CMD=%LocalAppData%\Microsoft\dotnet\dotnet.exe"
        set "DOTNET_ROOT=%LocalAppData%\Microsoft\dotnet"
    ) else (
        echo ERROR: dotnet SDK not found in PATH or %LocalAppData%\Microsoft\dotnet.
        exit /b 1
    )
)

set "SELF_CONTAINED=false"
if /i "%~1"=="--self-contained" set "SELF_CONTAINED=true"
if /i "%~1"=="self-contained" set "SELF_CONTAINED=true"

if not exist "%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App" (
    if /i not "%~1"=="--framework-dependent" (
        echo [build.bat] System-wide .NET Desktop Runtime not found; building self-contained portable EXE...
        set "SELF_CONTAINED=true"
    )
)

echo [build.bat] Publishing ElegantDeskPanellite (self-contained=%SELF_CONTAINED%)...
"%DOTNET_CMD%" publish "%SCRIPT_DIR%ElegantDeskPanellite.csproj" ^
    -c Release ^
    -r win-x64 ^
    --self-contained %SELF_CONTAINED% ^
    -p:PublishSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=true ^
    -p:DebugType=None ^
    -p:DebugSymbols=false ^
    -o "%DIST_DIR%"

if errorlevel 1 (
    echo [build.bat] BUILD FAILED.
    exit /b 1
)

if exist "%DIST_DIR%\ElegantDeskPanellite.exe" (
    echo [build.bat] SUCCESS: "%DIST_DIR%\ElegantDeskPanellite.exe"
) else (
    echo [build.bat] ERROR: Output executable not found.
    exit /b 1
)
endlocal
