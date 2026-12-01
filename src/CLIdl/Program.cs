using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CLIdl;

internal static partial class Program
{
    internal const string DisplayVersion = "0.04";
    private const string RepositoryName = "Majkelek2563/CLI-dl";
    private const string Repository = $"https://github.com/{RepositoryName}";

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;
        Console.CancelKeyPress += OnCancelKeyPress;
        RegisterCloseHandlers();
        DeleteOldExecutableAfterUpdate();

        if (args.Contains("--version", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"CLI-dl {DisplayVersion}");
            return 0;
        }

        if (args.Length > 0)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "help" or "-h" or "--help" or "/?":
                    PrintUsage();
                    return 0;
                case "uninstall":
                    return Uninstall();
                case "update":
                    return await SelfUpdateAsync();
                case "yt-dlp" when args.Length > 1 && args[1].Equals("update", StringComparison.OrdinalIgnoreCase):
                    return await YtDlpUpdateCommandAsync();
            }
        }

        if (!TryParseOutputDirectory(args, out var outputDirectory))
        {
            PrintUsage();
            return 2;
        }

        var dependencies = await EnsureDependenciesAsync();
        if (dependencies is null)
        {
            return 1;
        }

        dependencies = await OfferYtDlpUpdateAsync(dependencies);

        try
        {
            return await RunMenuAsync(dependencies, outputDirectory);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("\nGoodbye!");
            return 130;
        }
        catch (Exception error)
        {
            Console.WriteLine($"\nCLI-dl failed: {error.Message}");
            return 1;
        }
    }

    private static bool TryParseOutputDirectory(string[] args, out string outputDirectory)
    {
        outputDirectory = Environment.CurrentDirectory;
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index] is not ("-o" or "--output") || index + 1 >= args.Length)
            {
                return false;
            }

            outputDirectory = Path.GetFullPath(args[++index]);
        }
        return true;
    }

    private static void PrintUsage()
    {
        Console.WriteLine($"CLI-dl {DisplayVersion} - easy video download");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  clidl                       Download videos (saved in the current folder)");
        Console.WriteLine("  clidl --output DIRECTORY    Download videos into DIRECTORY (short: -o)");
        Console.WriteLine("  clidl update                Update CLI-dl to the latest GitHub release");
        Console.WriteLine("  clidl yt-dlp update         Update yt-dlp to the latest version");
        Console.WriteLine("  clidl uninstall             Remove CLI-dl from this computer");
        Console.WriteLine("  clidl --version             Show the CLI-dl version");
        Console.WriteLine("  clidl help                  Show this list");
    }

    private static async Task<Dependencies?> EnsureDependenciesAsync()
    {
        var ytDlpTask = FindYtDlpExecutableAsync();
        var ffmpegTask = FindFfmpegAsync();
        await Task.WhenAll(ytDlpTask, ffmpegTask);

        var ytDlp = await ytDlpTask;
        var ffmpeg = await ffmpegTask;
        ToolCommand? python = null;
        if (ytDlp is null)
        {
            python = await FindPythonAsync();
            ytDlp = await FindYtDlpModuleAsync(python);
        }

        if (ytDlp is not null && ffmpeg is not null)
        {
            return new Dependencies(ytDlp, ffmpeg);
        }

        var missing = DescribeMissingDependencies(python is not null || ytDlp is not null, ytDlp is not null, ffmpeg is not null)!;

        Console.WriteLine($"Dependencies needed: {missing}. Install?");
        if (SelectMenu(["Yes", "No"], redirectedSelection: 1) != 0)
        {
            Console.WriteLine("CLI-dl cannot continue without the required dependencies.");
            return null;
        }

        if (ytDlp is null && python is null)
        {
            if (!await InstallPythonAsync())
            {
                return null;
            }
            RefreshPath();
            python = await FindPythonAsync();
            if (python is null)
            {
                Console.WriteLine("Python installed, but CLI-dl could not locate it. Open a new CMD window and run clidl again.");
                return null;
            }
        }

        if (ytDlp is null)
        {
            if (python is null)
            {
                Console.WriteLine("Python is required to install yt-dlp.");
                return null;
            }
            ytDlp = await FindYtDlpModuleAsync(python);
        }
        if (ytDlp is null)
        {
            if (!await InstallYtDlpAsync(python))
            {
                return null;
            }
            RefreshPath();
            ytDlp = await FindYtDlpModuleAsync(python);
        }

        if (ytDlp is null)
        {
            Console.WriteLine("yt-dlp was installed, but CLI-dl could not start it.");
            return null;
        }

        if (ffmpeg is null)
        {
            if (!await InstallFfmpegAsync())
            {
                return null;
            }
            RefreshPath();
            ffmpeg = await FindFfmpegAsync();
        }

        if (ffmpeg is null)
        {
            Console.WriteLine("FFmpeg was installed, but CLI-dl could not locate it. Open a new CMD window and run clidl again.");
            return null;
        }
        return new Dependencies(ytDlp, ffmpeg);
    }

    private static async Task<ToolCommand?> FindPythonAsync()
    {
        var candidates = new List<ToolCommand>
        {
            new("py", ["-3"]),
            new("python", []),
            new("python3", []),
        };

        if (OperatingSystem.IsWindows())
        {
            var localPrograms = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "Python");
            if (Directory.Exists(localPrograms))
            {
                candidates.AddRange(
                    Directory.EnumerateFiles(localPrograms, "python.exe", SearchOption.AllDirectories)
                        .OrderDescending()
                        .Select(path => new ToolCommand(path, [])));
            }
        }

        foreach (var candidate in candidates)
        {
            var result = await ProcessRunner.CaptureAsync(
                candidate,
                ["-c", "import sys; raise SystemExit(0 if sys.version_info >= (3, 10) else 1)"]);
            if (result.ExitCode == 0)
            {
                return candidate;
            }
        }
        return null;
    }

    private static async Task<ToolCommand?> FindYtDlpExecutableAsync()
    {
        var executable = new ToolCommand("yt-dlp", []);
        if ((await ProcessRunner.CaptureAsync(executable, ["--version"])).ExitCode == 0)
        {
            return executable;
        }

        return null;
    }

    private static async Task<ToolCommand?> FindYtDlpModuleAsync(ToolCommand? python)
    {
        if (python is null)
        {
            return null;
        }

        var module = python.WithAdditionalPrefix("-m", "yt_dlp");
        return (await ProcessRunner.CaptureAsync(module, ["--version"])).ExitCode == 0
            ? module
            : null;
    }

    private static async Task<bool> InstallPythonAsync()
    {
        Console.WriteLine("Installing Python with WinGet...");
        var result = await ProcessRunner.InteractiveAsync(
            new ToolCommand("winget", []),
            [
                "install", "--exact", "--id", "Python.Python.3.12", "--scope", "user",
                "--silent", "--accept-package-agreements", "--accept-source-agreements",
            ]);
        if (result == 0)
        {
            return true;
        }

        Console.WriteLine("Python installation failed. Install Python 3.10 or newer from https://python.org/downloads/");
        return false;
    }

    private static async Task<bool> InstallYtDlpAsync(ToolCommand python)
    {
        Console.WriteLine("Installing yt-dlp...");
        var arguments = new[] { "-m", "pip", "install", "--user", "--upgrade", "yt-dlp[default]" };
        var result = await ProcessRunner.InteractiveAsync(python, arguments);
        if (result == 0)
        {
            return true;
        }

        Console.WriteLine("pip was unavailable; attempting to enable it...");
        await ProcessRunner.InteractiveAsync(python, ["-m", "ensurepip", "--upgrade"]);
        result = await ProcessRunner.InteractiveAsync(python, arguments);
        if (result != 0)
        {
            Console.WriteLine("yt-dlp installation failed.");
        }
        return result == 0;
    }

    private static async Task<string?> FindFfmpegAsync()
    {
        // yt-dlp needs a real directory or file path here; a bare "ffmpeg" makes it
        // silently skip merging, which leaves separate video and audio files behind.
        var fileName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var directories = new List<string> { AppContext.BaseDirectory };
        directories.AddRange((Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(directory => directory.Trim('"')));

        foreach (var directory in directories)
        {
            string candidate;
            try
            {
                candidate = Path.GetFullPath(Path.Combine(directory, fileName));
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (File.Exists(candidate)
                && (await ProcessRunner.CaptureAsync(new ToolCommand(candidate, []), ["-version"])).ExitCode == 0)
            {
                return Path.GetDirectoryName(candidate);
            }
        }
        return null;
    }

    private static async Task<bool> InstallFfmpegAsync()
    {
        Console.WriteLine("Installing FFmpeg with WinGet...");
        var result = await ProcessRunner.InteractiveAsync(
            new ToolCommand("winget", []),
            [
                "install", "--exact", "--id", "Gyan.FFmpeg", "--scope", "user",
                "--silent", "--accept-package-agreements", "--accept-source-agreements",
            ]);
        if (result == 0)
        {
            return true;
        }

        Console.WriteLine("FFmpeg installation failed. Install FFmpeg and ensure ffmpeg is available on PATH.");
        return false;
    }

    private static void RefreshPath()
    {
        var machine = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine);
        var user = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User);
        Environment.SetEnvironmentVariable("Path", $"{machine};{user}");
    }

    internal static string? DescribeMissingDependencies(bool hasPython, bool hasYtDlp, bool hasFfmpeg)
    {
        var missing = new List<string>();
        if (!hasPython) missing.Add("Python");
        if (!hasYtDlp) missing.Add("yt-dlp");
        if (!hasFfmpeg) missing.Add("FFmpeg");
        return missing.Count switch
        {
            0 => null,
            1 => missing[0],
            2 => $"{missing[0]} and {missing[1]}",
            _ => $"{missing[0]}, {missing[1]}, and {missing[2]}",
        };
    }

    private static async Task<int> RunMenuAsync(Dependencies dependencies, string outputDirectory)
    {
        while (true)
        {
            ClearScreen();
            PrintHeader();
            Console.WriteLine("┌─ Place your video URL here");
            Console.Write("└─> ");
            var url = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                Console.WriteLine("No URL entered.");
                if (!ContinueOrQuit()) return 0;
                continue;
            }

            Console.WriteLine("\nFetching video information...");
            var video = await FetchVideoInfoAsync(dependencies.YtDlp, url);
            if (video is null)
            {
                Console.Write("Attempt to download anyway? [y/n] ");
                if (ReadYesNo())
                {
                    Directory.CreateDirectory(outputDirectory);
                    var fallback = new Quality("best", "Unknown", "bestvideo+bestaudio/best", "mp4", null);
                    var fallbackPath = await DownloadAsync(dependencies, url, fallback, outputDirectory);
                    if (fallbackPath is not null)
                    {
                        Console.WriteLine($"Saved in {fallbackPath}");
                        if (!ContinueOrQuit()) return 0;
                        continue;
                    }
                }
                if (!ContinueOrQuit()) return 1;
                continue;
            }

            Console.WriteLine();
            Console.WriteLine($"Title:    {video.Title}");
            Console.WriteLine($"Author:   {video.Author}");
            Console.WriteLine($"Duration: {FormatDuration(video.DurationSeconds)}");
            Console.WriteLine();

            if (video.Qualities.Count == 0)
            {
                Console.WriteLine("No downloadable video qualities were found.");
                if (!ContinueOrQuit()) return 1;
                continue;
            }

            Console.WriteLine("Select quality with ↑/↓, then press Enter (Q to quit):");
            var selectedIndex = SelectMenu(video.Qualities.Select(item => item.Display).ToArray(), allowQuit: true);
            if (selectedIndex < 0) return 0;
            var selected = video.Qualities[selectedIndex];
            Directory.CreateDirectory(outputDirectory);
            Console.WriteLine(selected.AudioOnly
                ? $"Downloading {url} as MP3 audio."
                : $"Downloading {url} in {selected.Label} quality.");
            var savedPath = await DownloadAsync(dependencies, url, selected, outputDirectory);
            if (savedPath is null)
            {
                if (!ContinueOrQuit()) return 1;
                continue;
            }

            Console.WriteLine($"Saved in {savedPath}");
            if (!ContinueOrQuit()) return 0;
        }
    }

    private static async Task<VideoInfo?> FetchVideoInfoAsync(ToolCommand ytDlp, string url)
    {
        var result = await ProcessRunner.CaptureAsync(
            ytDlp,
            ["--no-playlist", "--dump-single-json", "--skip-download", "--no-warnings", "--encoding", "utf-8", "--", url]);
        if (result.ExitCode != 0)
        {
            Console.WriteLine($"Could not fetch this video: {result.ErrorSummary}");
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(result.StandardOutput);
            var root = document.RootElement;
            var formats = root.TryGetProperty("formats", out var formatsElement)
                ? formatsElement.EnumerateArray().Select(ParseFormat).Where(item => item is not null).Cast<MediaFormat>().ToList()
                : [];
            var qualities = BuildQualities(formats);
            if (formats.Any(item => item.HasAudio))
            {
                var bestAudio = formats.Where(item => item.HasAudio && !item.HasVideo)
                    .MaxBy(item => item.AudioBitrate ?? item.Bitrate ?? 0);
                qualities.Add(new Quality("Audio only", "MP3", "bestaudio/best", "mp3", bestAudio?.Size, AudioOnly: true));
            }
            return new VideoInfo(
                GetString(root, "title") ?? "Unknown",
                GetString(root, "uploader") ?? GetString(root, "channel") ?? GetString(root, "creator") ?? "Unknown",
                GetDouble(root, "duration"),
                qualities);
        }
        catch (JsonException error)
        {
            Console.WriteLine($"yt-dlp returned invalid video information: {error.Message}");
            return null;
        }
    }

    internal static MediaFormat? ParseFormat(JsonElement element)
    {
        var id = GetString(element, "format_id");
        var height = GetInt(element, "height");
        var videoCodec = GetString(element, "vcodec");
        if (string.IsNullOrEmpty(id)) return null;
        return new MediaFormat(
            id,
            GetString(element, "ext") ?? string.Empty,
            GetInt(element, "width"),
            height,
            GetDouble(element, "fps"),
            GetDouble(element, "tbr"),
            GetDouble(element, "abr"),
            GetDouble(element, "filesize") ?? GetDouble(element, "filesize_approx"),
            !string.IsNullOrEmpty(videoCodec) && videoCodec != "none",
            GetString(element, "acodec") is { } audioCodec && audioCodec != "none");
    }

    internal static List<Quality> BuildQualities(List<MediaFormat> formats)
    {
        var audioFormats = formats.Where(item => !item.HasVideo && item.HasAudio).ToList();
        return formats
            .Where(item => item.HasVideo && item.Height is > 0)
            .GroupBy(item => item.Height!.Value)
            .Select(group => group.MaxBy(item => (item.Fps ?? 0, item.Bitrate ?? 0, item.Width ?? 0, item.HasAudio ? 1 : 0))!)
            .OrderByDescending(item => item.Height)
            .Select(video => CreateQuality(video, audioFormats))
            .ToList();
    }

    private static Quality CreateQuality(MediaFormat video, List<MediaFormat> audioFormats)
    {
        MediaFormat? audio = null;
        if (!video.HasAudio)
        {
            var compatible = audioFormats.Where(item => IsCompatible(video.Extension, item.Extension)).ToList();
            var candidates = compatible.Count > 0 ? compatible : audioFormats;
            audio = candidates.Count > 0
                ? candidates.MaxBy(item => (item.AudioBitrate ?? item.Bitrate ?? 0, item.Size ?? 0))
                : null;
        }

        var selector = audio is null ? video.Id : $"{video.Id}+{audio.Id}";
        var fpsSuffix = video.Fps > 30 ? Math.Round(video.Fps.Value).ToString(CultureInfo.InvariantCulture) : string.Empty;
        var label = $"{video.Height}p{fpsSuffix}";
        var resolution = video.Width is > 0 ? $"{video.Width}x{video.Height}" : $"?x{video.Height}";
        var total = (video.Size ?? 0) + (audio?.Size ?? 0);
        var mergeContainer = video.Extension.Equals("mp4", StringComparison.OrdinalIgnoreCase)
            ? "mp4"
            : video.Extension.Equals("webm", StringComparison.OrdinalIgnoreCase)
                ? "webm"
                : "mkv";
        return new Quality(label, resolution, selector, mergeContainer, total > 0 ? total : null);
    }

    private static bool IsCompatible(string videoExtension, string audioExtension) =>
        videoExtension.Equals("mp4", StringComparison.OrdinalIgnoreCase)
            ? audioExtension is "m4a" or "mp4"
            : !videoExtension.Equals("webm", StringComparison.OrdinalIgnoreCase)
                || audioExtension.Equals("webm", StringComparison.OrdinalIgnoreCase);

    private static async Task<string?> DownloadAsync(
        Dependencies dependencies,
        string url,
        Quality quality,
        string outputDirectory)
    {
        DeleteAbandonedStagingDirectories(outputDirectory);
        var stagingDirectory = Path.Combine(outputDirectory, $"{StagingPrefix}{Guid.NewGuid():N}");
        var staging = Directory.CreateDirectory(stagingDirectory);
        staging.Attributes |= FileAttributes.Hidden;
        // Held open while downloading; once this process is gone, the folder counts as abandoned.
        using var stagingLock = new FileStream(
            Path.Combine(stagingDirectory, StagingLockName), FileMode.Create, FileAccess.Write, FileShare.None);
        // clidl_name is the cleaned title; if nothing is left of it, the video ID is used instead.
        var outputTemplate = Path.Combine(stagingDirectory, "%(clidl_name,id)s.%(ext)s");
        var arguments = new List<string>
        {
            "--no-playlist", "--quiet", "--progress", "--newline", "--no-warnings", "--no-simulate",
            "--encoding", "utf-8",
            "--format", quality.FormatSelector,
        };
        arguments.AddRange(quality.AudioOnly
            ? ["--extract-audio", "--audio-format", quality.MergeContainer, "--audio-quality", "0"]
            : ["--merge-output-format", quality.MergeContainer]);
        arguments.AddRange(TitleCleanupArguments);
        arguments.AddRange(
        [
            "--ffmpeg-location", dependencies.FfmpegPath,
            "--output", outputTemplate,
            // The file name goes last because it may itself contain '|'.
            "--progress-template", "download:CLIDL_PROGRESS|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.filename)s",
            "--print", "after_move:CLIDL_PATH:%(filepath)s",
            "--",
            url,
        ]);

        var progress = new ProgressRenderer(quality.ExpectedBytes);
        var errors = new List<string>();
        string? savedPath = null;
        using var cancellation = new CancellationTokenSource();
        _activeDownload = new ActiveDownload(cancellation, stagingDirectory, outputDirectory, stagingLock);
        int result;
        try
        {
            result = await ProcessRunner.StreamAsync(dependencies.YtDlp, arguments, line =>
        {
            if (line.StartsWith("CLIDL_PROGRESS|", StringComparison.Ordinal))
            {
                progress.Update(line);
            }
            else if (line.StartsWith("CLIDL_PATH:", StringComparison.Ordinal))
            {
                savedPath = line["CLIDL_PATH:".Length..];
            }
        }, line =>
        {
            if (line.StartsWith("CLIDL_PROGRESS|", StringComparison.Ordinal))
            {
                progress.Update(line);
            }
            else if (!string.IsNullOrWhiteSpace(line))
            {
                errors.Add(line);
            }
        }, cancellation.Token);
        }
        finally
        {
            _activeDownload = null;
        }

        if (cancellation.IsCancellationRequested)
        {
            progress.Finish(false);
            Console.WriteLine("Download cancelled.");
            stagingLock.Dispose();
            TryDeleteStagingDirectory(stagingDirectory, outputDirectory);
            return null;
        }

        progress.Finish(result == 0);
        stagingLock.Dispose();
        if (result != 0)
        {
            Console.WriteLine($"Download failed: {errors.LastOrDefault() ?? "yt-dlp exited with an error."}");
            if (errors.Any(line => line.Contains("ffmpeg", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("Install FFmpeg and ensure ffmpeg is available on PATH, then try again.");
            }
            TryDeleteStagingDirectory(stagingDirectory, outputDirectory);
            return null;
        }

        if (string.IsNullOrWhiteSpace(savedPath) || !File.Exists(savedPath))
        {
            // Never throw away what was downloaded: move whatever yt-dlp produced.
            var leftovers = Directory.EnumerateFiles(stagingDirectory)
                .Where(path => !path.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
                    && !path.EndsWith(".ytdl", StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileName(path) != StagingLockName)
                .ToList();
            if (leftovers.Count == 0)
            {
                Console.WriteLine("Download completed, but yt-dlp did not produce a file.");
                TryDeleteStagingDirectory(stagingDirectory, outputDirectory);
                return null;
            }

            var moved = leftovers.Select(path => MoveWithoutOverwrite(path, outputDirectory)).ToList();
            TryDeleteStagingDirectory(stagingDirectory, outputDirectory);
            if (moved.Count > 1)
            {
                Console.WriteLine("Video and audio could not be merged, so they were saved as separate files:");
                foreach (var path in moved) Console.WriteLine($"  {path}");
            }
            return moved[0];
        }

        var finalPath = MoveWithoutOverwrite(savedPath, outputDirectory);
        TryDeleteStagingDirectory(stagingDirectory, outputDirectory);
        return finalPath;
    }

    // Characters Windows does not allow in file names become a plain space
    // (instead of yt-dlp's look-alike Unicode substitutes), then spacing is tidied up.
    internal static readonly string[] TitleCleanupArguments =
    [
        "--replace-in-metadata", "title", """[\\/:*?"<>|]""", " ",
        "--replace-in-metadata", "title", @"\s{2,}", " ",
        "--replace-in-metadata", "title", @"^\s+|\s+$", "",
        // Copy only a non-empty title into clidl_name; the output template falls back to the ID.
        "--parse-metadata", "title:(?P<clidl_name>.+)",
    ];

    internal static string GetAvailablePath(string directory, string fileName)
    {
        var candidate = Path.Combine(directory, fileName);
        if (!File.Exists(candidate)) return candidate;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var number = 1; ; number++)
        {
            candidate = Path.Combine(directory, $"{stem} ({number}){extension}");
            if (!File.Exists(candidate)) return candidate;
        }
    }

    private static string MoveWithoutOverwrite(string sourcePath, string outputDirectory)
    {
        while (true)
        {
            var destination = GetAvailablePath(outputDirectory, Path.GetFileName(sourcePath));
            try
            {
                File.Move(sourcePath, destination, overwrite: false);
                return Path.GetFullPath(destination);
            }
            catch (IOException) when (File.Exists(destination))
            {
                // Another process claimed this name; choose the next number.
            }
        }
    }

    private static void TryDeleteStagingDirectory(string stagingDirectory, string outputDirectory)
    {
        try
        {
            if (Path.GetDirectoryName(Path.GetFullPath(stagingDirectory)) == Path.GetFullPath(outputDirectory)
                && Path.GetFileName(stagingDirectory).StartsWith(".clidl-", StringComparison.Ordinal))
            {
                Directory.Delete(stagingDirectory, recursive: true);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static int SelectMenu(
        IReadOnlyList<string> options,
        int redirectedSelection = 0,
        bool allowQuit = false)
    {
        var selected = 0;
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            for (var index = 0; index < options.Count; index++)
            {
                Console.WriteLine($"{index + 1}. {options[index]}");
            }
            return redirectedSelection;
        }

        while (true)
        {
            for (var index = 0; index < options.Count; index++)
            {
                Console.WriteLine($"[{(index == selected ? '·' : ' ')}] {options[index]}");
            }

            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.UpArrow) selected = (selected - 1 + options.Count) % options.Count;
            else if (key == ConsoleKey.DownArrow) selected = (selected + 1) % options.Count;
            else if (key == ConsoleKey.Q && allowQuit) return -1;
            else if (key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return selected;
            }

            Console.SetCursorPosition(0, Math.Max(0, Console.CursorTop - options.Count));
        }
    }

    private static bool ContinueOrQuit()
    {
        Console.WriteLine();
        Console.WriteLine("Press Enter to download another video, or Q to quit.");
        if (Console.IsInputRedirected) return false;
        return Console.ReadKey(intercept: true).Key != ConsoleKey.Q;
    }

    private static bool ReadYesNo()
    {
        if (Console.IsInputRedirected) return false;
        while (true)
        {
            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.Y)
            {
                Console.WriteLine("y");
                return true;
            }
            if (key == ConsoleKey.N)
            {
                Console.WriteLine("n");
                return false;
            }
        }
    }

    private static void PrintHeader()
    {
        Console.WriteLine($"CLI-dl ver {DisplayVersion}");
        Console.WriteLine("Easy Video Download");
        Console.WriteLine($"Majkelek2563/CLI-dl - {Repository}");
        Console.WriteLine();
    }

    private static void ClearScreen()
    {
        if (!Console.IsOutputRedirected) Console.Clear();
    }

    internal static string FormatDuration(double? seconds)
    {
        if (seconds is null) return "Unknown";
        var duration = TimeSpan.FromSeconds(Math.Max(0, seconds.Value));
        return duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{duration.Minutes:00}:{duration.Seconds:00}";
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? GetDouble(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }
        return null;
    }

    private static int? GetInt(JsonElement element, string name) =>
        GetDouble(element, name) is { } value ? (int)value : null;

    // CLIDL_INSTALL_DIR exists for testing install-only commands (update, uninstall) safely.
    internal static string InstallDirectory =>
        Environment.GetEnvironmentVariable("CLIDL_INSTALL_DIR") is { Length: > 0 } overridden
            ? overridden
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "CLI-dl");

    internal static bool IsInInstallDirectory(string executable) =>
        string.Equals(
            Path.GetFullPath(Path.GetDirectoryName(executable)!).TrimEnd('\\'),
            Path.GetFullPath(InstallDirectory).TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);

    // Removes only CLI-dl's own files, never the folder's other contents. The folder itself is
    // removed only when it is the CLI-dl install folder and nothing else is left in it.
    internal static string BuildUninstallScript(string executable, int processId)
    {
        static string Quote(string value) => $"'{value.Replace("'", "''")}'";
        var directory = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        var installed = IsInInstallDirectory(executable);
        var files = new List<string> { Path.GetFullPath(executable), Path.GetFullPath(executable) + ".old" };
        if (installed)
        {
            files.Add(Path.Combine(directory, "ffmpeg.exe"));
            files.Add(Path.Combine(directory, "ffprobe.exe"));
        }
        files.Add(StateFilePath);

        var script = new StringBuilder();
        script.Append($"$p=Get-Process -Id {processId} -ErrorAction SilentlyContinue; if ($p) {{ $p.WaitForExit() }}; ");
        script.Append($"foreach ($f in @({string.Join(",", files.Select(Quote))})) {{ Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }}; ");
        string[] removeIfEmpty = installed ? [directory, StateDirectory] : [StateDirectory];
        foreach (var emptyDirectory in removeIfEmpty)
        {
            script.Append($"if ((Test-Path -LiteralPath {Quote(emptyDirectory)}) -and -not (Get-ChildItem -LiteralPath {Quote(emptyDirectory)} -Force)) {{ Remove-Item -LiteralPath {Quote(emptyDirectory)} -Force }}; ");
        }
        if (installed)
        {
            script.Append("$userPath=[Environment]::GetEnvironmentVariable('Path','User'); ");
            script.Append($"$newPath=(($userPath -split ';') | Where-Object {{ $_.TrimEnd('\\') -ine {Quote(directory.TrimEnd('\\'))} }}) -join ';'; ");
            script.Append("[Environment]::SetEnvironmentVariable('Path',$newPath,'User')");
        }
        return script.ToString();
    }

    private static int Uninstall()
    {
        Console.Write("Uninstall CLI-dl? [y/n] ");
        string answer;
        while ((answer = (Console.ReadLine() ?? string.Empty).Trim().ToLowerInvariant()) is not ("y" or "n"))
        {
            Console.Write("Please enter y or n: ");
        }
        if (answer == "n")
        {
            Console.WriteLine("Uninstall cancelled.");
            return 0;
        }

        var executable = Environment.ProcessPath;
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(executable)
            || !Path.GetFileName(executable).Equals("clidl.exe", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("This development build cannot uninstall itself.");
            return 1;
        }

        var script = BuildUninstallScript(executable, Environment.ProcessId);
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        Process.Start(new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList =
            {
                "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand", encoded,
            },
        });
        Console.WriteLine("CLI-dl will be removed after this process exits.");
        return 0;
    }
}

