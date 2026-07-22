"""Interactive command-line interface for CLI-dl."""

from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import sys
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Callable, Iterable, Mapping

try:
    from yt_dlp import YoutubeDL
    from yt_dlp.utils import DownloadError
except ImportError:  # Keep --help and --version useful in a broken installation.
    YoutubeDL = None  # type: ignore[assignment,misc]

    class DownloadError(Exception):
        pass

from . import DISPLAY_VERSION


BAR_WIDTH = 15
FILLED = "▮"
EMPTY = "·"
REPOSITORY = "https://github.com/MichuytDev/CLI-dl"
REPOSITORY_LABEL = "MichuytDev/CLI-dl"


@dataclass(frozen=True)
class Quality:
    """A selectable video quality backed by a yt-dlp format."""

    label: str
    resolution: str
    format_id: str
    height: int
    has_audio: bool

    @property
    def selector(self) -> str:
        if self.has_audio:
            return self.format_id
        return f"{self.format_id}+bestaudio/best[height={self.height}]/{self.format_id}"

    @property
    def display(self) -> str:
        return f"{self.label} | {self.resolution}"


def enable_windows_ansi() -> None:
    """Enable ANSI escape handling in a native Windows console when possible."""
    if os.name != "nt":
        return

    try:
        import ctypes

        kernel32 = ctypes.windll.kernel32
        handle = kernel32.GetStdHandle(-11)
        mode = ctypes.c_uint32()
        if kernel32.GetConsoleMode(handle, ctypes.byref(mode)):
            kernel32.SetConsoleMode(handle, mode.value | 0x0004)
    except (AttributeError, OSError):
        pass


def clear_screen() -> None:
    if sys.stdout.isatty():
        print("\033[2J\033[H", end="")


def header() -> None:
    print(f"CLI-dl ver {DISPLAY_VERSION}")
    print("Easy Video Download")
    print(f"{REPOSITORY_LABEL} - {REPOSITORY}")
    print()


def prompt_url() -> str:
    print("┌─ Place your video URL here")
    try:
        value = input("└─> ").strip()
    except EOFError:
        return ""
    return value


def format_duration(seconds: Any) -> str:
    if seconds is None:
        return "Unknown"
    try:
        total = max(0, int(float(seconds)))
    except (TypeError, ValueError):
        return "Unknown"

    hours, remainder = divmod(total, 3600)
    minutes, secs = divmod(remainder, 60)
    if hours:
        return f"{hours:02d}:{minutes:02d}:{secs:02d}"
    return f"{minutes:02d}:{secs:02d}"


def format_bytes(byte_count: Any) -> str:
    try:
        value = max(0.0, float(byte_count))
    except (TypeError, ValueError):
        value = 0.0
    return f"{value / (1024 * 1024):.2f} MB"


def available_qualities(formats: Iterable[Mapping[str, Any]]) -> list[Quality]:
    """Return one strong candidate per available video height."""
    by_height: dict[int, Mapping[str, Any]] = {}

    for item in formats:
        if item.get("vcodec") in (None, "none"):
            continue
        try:
            height = int(item.get("height") or 0)
        except (TypeError, ValueError):
            continue
        if height <= 0 or not item.get("format_id"):
            continue

        current = by_height.get(height)
        if current is None or _format_score(item) > _format_score(current):
            by_height[height] = item

    qualities: list[Quality] = []
    for height in sorted(by_height, reverse=True):
        item = by_height[height]
        width = _positive_int(item.get("width"))
        fps = _positive_int(item.get("fps"))
        label = f"{height}p"
        if fps and fps > 30:
            label += f"{fps}"
        resolution = f"{width}x{height}" if width else f"?x{height}"
        qualities.append(
            Quality(
                label=label,
                resolution=resolution,
                format_id=str(item["format_id"]),
                height=height,
                has_audio=item.get("acodec") not in (None, "none"),
            )
        )
    return qualities


def _positive_int(value: Any) -> int | None:
    try:
        result = int(float(value))
    except (TypeError, ValueError):
        return None
    return result if result > 0 else None


def _format_score(item: Mapping[str, Any]) -> tuple[int, float, float, int]:
    """Prefer high-frame-rate, high-bitrate formats, then formats with audio."""
    fps = float(item.get("fps") or 0)
    bitrate = float(item.get("tbr") or 0)
    width = _positive_int(item.get("width")) or 0
    has_audio = int(item.get("acodec") not in (None, "none"))
    return (int(fps), bitrate, float(width), has_audio)


def print_video_info(info: Mapping[str, Any]) -> None:
    author = info.get("uploader") or info.get("channel") or info.get("creator") or "Unknown"
    print()
    print(f"Title:    {info.get('title') or 'Unknown'}")
    print(f"Author:   {author}")
    print(f"Duration: {format_duration(info.get('duration'))}")
    print()


