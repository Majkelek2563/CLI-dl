using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;

namespace CLIdl;

internal static partial class Program
{
    private const string ReleaseAssetName = "clidl-windows-x64.zip";

    private static readonly HttpClient Http = CreateHttpClient();

    internal static string StateDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CLI-dl");

    internal static string StateFilePath => Path.Combine(StateDirectory, "state.json");

    private sealed class State
    {
        public string? SkippedYtDlpVersion { get; set; }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CLI-dl", DisplayVersion));
        return client;
    }

    // ---------- yt-dlp ----------

    // Asked on every launch while a newer yt-dlp exists, unless the user chose Skip for that version.
    private static async Task<Dependencies> OfferYtDlpUpdateAsync(Dependencies dependencies)
    {
        var currentTask = GetInstalledYtDlpVersionAsync(dependencies.YtDlp);
        var latestTask = GetLatestYtDlpVersionAsync(TimeSpan.FromSeconds(4));
        var current = await currentTask;
        var latest = await latestTask;
        if (current is null || latest is null || CompareVersions(latest, current) <= 0) return dependencies;

        var state = LoadState();
        if (string.Equals(state.SkippedYtDlpVersion, latest, StringComparison.Ordinal)) return dependencies;

        Console.WriteLine($"Update to yt-dlp {latest}? Without it, downloads may stop working. (installed: {current})");
        Console.WriteLine("No asks again next time, Skip hides this version.");
        switch (SelectMenu(["Yes", "No", "Skip"], redirectedSelection: 1))
        {
            case 0:
                await UpdateYtDlpAsync(dependencies.YtDlp);
                PauseBriefly();
                break;
            case 2:
                state.SkippedYtDlpVersion = latest;
                SaveState(state);
                break;
        }
        return dependencies;
    }

    private static async Task<int> YtDlpUpdateCommandAsync()
    {
        var ytDlp = await FindYtDlpExecutableAsync() ?? await FindYtDlpModuleAsync(await FindPythonAsync());
        if (ytDlp is null)
        {
            Console.WriteLine("yt-dlp is not installed. Run clidl to install it.");
            return 1;
        }

        var current = await GetInstalledYtDlpVersionAsync(ytDlp);
        var latest = await GetLatestYtDlpVersionAsync(TimeSpan.FromSeconds(15));
        if (latest is null)
        {
            Console.WriteLine("Could not check the latest yt-dlp version. Trying to update anyway...");
        }
        else if (current is not null && CompareVersions(latest, current) <= 0)
        {
            Console.WriteLine($"yt-dlp is up to date ({current}).");
            return 0;
        }

        return await UpdateYtDlpAsync(ytDlp) ? 0 : 1;
    }

