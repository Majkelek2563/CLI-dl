using CLIdl;

AssertEqual("02:05", CLIdl.Program.FormatDuration(125), "short duration");
AssertEqual("01:02:03", CLIdl.Program.FormatDuration(3723), "long duration");
AssertEqual("Unknown", CLIdl.Program.FormatDuration(null), "unknown duration");
AssertEqual("both", CLIdl.Program.DescribeMissingDependencies(false, false), "both dependencies missing");
AssertEqual("python", CLIdl.Program.DescribeMissingDependencies(false, true), "Python missing");
AssertEqual("yt-dlp", CLIdl.Program.DescribeMissingDependencies(true, false), "yt-dlp missing");
AssertEqual<string?>(null, CLIdl.Program.DescribeMissingDependencies(true, true), "dependencies available");
AssertEqual(1, CLIdl.Program.SelectMenu(["Yes", "No"], redirectedSelection: 1), "non-interactive install defaults to No");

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
AssertEqual("720p60 | 1280x720", qualities[1].Display, "high frame rate label");
AssertEqual(140d, qualities[0].ExpectedBytes, "combined expected size");

var command = new ToolCommand("py", ["-3"]).WithAdditionalPrefix("-m", "yt_dlp");
AssertEqual("-3,-m,yt_dlp", string.Join(',', command.PrefixArguments), "tool command prefix");

Console.WriteLine("All native CLI smoke tests passed.");
return;

static void AssertEqual<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"{name}: expected '{expected}', got '{actual}'");
    }
}