def read_key() -> str:
    """Read one navigation key without waiting for Enter."""
    if os.name == "nt":
        import msvcrt

        key = msvcrt.getwch()
        if key in ("\x00", "\xe0"):
            return {"H": "up", "P": "down"}.get(msvcrt.getwch(), "other")
        if key == "\r":
            return "enter"
        if key.lower() == "q":
            return "quit"
        return "other"

    import termios
    import tty

    descriptor = sys.stdin.fileno()
    old_settings = termios.tcgetattr(descriptor)
    try:
        tty.setraw(descriptor)
        key = sys.stdin.read(1)
        if key == "\x1b" and sys.stdin.read(1) == "[":
            return {"A": "up", "B": "down"}.get(sys.stdin.read(1), "other")
        if key in ("\r", "\n"):
            return "enter"
        if key.lower() == "q":
            return "quit"
        return "other"
    finally:
        termios.tcsetattr(descriptor, termios.TCSADRAIN, old_settings)


def select_quality(
    qualities: list[Quality], key_reader: Callable[[], str] = read_key
) -> Quality | None:
    if not qualities:
        return None

    if not sys.stdin.isatty() or not sys.stdout.isatty():
        print("Available qualities:")
        for number, quality in enumerate(qualities, 1):
            print(f"{number}. {quality.display}")
        try:
            choice = int(input("Choose a quality: ")) - 1
        except (EOFError, ValueError):
            choice = 0
        return qualities[choice] if 0 <= choice < len(qualities) else qualities[0]

    selected = 0
    print("Select quality with ↑/↓, then press Enter (Q to quit):")
    while True:
        for index, quality in enumerate(qualities):
            marker = "·" if index == selected else " "
            print(f"[{marker}] {quality.display}")

        key = key_reader()
        if key == "up":
            selected = (selected - 1) % len(qualities)
        elif key == "down":
            selected = (selected + 1) % len(qualities)
        elif key == "enter":
            print()
            return qualities[selected]
        elif key == "quit":
            print()
            return None

        print(f"\033[{len(qualities)}A", end="")


class ProgressDisplay:
    def __init__(self) -> None:
        self.started_at = time.monotonic()
        self.last_width = 0
        self.downloaded_by_file: dict[str, float] = {}
        self.total_by_file: dict[str, float] = {}
        self.finished_files: set[str] = set()
        self.expected_files = 1

    def __call__(self, data: Mapping[str, Any]) -> None:
        if data.get("status") not in ("downloading", "finished"):
            return

        info = data.get("info_dict") or {}
        requested_formats = info.get("requested_formats") or []
        if requested_formats:
            self.expected_files = max(self.expected_files, len(requested_formats))

        filename = str(data.get("filename") or data.get("tmpfilename") or "download")
        current_downloaded = float(data.get("downloaded_bytes") or 0)
        current_total = float(
            data.get("total_bytes") or data.get("total_bytes_estimate") or 0
        )
        if data.get("status") == "finished":
            self.finished_files.add(filename)
            current_total = max(current_total, current_downloaded)
            current_downloaded = current_total

        self.downloaded_by_file[filename] = current_downloaded
        if current_total > 0:
            self.total_by_file[filename] = current_total

        known_requested_total = sum(
            float(item.get("filesize") or item.get("filesize_approx") or 0)
            for item in requested_formats
        )
        downloaded = sum(self.downloaded_by_file.values())
        total = max(known_requested_total, sum(self.total_by_file.values()))
        overall_finished = len(self.finished_files) >= self.expected_files
        if overall_finished:
            total = max(total, downloaded)
        ratio = min(1.0, downloaded / total) if total > 0 else 0.0

        filled = min(BAR_WIDTH, round(ratio * BAR_WIDTH))
        bar = FILLED * filled + EMPTY * (BAR_WIDTH - filled)
        elapsed = max(0, int(time.monotonic() - self.started_at))
        elapsed_text = f"{elapsed // 60:02d}:{elapsed % 60:02d}"
        total_text = format_bytes(total) if total > 0 else "unknown"
        line = (
            f"{ratio * 100:5.1f}% [{bar}] | {elapsed_text} | "
            f"{format_bytes(downloaded)} of {total_text}"
        )
        padding = " " * max(0, self.last_width - len(line))
        print(f"\r{line}{padding}", end="", flush=True)
        self.last_width = len(line)
        if overall_finished:
            print()