    private static async Task<bool> UpdateYtDlpAsync(ToolCommand ytDlp)
    {
        Console.WriteLine("Updating yt-dlp...");
        var before = await GetInstalledYtDlpVersionAsync(ytDlp);
        var (python, needsUserInstall) = await FindPythonOwningAsync(ytDlp);
        var executablePath = ytDlp.PrefixArguments.Count == 0 ? FindOnPath(ytDlp.FileName) : null;

        ProcessResult result;
        if (python is not null)
        {
            string[] pip = ["-m", "pip", "install", "--upgrade", "--disable-pip-version-check", "--quiet", "yt-dlp[default]"];
            result = await ProcessRunner.CaptureAsync(python, needsUserInstall ? [.. pip, "--user"] : pip);
            if (result.ExitCode != 0 && !needsUserInstall)
            {
                result = await ProcessRunner.CaptureAsync(python, [.. pip, "--user"]);
            }
        }
        else if (executablePath?.Contains(@"\WinGet\", StringComparison.OrdinalIgnoreCase) == true)
        {
            result = await ProcessRunner.CaptureAsync(new ToolCommand("winget", []),
            [
                "upgrade", "--exact", "--id", "yt-dlp.yt-dlp", "--silent",
                "--accept-package-agreements", "--accept-source-agreements",
            ]);
        }
        else
        {
            result = await ProcessRunner.CaptureAsync(ytDlp, ["-U"]);
        }

        var after = await GetInstalledYtDlpVersionAsync(ytDlp);
        if (result.ExitCode == 0 && after is not null)
        {
            Console.WriteLine(before is not null && after != before
                ? $"yt-dlp updated: {before} -> {after}"
                : $"yt-dlp is now at {after}.");
            return true;
        }

        var details = result.StandardError.Trim().Length > 0 ? result.ErrorSummary : result.StandardOutput.Trim();
        Console.WriteLine($"yt-dlp update failed: {details}");
        return false;
    }

    // pip-installed yt-dlp must be updated with the Python it belongs to (yt-dlp -U refuses).
    private static async Task<(ToolCommand? Python, bool NeedsUserInstall)> FindPythonOwningAsync(ToolCommand ytDlp)
    {
        var prefix = ytDlp.PrefixArguments;
        if (prefix.Count >= 2 && prefix[^2] == "-m" && prefix[^1] == "yt_dlp")
        {
            return (new ToolCommand(ytDlp.FileName, prefix.Take(prefix.Count - 2).ToArray()), false);
        }

        var executable = FindOnPath(ytDlp.FileName);
        var scripts = executable is null ? null : Path.GetDirectoryName(executable);
        if (scripts is null || !Path.GetFileName(scripts).Equals("Scripts", StringComparison.OrdinalIgnoreCase))
        {
            return (null, false);
        }

        // Normal installs keep python.exe next to Scripts; virtual environments keep it inside.
        var python = new[] { Path.GetDirectoryName(scripts)!, scripts }
            .Select(directory => Path.Combine(directory, "python.exe"))
            .FirstOrDefault(File.Exists);
        return python is not null
            ? (new ToolCommand(python, []), false)
            // A per-user Scripts folder (%APPDATA%\Python\...) has no python.exe of its own.
            : (await FindPythonAsync(), true);
    }

    private static string? FindOnPath(string fileName)
    {
        if (Path.IsPathRooted(fileName)) return File.Exists(fileName) ? fileName : null;
        string[] names = Path.HasExtension(fileName) ? [fileName] : [fileName + ".exe", fileName + ".cmd", fileName];
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var name in names)
            {
                try
                {
                    var candidate = Path.Combine(directory.Trim('"'), name);
                    if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                }
                catch (ArgumentException) { }
            }
        }
        return null;
    }

    private static async Task<string?> GetInstalledYtDlpVersionAsync(ToolCommand ytDlp)
    {
        var result = await ProcessRunner.CaptureAsync(ytDlp, ["--version"]);
        if (result.ExitCode != 0) return null;
        return result.StandardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();
    }

    private static async Task<string?> GetLatestYtDlpVersionAsync(TimeSpan timeout)
    {
        try
        {
            using var cancellation = new CancellationTokenSource(timeout);
            await using var stream = await Http.GetStreamAsync("https://pypi.org/pypi/yt-dlp/json", cancellation.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellation.Token);
            return document.RootElement.GetProperty("info").GetProperty("version").GetString();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException
                                          or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null; // Offline or PyPI unreachable: just skip the check.
        }
    }

    // ---------- CLI-dl itself ----------

    private static async Task<int> SelfUpdateAsync()
    {
        var executable = Environment.ProcessPath;
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(executable)
            || !Path.GetFileName(executable).Equals("clidl.exe", StringComparison.OrdinalIgnoreCase)
            || !IsInInstallDirectory(executable))
        {
            Console.WriteLine("This copy of CLI-dl isn't installed, so it can't update itself. Install the latest version with:");
            Console.WriteLine($"  Invoke-RestMethod https://raw.githubusercontent.com/{RepositoryName}/main/install.ps1 | Invoke-Expression");
            return 1;
        }

        Console.WriteLine("Checking for CLI-dl updates...");
        string latest;
        string downloadUrl;
        try
        {
            using var response = await Http.GetAsync($"https://api.github.com/repos/{RepositoryName}/releases/latest");
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            latest = document.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v', 'V');
            downloadUrl = document.RootElement.GetProperty("assets").EnumerateArray()
                .Where(asset => asset.GetProperty("name").GetString() == ReleaseAssetName)
                .Select(asset => asset.GetProperty("browser_download_url").GetString())
                .FirstOrDefault() ?? throw new InvalidOperationException($"The latest release has no {ReleaseAssetName}.");
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException
                                          or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Console.WriteLine($"Could not check for updates: {error.Message}");
            return 1;
        }

