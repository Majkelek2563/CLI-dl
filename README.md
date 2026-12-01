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

All commands:

| Command | What it does |
|---|---|
| `clidl` | Download videos into the current folder |
| `clidl --output DIRECTORY` | Download videos into `DIRECTORY` (short: `-o`) |
| `clidl update` | Update CLI-dl to the latest GitHub release |
| `clidl yt-dlp update` | Update yt-dlp to the latest version |
| `clidl uninstall` | Remove CLI-dl (only its own files) |
| `clidl --version` | Show the CLI-dl version |
| `clidl help` | Show the command list |

When a newer yt-dlp is available, CLI-dl asks on launch whether to update it. **Yes** updates now, **No** asks again next time, and **Skip** stops asking until an even newer version comes out.

Existing files are never overwritten. Repeated downloads are saved as `Video title (1).mp4`, `Video title (2).mp4`, and so on. Characters Windows doesn't allow in file names (`* \ / ? : | " < >`) become spaces; if nothing is left of a title, the video ID is used as the name.

Press Ctrl+C during a download to cancel it; unfinished files are cleaned up.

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
git tag v0.04
git push origin v0.04
```

The resulting GitHub Release is used automatically by `install.ps1`.

## License

MIT