internal sealed record ToolCommand(string FileName, IReadOnlyList<string> PrefixArguments)
{
    public ToolCommand WithAdditionalPrefix(params string[] arguments) =>
        new(FileName, PrefixArguments.Concat(arguments).ToArray());
}

internal sealed record Dependencies(ToolCommand YtDlp, string FfmpegPath);

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError)
{
    public string ErrorSummary => StandardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault()
        ?? "yt-dlp exited with an error.";
}

internal static class ProcessRunner
{
    public static async Task<ProcessResult> CaptureAsync(ToolCommand command, IEnumerable<string> arguments)
    {
        try
        {
            using var process = Create(command, arguments, redirect: true);
            process.Start();
            ChildProcessJob.Add(process);
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return new ProcessResult(process.ExitCode, await standardOutput, await standardError);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
        {
            return new ProcessResult(-1, string.Empty, error.Message);
        }
    }

    public static async Task<int> InteractiveAsync(ToolCommand command, IEnumerable<string> arguments)
    {
        try
        {
            using var process = Create(command, arguments, redirect: false);
            process.Start();
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
        {
            Console.WriteLine(error.Message);
            return -1;
        }
    }

    public static async Task<int> StreamAsync(
        ToolCommand command,
        IEnumerable<string> arguments,
        Action<string> onOutput,
        Action<string> onError,
        CancellationToken cancellationToken = default)
    {
        using var process = Create(command, arguments, redirect: true);
        process.Start();
        ChildProcessJob.Add(process);
        using var registration = cancellationToken.Register(() => KillTree(process));
        var outputTask = ReadLinesAsync(process.StandardOutput, onOutput);
        var errorTask = ReadLinesAsync(process.StandardError, onError);
        await Task.WhenAll(process.WaitForExitAsync(), outputTask, errorTask);
        return process.ExitCode;
    }

    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private static Process Create(ToolCommand command, IEnumerable<string> arguments, bool redirect)
    {
        var startInfo = new ProcessStartInfo(command.FileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = redirect,
            RedirectStandardError = redirect,
            CreateNoWindow = redirect,
        };
        if (redirect)
        {
            // Titles and paths can contain any characters (ą, ę, ł, emoji...); keep them intact.
            startInfo.StandardOutputEncoding = Encoding.UTF8;
            startInfo.StandardErrorEncoding = Encoding.UTF8;
            startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
            startInfo.Environment["PYTHONUTF8"] = "1";
        }
        foreach (var argument in command.PrefixArguments.Concat(arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }
        return new Process { StartInfo = startInfo };
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string> handler)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            handler(line);
        }
    }
}

internal sealed class ProgressRenderer(double? expectedBytes)
{
    private const int ProgressBarWidth = 15;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private readonly Dictionary<string, double> _downloaded = [];
    private readonly Dictionary<string, double> _totals = [];
    private readonly object _sync = new();
    private double? _speed;
    private double _shownRatio;
    private int _lastWidth;