        if (CompareVersions(latest, DisplayVersion) <= 0)
        {
            Console.WriteLine($"CLI-dl is up to date ({DisplayVersion}).");
            return 0;
        }

        Console.WriteLine($"Updating CLI-dl {DisplayVersion} -> {latest}...");
        var temporary = Path.Combine(Path.GetTempPath(), $"clidl-update-{Guid.NewGuid():N}");
        var zipPath = Path.Combine(temporary, ReleaseAssetName);
        var extracted = Path.Combine(temporary, "files");
        try
        {
            Directory.CreateDirectory(temporary);
            await DownloadFileAsync(downloadUrl, zipPath);
            ZipFile.ExtractToDirectory(zipPath, extracted);
            if (!File.Exists(Path.Combine(extracted, "clidl.exe")))
            {
                Console.WriteLine("The release archive does not contain clidl.exe. Nothing was changed.");
                return 1;
            }

            // A running .exe can't be overwritten, but it can be renamed out of the way.
            var installDirectory = Path.GetDirectoryName(executable)!;
            var oldExecutable = executable + ".old";
            if (File.Exists(oldExecutable)) File.Delete(oldExecutable);
            File.Move(executable, oldExecutable);
            try
            {
                foreach (var file in Directory.EnumerateFiles(extracted))
                {
                    File.Copy(file, Path.Combine(installDirectory, Path.GetFileName(file)), overwrite: true);
                }
            }
            catch
            {
                if (!File.Exists(executable)) File.Move(oldExecutable, executable);
                throw;
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException
                                          or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.WriteLine($"Update failed: {error.Message}");
            return 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(temporary)) Directory.Delete(temporary, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        Console.WriteLine($"CLI-dl updated to {latest}.");
        return 0;
    }

    private static async Task DownloadFileAsync(string url, string destination)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var source = await response.Content.ReadAsStreamAsync();
        await using var target = File.Create(destination);
        var buffer = new byte[81920];
        long downloaded = 0;
        var shownPercent = -1;
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read));
            downloaded += read;
            var percent = total > 0 ? (int)(downloaded * 100 / total.Value) : -1;
            if (percent > shownPercent)
            {
                shownPercent = percent;
                Console.Write($"\rDownloading... {percent,3}%");
            }
        }
        Console.WriteLine();
    }

    private static void DeleteOldExecutableAfterUpdate()
    {
        if (Environment.ProcessPath is not { } executable) return;
        try
        {
            var old = executable + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---------- shared ----------

    // Compares dotted version numbers: "2026.11.23" < "2026.12.1" < "2026.12.1.123456"; "v0.03" == "0.3".
    internal static int CompareVersions(string left, string right)
    {
        static long[] Parse(string value) => value.Trim().TrimStart('v', 'V')
            .Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => long.TryParse(new string(part.TakeWhile(char.IsDigit).ToArray()), out var number) ? number : 0)
            .ToArray();

        var a = Parse(left);
        var b = Parse(right);
        for (var index = 0; index < Math.Max(a.Length, b.Length); index++)
        {
            var difference = (index < a.Length ? a[index] : 0).CompareTo(index < b.Length ? b[index] : 0);
            if (difference != 0) return difference;
        }
        return 0;
    }

    private static State LoadState()
    {
        try
        {
            return File.Exists(StateFilePath)
                ? JsonSerializer.Deserialize<State>(File.ReadAllText(StateFilePath)) ?? new State()
                : new State();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new State();
        }
    }

    private static void SaveState(State state)
    {
        try
        {
            Directory.CreateDirectory(StateDirectory);
            File.WriteAllText(StateFilePath, JsonSerializer.Serialize(state));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void PauseBriefly()
    {
        if (!Console.IsOutputRedirected) Thread.Sleep(1500);
    }
}
