using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Coworkee.Ide;

/// <summary>
/// One lock file per solution and IDE process (<c>&lt;local app data&gt;/coworkee/ide/&lt;hash&gt;-&lt;parent&gt;.lock</c>, per user) with the host's pid and start time.
/// Starting a host ends a recorded one whose IDE is gone (an orphan) or that the same IDE started before; a host of another running IDE
/// (the same solution open in VS and Rider) stays. A pid that now belongs to another process (start time differs by more than a second) is never ended.
/// </summary>
public static class IdeLock
{
    /// <summary>Per user: a shared /tmp folder would belong to the first user and refuse the others' lock files.</summary>
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local ? local : Path.GetTempPath(), "coworkee", "ide");

    public static string Hash(string solutionRoot)
    {
        var path = Path.GetFullPath(solutionRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (OperatingSystem.IsWindows())
        {
            path = path.ToLowerInvariant();
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16];
    }

    public static IDisposable Acquire(string solutionRoot, int? parent)
    {
        var hash = Hash(solutionRoot);
        Directory.CreateDirectory(Folder);
        foreach (var file in Directory.EnumerateFiles(Folder, hash + "-*.lock"))
        {
            var entry = Read(file);
            if (entry?.Parent is { } recordedParent && recordedParent != (parent ?? 0) && IsRunning(recordedParent))
            {
                continue;
            }

            if (entry?.Started is { } started && entry.Pid != Environment.ProcessId && Process(entry.Pid, started) is { } orphan)
            {
                using (orphan)
                {
                    orphan.Kill(entireProcessTree: true);
                    orphan.WaitForExit(5000);
                }
            }

            TryDelete(file);
        }

        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var path = Path.Combine(Folder, $"{hash}-{parent ?? 0}.lock");
        Write(path, Entry.Of(self, parent ?? 0));
        return new Held(path, self.Id);
    }

    /// <summary>The lock's content: <c>{"pid":..,"started":"&lt;round-trip UTC&gt;","parent":..}</c>.</summary>
    public sealed record Entry(int Pid, string? Started, int? Parent)
    {
        public static Entry Of(Process process, int parent) => new(process.Id, StartTime(process), parent);
    }

    public static void Write(string path, Entry entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(entry, Json));
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static Entry? Read(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<Entry>(File.ReadAllText(file), Json);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string? StartTime(Process process)
    {
        try
        {
            return process.StartTime.ToUniversalTime().ToString("O");
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static bool IsRunning(int pid)
    {
        using var process = Process(pid, null);
        return process is not null;
    }

    /// <summary>The running process with this pid (and this start time, when given), else null.</summary>
    private static Process? Process(int pid, string? started)
    {
        if (pid <= 0)
        {
            return null;
        }

        try
        {
            var process = System.Diagnostics.Process.GetProcessById(pid);
            if (!process.HasExited && (started is null || SameStart(StartTime(process), started)))
            {
                return process;
            }

            process.Dispose();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
        }

        return null;
    }

    /// <summary>
    /// Linux derives a process's start time from boot time and jiffies, so two readers can see values a few milliseconds apart;
    /// a reused pid starts later than that.
    /// </summary>
    public static bool SameStart(string? actual, string recorded) =>
        actual is not null
        && DateTime.TryParse(actual, null, System.Globalization.DateTimeStyles.RoundtripKind, out var a)
        && DateTime.TryParse(recorded, null, System.Globalization.DateTimeStyles.RoundtripKind, out var r)
        && (a - r).Duration() <= TimeSpan.FromSeconds(1);

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class Held(string path, int pid) : IDisposable
    {
        public void Dispose()
        {
            if (Read(path)?.Pid == pid)
            {
                TryDelete(path);
            }
        }
    }
}
