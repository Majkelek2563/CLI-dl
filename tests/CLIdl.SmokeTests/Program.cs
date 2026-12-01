using CLIdl;
using System.Text.Json;

AssertEqual("02:05", CLIdl.Program.FormatDuration(125), "short duration");
AssertEqual("01:02:03", CLIdl.Program.FormatDuration(3723), "long duration");
AssertEqual("Unknown", CLIdl.Program.FormatDuration(null), "unknown duration");
AssertEqual("Python, yt-dlp, and FFmpeg", CLIdl.Program.DescribeMissingDependencies(false, false, false), "all dependencies missing");
AssertEqual("Python and FFmpeg", CLIdl.Program.DescribeMissingDependencies(false, true, false), "Python and FFmpeg missing");
AssertEqual("yt-dlp and FFmpeg", CLIdl.Program.DescribeMissingDependencies(true, false, false), "yt-dlp and FFmpeg missing");
AssertEqual("FFmpeg", CLIdl.Program.DescribeMissingDependencies(true, true, false), "FFmpeg missing");
AssertEqual<string?>(null, CLIdl.Program.DescribeMissingDependencies(true, true, true), "dependencies available");
AssertEqual(1, CLIdl.Program.SelectMenu(["Yes", "No"], redirectedSelection: 1), "non-interactive install defaults to No");

using (var document = JsonDocument.Parse("""
    {
      "format_id": "null-fields",
      "ext": "mp4",
      "width": 1920,
      "height": 1080,
      "fps": null,
      "tbr": null,
      "abr": null,
      "filesize": null,
      "filesize_approx": 12345,
      "vcodec": "avc1",
      "acodec": "none"
    }
    """))
{
    var nullableFormat = CLIdl.Program.ParseFormat(document.RootElement);
    AssertEqual("null-fields", nullableFormat?.Id, "format with nullable numeric fields");
    AssertEqual<double?>(null, nullableFormat?.Fps, "null frame rate");
    AssertEqual(12345d, nullableFormat?.Size, "approximate size fallback");
}

var qualities = CLIdl.Program.BuildQualities(
[
    new MediaFormat("720", "mp4", 1280, 720, 30, 1000, null, 80, true, false),
    new MediaFormat("1080", "mp4", 1920, 1080, 30, 2000, null, 120, true, false),
    new MediaFormat("720-60", "mp4", 1280, 720, 60, 1500, null, 100, true, false),
    new MediaFormat("audio", "m4a", null, null, null, 128, 128, 20, false, true),
]);

AssertEqual(2, qualities.Count, "quality count");
AssertEqual("1080p | 1920x1080", qualities[0].Display, "highest quality first");
AssertEqual("1080+audio", qualities[0].FormatSelector, "video and audio selector");
AssertEqual("mp4", qualities[0].MergeContainer, "merge container");
AssertEqual("720p60 | 1280x720", qualities[1].Display, "high frame rate label");
AssertEqual(140d, qualities[0].ExpectedBytes, "combined expected size");

var command = new ToolCommand("py", ["-3"]).WithAdditionalPrefix("-m", "yt_dlp");
AssertEqual("-3,-m,yt_dlp", string.Join(',', command.PrefixArguments), "tool command prefix");

var forbiddenPattern = new System.Text.RegularExpressions.Regex(CLIdl.Program.TitleCleanupArguments[2]);
AssertEqual("a b c d e f g h i j", forbiddenPattern.Replace("a*b\\c?d:e|f\"g<h>i/j", " "), "forbidden characters become spaces");

var namingDirectory =Path.Combine(Path.GetTempPath(), $"clidl-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(namingDirectory);
try
{
    AssertEqual(Path.Combine(namingDirectory, "Video.mp4"), CLIdl.Program.GetAvailablePath(namingDirectory, "Video.mp4"), "unused output name");
    File.WriteAllText(Path.Combine(namingDirectory, "Video.mp4"), string.Empty);
    File.WriteAllText(Path.Combine(namingDirectory, "Video (1).mp4"), string.Empty);
    AssertEqual(Path.Combine(namingDirectory, "Video (2).mp4"), CLIdl.Program.GetAvailablePath(namingDirectory, "Video.mp4"), "numbered output name");
}
finally
{
    Directory.Delete(namingDirectory, recursive: true);
}

var originalOutput = Console.Out;
var progressOutput = new StringWriter();
Console.SetOut(progressOutput);
try
{
    var progress = new ProgressRenderer(2 * 1024 * 1024);
    progress.Update("CLIDL_PROGRESS|1048576|2097152|NA|1289748.48|My | video.f137.mp4");
    progress.Finish(succeeded: false);
}
finally
{
    Console.SetOut(originalOutput);
}
AssertContains("1.23mb/s", progressOutput.ToString(), "download speed");
AssertContains("1.00mb of 2.00mb", progressOutput.ToString(), "downloaded total");

Console.WriteLine("All native CLI smoke tests passed.");
return;

static void AssertEqual<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"{name}: expected '{expected}', got '{actual}'");
    }
}


static void AssertContains(string expected, string actual, string name)
{
    if (!actual.Contains(expected, StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"{name}: expected output to contain '{expected}', got '{actual}'");
    }
}
