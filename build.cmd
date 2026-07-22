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
echo.
echo Build complete: artifacts\windows-x64\clidl.exe
