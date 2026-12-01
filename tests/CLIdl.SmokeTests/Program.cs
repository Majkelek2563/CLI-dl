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

// Version comparison (yt-dlp dates, nightlies, CLI-dl tags)
AssertEqual(true, CLIdl.Program.CompareVersions("2026.12.01", "2026.11.23") > 0, "newer yt-dlp");
AssertEqual(true, CLIdl.Program.CompareVersions("2026.11.23", "2026.11.23.123456") < 0, "nightly is newer than release");
AssertEqual(0, CLIdl.Program.CompareVersions("v0.03", "0.03"), "tag prefix ignored");
AssertEqual(true, CLIdl.Program.CompareVersions("v0.10", "0.04") > 0, "0.10 is newer than 0.04");

// Uninstall never deletes a whole folder, and outside the install folder touches only clidl.exe
var downloadsScript = CLIdl.Program.BuildUninstallScript(@"C:\Users\someone\Downloads\clidl.exe", 1234);
AssertEqual(false, downloadsScript.Contains("-Recurse"), "uninstall never recurses");
AssertEqual(false, downloadsScript.Contains("ffmpeg.exe"), "uninstall keeps other folders' ffmpeg");
AssertEqual(false, downloadsScript.Contains("'C:\\Users\\someone\\Downloads') -and"), "uninstall keeps the Downloads folder");
AssertContains("Downloads\\clidl.exe'", downloadsScript, "uninstall removes clidl.exe");
var installedScript = CLIdl.Program.BuildUninstallScript(Path.Combine(CLIdl.Program.InstallDirectory, "clidl.exe"), 1234);
AssertEqual(false, installedScript.Contains("-Recurse"), "installed uninstall never recurses");
AssertContains("ffmpeg.exe", installedScript, "installed uninstall removes bundled ffmpeg");
AssertContains("-not (Get-ChildItem", installedScript, "install folder removed only when empty");

// Empty titles fall back to the video ID
AssertContains("title:(?P<clidl_name>.+)", string.Join(' ', CLIdl.Program.TitleCleanupArguments), "empty title fallback");

// Leftover temporary folders: abandoned ones go, ones still in use stay
var stagingRoot = Path.Combine(Path.GetTempPath(), $"clidl-staging-{Guid.NewGuid():N}");
var abandoned = Directory.CreateDirectory(Path.Combine(stagingRoot, CLIdl.Program.StagingPrefix + "old")).FullName;
File.WriteAllText(Path.Combine(abandoned, "video.f137.mp4.part"), "x");
File.WriteAllText(Path.Combine(abandoned, CLIdl.Program.StagingLockName), "");
var inUse = Directory.CreateDirectory(Path.Combine(stagingRoot, CLIdl.Program.StagingPrefix + "busy")).FullName;
using (new FileStream(Path.Combine(inUse, CLIdl.Program.StagingLockName), FileMode.Create, FileAccess.Write, FileShare.None))
{
    CLIdl.Program.DeleteAbandonedStagingDirectories(stagingRoot);
    AssertEqual(false, Directory.Exists(abandoned), "abandoned temporary folder removed");
    AssertEqual(true, Directory.Exists(inUse), "temporary folder in use kept");
}
Directory.Delete(stagingRoot, recursive: true);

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
