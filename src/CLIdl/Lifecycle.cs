using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CLIdl;

internal static partial class Program
{
    internal const string StagingPrefix = ".clidl-";
    internal const string StagingLockName = ".clidl.lock";

    private static volatile ActiveDownload? _activeDownload;
    private static readonly List<PosixSignalRegistration> CloseRegistrations = [];

    private sealed record ActiveDownload(
        CancellationTokenSource Cancellation,
        string StagingDirectory,
        string OutputDirectory,
        FileStream StagingLock);

    // Ctrl+C during a download stops only the download and cleans up; otherwise CLI-dl exits.
    private static void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs e)
    {
        if (_activeDownload is { } download)
        {
            e.Cancel = true;
            download.Cancellation.Cancel();
        }
    }

    // Closing the console window or logging off: stop yt-dlp and remove the temporary folder.
    private static void RegisterCloseHandlers()
    {
        foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM })
        {
            try
            {
                CloseRegistrations.Add(PosixSignalRegistration.Create(signal, _ => AbortActiveDownload()));
            }
            catch (PlatformNotSupportedException) { }
        }
    }

    private static void AbortActiveDownload()
    {
        if (_activeDownload is not { } download) return;
        try
        {
            download.Cancellation.Cancel();
        }
        catch (ObjectDisposedException) { }
        download.StagingLock.Dispose();
        // yt-dlp may need a moment to release its files after being stopped.
        for (var attempt = 0; attempt < 10 && Directory.Exists(download.StagingDirectory); attempt++)
        {
            TryDeleteStagingDirectory(download.StagingDirectory, download.OutputDirectory);
            if (Directory.Exists(download.StagingDirectory)) Thread.Sleep(200);
        }
    }

    // Removes temporary folders left behind by a CLI-dl that was closed or crashed mid-download.
    // A folder whose lock file is still held belongs to a CLI-dl that is still running.
    internal static void DeleteAbandonedStagingDirectories(string outputDirectory)
    {
        if (!Directory.Exists(outputDirectory)) return;
        IEnumerable<string> candidates;
        try
        {
            candidates = Directory.EnumerateDirectories(outputDirectory, StagingPrefix + "*").ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var directory in candidates)
        {
            try
            {
                var lockPath = Path.Combine(directory, StagingLockName);
                if (File.Exists(lockPath)) File.Delete(lockPath);
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}

// Every yt-dlp/FFmpeg process CLI-dl starts joins this job. Windows ends all of them as soon as
// CLI-dl itself ends, however that happens (window closed, Ctrl+C, Task Manager).
internal static class ChildProcessJob
{
    private static readonly IntPtr Handle = Create();

    public static void Add(Process process)
    {
        if (Handle == IntPtr.Zero) return;
        try
        {
            AssignProcessToJobObject(Handle, process.Handle);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private static IntPtr Create()
    {
        if (!OperatingSystem.IsWindows()) return IntPtr.Zero;
        var job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;

        var info = new JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation { LimitFlags = JobObjectLimitKillOnJobClose },
        };
        var size = Marshal.SizeOf<JobObjectExtendedLimitInformation>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, buffer, false);
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformationClass, buffer, (uint)size))
            {
                CloseHandle(job);
                return IntPtr.Zero;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return job;
    }

    private const uint JobObjectLimitKillOnJobClose = 0x2000;
    private const int JobObjectExtendedLimitInformationClass = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
