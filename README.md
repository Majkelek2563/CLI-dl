# CLI-dl

CLI-dl is a simple interactive video downloader powered by [yt-dlp](https://github.com/yt-dlp/yt-dlp). Paste a video URL, inspect its title, author, and duration, choose a quality with the arrow keys, and watch the download progress directly in CMD.

## Install on Windows

Install [Python 3.10 or newer](https://www.python.org/downloads/) and make sure the installer option **Add Python to PATH** is enabled. Then double-click `install.cmd`, or open CMD in this project folder and run:

```cmd
py -m pip install .
```

After installation, launch CLI-dl from a normal CMD window:

```cmd
clidl
```

If Windows cannot find `clidl`, the Python Scripts folder is not on `PATH`. The most reliable alternative is [pipx](https://pipx.pypa.io/):

```cmd
py -m pip install --user pipx
py -m pipx ensurepath
pipx install .
```

Close and reopen CMD once after `ensurepath`, then type `clidl`.

## Usage

CLI-dl saves videos in the current folder by default. To select a different destination:

```cmd
clidl --output "%USERPROFILE%\Downloads"
```

Use the up/down arrow keys to select a quality, Enter to confirm, and Q to quit. High-quality formats often provide video and audio separately, so installing [FFmpeg](https://ffmpeg.org/download.html) and adding it to `PATH` is recommended.

To remove CLI-dl, run the following command and confirm with `y`:

```cmd
clidl uninstall
```

```text
CLI-dl ver 0.01
Easy Video Download
https://github.com/MichuytDev/CLI-dl

┌─ Place your video URL here
└─> https://example.com/video

Title:    Example video
Author:   Example creator
Duration: 04:20

[·] 1080p | 1920x1080
[ ] 720p | 1280x720

50.0% [▮▮▮▮▮▮▮▮·······] | 00:35 | 123.45 MB of 246.90 MB
```

## Development

Run the tests without downloading anything:

```cmd
py -m unittest discover -v
```

## License

MIT
