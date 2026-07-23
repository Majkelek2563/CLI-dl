# CLI-dl

CLI-dl is a native Windows command-line interface for downloading videos with [yt-dlp](https://github.com/yt-dlp/yt-dlp). The CLI itself is written in C# and does not use Python. Python and yt-dlp remain external download dependencies.

## Install

Once a GitHub Release exists, install the latest native `clidl.exe` from PowerShell:

```powershell
Invoke-RestMethod https://raw.githubusercontent.com/MichuytDev/CLI-dl/main/install.ps1 | Invoke-Expression
```

Open a new CMD or PowerShell window and run:

```cmd
clidl
```

On first run, CLI-dl checks for Python 3.10+ and yt-dlp. If either is missing, it displays:

```text
Dependencies needed: both. Install?
[·] Yes
[ ] No
```

Use the up/down arrows and Enter. Choosing **Yes** installs Python through WinGet when needed, then installs the latest `yt-dlp[default]` package through pip. Choosing **No** exits without changing the computer.

## Usage

CLI-dl saves downloads in the current directory by default:

```cmd
clidl
```

Choose another directory with:

```cmd
clidl --output "%USERPROFILE%\Downloads"
```

Remove the installed native executable with:

```cmd
clidl uninstall
```

High-quality formats commonly provide separate video and audio streams. Install FFmpeg and add it to `PATH` if yt-dlp reports that merging requires FFmpeg.

## Build locally

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then run:

```cmd
build.cmd
```

The self-contained Windows executable is created at:

```text
artifacts\windows-x64\clidl.exe
```

The executable contains the .NET runtime, so users do not need .NET installed.

## Publish a GitHub Release

The workflow in `.github/workflows/release.yml` builds and publishes `clidl.exe` whenever a version tag is pushed:

```cmd
git tag v0.02
git push origin v0.02
```

The resulting GitHub Release is used automatically by `install.ps1`.

## License

MIT
