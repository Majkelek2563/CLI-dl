import unittest
from subprocess import CompletedProcess
from unittest.mock import Mock, patch

from clidl.cli import (
    BAR_WIDTH,
    ProgressDisplay,
    available_qualities,
    format_bytes,
    format_duration,
    select_quality,
    uninstall,
)


class FormattingTests(unittest.TestCase):
    def test_duration_formats_short_and_long_videos(self):
        self.assertEqual(format_duration(125), "02:05")
        self.assertEqual(format_duration(3723), "01:02:03")
        self.assertEqual(format_duration(None), "Unknown")

    def test_bytes_are_reported_in_megabytes(self):
        self.assertEqual(format_bytes(129446707.2), "123.45 MB")


class QualityTests(unittest.TestCase):
    def test_returns_best_candidate_for_each_height_in_descending_order(self):
        formats = [
            {"format_id": "a", "vcodec": "avc1", "acodec": "none", "height": 720, "width": 1280, "fps": 30, "tbr": 1000},
            {"format_id": "b", "vcodec": "avc1", "acodec": "none", "height": 1080, "width": 1920, "fps": 30, "tbr": 2000},
            {"format_id": "c", "vcodec": "vp9", "acodec": "none", "height": 720, "width": 1280, "fps": 60, "tbr": 1500},
            {"format_id": "audio", "vcodec": "none", "acodec": "opus"},
        ]

        qualities = available_qualities(formats)

        self.assertEqual([quality.format_id for quality in qualities], ["b", "c"])
        self.assertEqual(qualities[0].display, "1080p | 1920x1080")
        self.assertEqual(qualities[1].display, "720p60 | 1280x720")
        self.assertEqual(qualities[0].selector, "b+bestaudio/best[height=1080]/b")

    def test_arrow_navigation_selects_the_next_quality(self):
        qualities = available_qualities(
            [
                {"format_id": "high", "vcodec": "avc1", "acodec": "aac", "height": 1080, "width": 1920},
                {"format_id": "low", "vcodec": "avc1", "acodec": "aac", "height": 720, "width": 1280},
            ]
        )
        keys = iter(["down", "enter"])

        with patch("clidl.cli.sys.stdin.isatty", return_value=True), patch(
            "clidl.cli.sys.stdout.isatty", return_value=True
        ), patch("builtins.print"):
            selected = select_quality(qualities, key_reader=lambda: next(keys))

        self.assertEqual(selected, qualities[1])


class ProgressTests(unittest.TestCase):
    def test_progress_uses_fifteen_slots(self):
        progress = ProgressDisplay()
        with patch("clidl.cli.time.monotonic", return_value=progress.started_at + 65), patch("builtins.print") as output:
            progress({"status": "downloading", "downloaded_bytes": 50, "total_bytes": 100})

        rendered = output.call_args.args[0]
        bar = rendered.split("[")[1].split("]")[0]
        self.assertEqual(len(bar), BAR_WIDTH)
        self.assertIn("50.0%", rendered)
        self.assertIn("01:05", rendered)

    def test_progress_aggregates_video_and_audio_streams(self):
        progress = ProgressDisplay()
        requested_formats = [
            {"filesize": 80},
            {"filesize": 20},
        ]
        with patch("builtins.print") as output:
            progress(
                {
                    "status": "finished",
                    "filename": "video.part",
                    "downloaded_bytes": 80,
                    "total_bytes": 80,
                    "info_dict": {"requested_formats": requested_formats},
                }
            )
            first_stream = output.call_args.args[0]
            progress(
                {
                    "status": "finished",
                    "filename": "audio.part",
                    "downloaded_bytes": 20,
                    "total_bytes": 20,
                    "info_dict": {"requested_formats": requested_formats},
                }
            )

        self.assertIn("80.0%", first_stream)
        self.assertIn("100.0%", output.call_args_list[-2].args[0])


class UninstallTests(unittest.TestCase):
    def test_yes_uninstalls_from_the_current_python_environment(self):
        prompts = []
        runner = Mock(return_value=CompletedProcess(args=[], returncode=0))

        result = uninstall(
            prompt=lambda message: prompts.append(message) or "Y",
            runner=runner,
        )

        self.assertEqual(result, 0)
        self.assertEqual(prompts, ["Uninstall CLI-dl? [y/n] "])
        command = runner.call_args.args[0]
        self.assertEqual(command[1:], ["-m", "pip", "uninstall", "--yes", "cli-dl"])

    def test_no_cancels_without_running_pip(self):
        runner = Mock()

        result = uninstall(prompt=lambda _message: "n", runner=runner)

        self.assertEqual(result, 0)
        runner.assert_not_called()

    def test_invalid_answer_prompts_again(self):
        answers = iter(["maybe", "y"])
        runner = Mock(return_value=CompletedProcess(args=[], returncode=0))

        result = uninstall(prompt=lambda _message: next(answers), runner=runner)

        self.assertEqual(result, 0)
        runner.assert_called_once()


if __name__ == "__main__":
    unittest.main()
