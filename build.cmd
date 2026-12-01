@echo off
setlocal
dotnet restore tests\CLIdl.SmokeTests\CLIdl.SmokeTests.csproj --configfile NuGet.Config
if errorlevel 1 exit /b 1
dotnet run --project tests\CLIdl.SmokeTests\CLIdl.SmokeTests.csproj --configuration Release --no-restore
if errorlevel 1 exit /b 1
dotnet restore src\CLIdl\CLIdl.csproj --runtime win-x64 --configfile NuGet.Config
if errorlevel 1 exit /b 1
dotnet publish src\CLIdl\CLIdl.csproj ^
    --configuration Release ^
    --runtime win-x64 ^
    --self-contained true ^
    --no-restore ^
    --output artifacts\windows-x64 ^
    -p:PublishSingleFile=true ^
    -p:DebugType=None ^
    -p:DebugSymbols=false
if errorlevel 1 exit /b 1
where ffmpeg >nul 2>nul
if errorlevel 1 (
    echo FFmpeg is required to build a release. Install it and add it to PATH.
    exit /b 1
)
where ffprobe >nul 2>nul
if errorlevel 1 (
    echo FFprobe is required to build a release. Install it and add it to PATH.
    exit /b 1
)
for /f "delims=" %%F in ('where ffmpeg') do if not exist artifacts\windows-x64\ffmpeg.exe copy /y "%%F" artifacts\windows-x64\ffmpeg.exe >nul
for /f "delims=" %%F in ('where ffprobe') do if not exist artifacts\windows-x64\ffprobe.exe copy /y "%%F" artifacts\windows-x64\ffprobe.exe >nul
echo.
echo Build complete: artifacts\windows-x64 ^(CLI-dl with FFmpeg^)