    public void Update(string line)
    {
        // CLIDL_PROGRESS|downloaded|total|estimate|speed|filename (filename may contain '|')
        var fields = line.Split('|', 6);
        if (fields.Length < 6) return;
        var downloaded = ParseNumber(fields[1]);
        var total = ParseNumber(fields[2]) ?? ParseNumber(fields[3]);
        var speed = ParseNumber(fields[4]);
        var format = fields[5];
        lock (_sync)
        {
            _downloaded[format] = downloaded ?? 0;
            if (total is not null) _totals[format] = total.Value;
            if (speed is not null) _speed = speed;
            Render(false);
        }
    }

    public void Finish(bool succeeded)
    {
        lock (_sync)
        {
            Render(succeeded);
            Console.WriteLine();
        }
    }

    private void Render(bool finished)
    {
        var downloaded = _downloaded.Values.Sum();
        // yt-dlp's up-front size estimate is often low; trust real totals once they exceed it.
        var total = Math.Max(expectedBytes ?? 0, _totals.Values.Sum());
        if (finished) total = Math.Max(total, downloaded);
        // Totals grow as each stream (video, then audio) starts, so keep the bar moving forward only
        // and leave 100% for when yt-dlp has actually finished.
        var ratio = finished ? 1 : total > 0 ? Math.Min(0.999, downloaded / total) : 0;
        if (!finished) ratio = _shownRatio = Math.Max(_shownRatio, ratio);
        var filled = Math.Min(ProgressBarWidth, (int)Math.Round(ratio * ProgressBarWidth));
        var bar = new string('▮', filled) + new string('·', ProgressBarWidth - filled);
        var elapsed = _stopwatch.Elapsed;
        var totalText = total > 0 ? FormatBytes(total) : "unknown";
        var speed = _speed ?? (elapsed.TotalSeconds > 0 ? downloaded / elapsed.TotalSeconds : 0);
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"{ratio * 100,5:0.0}% [{bar}] | {(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00} | {FormatBytes(downloaded)} of {totalText} | {FormatBytes(speed)}/s");
        Console.Write($"\r{text}{new string(' ', Math.Max(0, _lastWidth - text.Length))}");
        _lastWidth = text.Length;
    }

    private static double? ParseNumber(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static string FormatBytes(double bytes) =>
        (Math.Max(0, bytes) / 1024 / 1024).ToString("0.00", CultureInfo.InvariantCulture) + "mb";
}

internal sealed record MediaFormat(
    string Id,
    string Extension,
    int? Width,
    int? Height,
    double? Fps,
    double? Bitrate,
    double? AudioBitrate,
    double? Size,
    bool HasVideo,
    bool HasAudio);

internal sealed record Quality(
    string Label,
    string Resolution,
    string FormatSelector,
    string MergeContainer,
    double? ExpectedBytes,
    bool AudioOnly = false)
{
    public string Display => $"{Label} | {Resolution}";
}

internal sealed record VideoInfo(string Title, string Author, double? DurationSeconds, List<Quality> Qualities);
