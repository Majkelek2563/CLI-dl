# CLI-dl

CLI-dl is a native Windows command-line interface for downloading videos with [yt-dlp](https://github.com/yt-dlp/yt-dlp). The CLI itself is written in C# and bundles FFmpeg and FFprobe. Python and yt-dlp remain external download dependencies.

## Install

Once a GitHub Release exists, install the latest native `clidl.exe` from PowerShell:

```powershell
Invoke-RestMethod https://raw.githubusercontent.com/Majkelek2563/CLI-dl/main/install.ps1 | Invoke-Expression
```

Open a new CMD or PowerShell window and run:

```cmd
clidl
```

On first run, CLI-dl checks for yt-dlp. If neither the standalone executable nor its Python module is available, it offers to install Python 3.10+ and yt-dlp.

```text
Dependencies needed: Python and yt-dlp. Install?
[·] Yes
[ ] No
```

Use the up/down arrows and Enter. Choosing **Yes** installs Python through WinGet when needed, then installs the latest `yt-dlp[default]` package through pip. Choosing **No** exits without changing the computer. Release installs already include FFmpeg and FFprobe.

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

Existing files are never overwritten. Repeated downloads are saved as `Video title (1).mp4`, `Video title (2).mp4`, and so on.

## Build locally

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and add FFmpeg (including FFprobe) to `PATH`, then run:

```cmd
build.cmd
```

The self-contained Windows release files are created at:

```text
artifacts\windows-x64\
```

The executable contains the .NET runtime, so users do not need .NET installed. Keep `clidl.exe`, `ffmpeg.exe`, and `ffprobe.exe` in the same directory.

## Publish a GitHub Release

The workflow in `.github/workflows/release.yml` builds and publishes `clidl.exe` whenever a version tag is pushed:

```cmd
git tag v0.02
git push origin v0.02
```

The resulting GitHub Release is used automatically by `install.ps1`.

## License

MIT