def extract_info(url: str) -> dict[str, Any]:
    if YoutubeDL is None:
        raise DownloadError("yt-dlp is not installed. Reinstall CLI-dl to add it.")
    options = {
        "quiet": True,
        "no_warnings": True,
        "noplaylist": True,
        "skip_download": True,
    }
    with YoutubeDL(options) as downloader:
        result = downloader.extract_info(url, download=False)
    if not isinstance(result, dict):
        raise DownloadError("No video information was returned.")
    if result.get("entries"):
        first = next((entry for entry in result["entries"] if entry), None)
        if first:
            return first
    return result


def download_video(url: str, quality: Quality, output_directory: Path) -> Path:
    if YoutubeDL is None:
        raise DownloadError("yt-dlp is not installed. Reinstall CLI-dl to add it.")
    output_directory.mkdir(parents=True, exist_ok=True)
    progress = ProgressDisplay()
    options = {
        "format": quality.selector,
        "noplaylist": True,
        "outtmpl": str(output_directory / "%(title)s [%(id)s].%(ext)s"),
        "progress_hooks": [progress],
        "quiet": True,
        "no_warnings": True,
    }
    if shutil.which("ffmpeg"):
        options["merge_output_format"] = "mp4"

    with YoutubeDL(options) as downloader:
        info = downloader.extract_info(url, download=True)
        requested = info.get("requested_downloads") or []
        if info.get("filepath"):
            path = Path(info["filepath"])
        elif requested and requested[0].get("filepath"):
            path = Path(requested[0]["filepath"])
        else:
            path = Path(downloader.prepare_filename(info))

    merged_path = path.with_suffix(".mp4")
    if not path.exists() and merged_path.exists():
        path = merged_path
    return path.resolve()


def continue_or_quit() -> bool:
    print()
    print("Press Enter to download another video, or Q to quit.")
    if sys.stdin.isatty():
        return read_key() != "quit"
    try:
        return input().strip().lower() != "q"
    except EOFError:
        return False


def uninstall(
    prompt: Callable[[str], str] = input,
    runner: Callable[..., subprocess.CompletedProcess[Any]] = subprocess.run,
) -> int:
    """Confirm and uninstall CLI-dl from its current Python environment."""
    while True:
        try:
            answer = prompt("Uninstall CLI-dl? [y/n] ").strip().lower()
        except (EOFError, KeyboardInterrupt):
            print("\nUninstall cancelled.")
            return 0

        if answer in ("y", "n"):
            break
        print("Please enter y or n.")

    if answer == "n":
        print("Uninstall cancelled.")
        return 0

    print("Uninstalling CLI-dl...")
    try:
        result = runner(
            [sys.executable, "-m", "pip", "uninstall", "--yes", "cli-dl"],
            check=False,
        )
    except OSError as error:
        print(f"Could not start the uninstaller: {error}")
        return 1

    if result.returncode != 0:
        print("CLI-dl could not be uninstalled. Review the pip error above.")
        return result.returncode or 1

    print("CLI-dl has been uninstalled.")
    return 0


def run(output_directory: Path) -> int:
    enable_windows_ansi()
    while True:
        clear_screen()
        header()
        url = prompt_url()
        if not url:
            print("No URL entered.")
            if not continue_or_quit():
                return 0
            continue

        print("\nFetching video information...")
        try:
            info = extract_info(url)
        except DownloadError as error:
            print(f"Could not fetch this video: {error}")
            if not continue_or_quit():
                return 1
            continue

        print_video_info(info)
        qualities = available_qualities(info.get("formats") or [])
        if not qualities:
            print("No downloadable video qualities were found.")
            if not continue_or_quit():
                return 1
            continue

        quality = select_quality(qualities)
        if quality is None:
            return 0

        print(f"Downloading {url} in {quality.label} quality.")
        try:
            saved_path = download_video(url, quality, output_directory)
        except (DownloadError, OSError) as error:
            print(f"\nDownload failed: {error}")
            if "ffmpeg" in str(error).lower():
                print("Install FFmpeg and ensure ffmpeg is available on PATH, then try again.")
            if not continue_or_quit():
                return 1
            continue

        print(f"Saved in {saved_path}")
        if not continue_or_quit():
            return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="clidl", description="Easy interactive video downloads with yt-dlp."
    )
    parser.add_argument(
        "command",
        nargs="?",
        choices=("uninstall",),
        help="use 'uninstall' to remove CLI-dl",
    )
    parser.add_argument(
        "-o",
        "--output",
        type=Path,
        default=Path.cwd(),
        help="directory where videos are saved (default: current directory)",
    )
    parser.add_argument("--version", action="version", version=f"CLI-dl {DISPLAY_VERSION}")
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    try:
        if args.command == "uninstall":
            return uninstall()
        return run(args.output.expanduser().resolve())
    except KeyboardInterrupt:
        print("\nGoodbye!")
        return 130
