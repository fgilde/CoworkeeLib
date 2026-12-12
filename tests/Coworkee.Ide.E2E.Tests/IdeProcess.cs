using System.Diagnostics;
using System.Text.Json;
using Coworkee.Cli.Tests;

namespace Coworkee.Ide.E2E.Tests;

/// <summary><c>coworkee ide</c> started as a shell starts it: the CLI's build output, the solution, this test as parent; stdout read as protocol lines.</summary>
public sealed class IdeProcess : IAsyncDisposable
{
    private readonly List<string> _lines = [];
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource<string> _url = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private IdeProcess(Process process) => Process = process;

    public Process Process { get; }

    public string Url { get; private set; } = string.Empty;

    public IReadOnlyList<string> StdoutLines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    /// <summary>The Coworkee.Cli.dll of the same configuration as this test.</summary>
    public static string Cli()
    {
        var configuration = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Parent!.Name;
        var dll = Path.Combine(Dotnet.RepositoryRoot(), "src", "Coworkee.Cli", "bin", configuration, "net10.0", "Coworkee.Cli.dll");
        return File.Exists(dll) ? dll : throw new FileNotFoundException("Build src/Coworkee.Cli first.", dll);
    }

    public static async Task<IdeProcess> StartAsync(string solution, string theme = "dark", string lang = "en", int? parent = null, params string[] extra)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = solution,
        };
        foreach (var argument in new[] { Cli(), "ide", "--solution", solution, "--parent", (parent ?? Environment.ProcessId).ToString(System.Globalization.CultureInfo.InvariantCulture), "--theme", theme, "--lang", lang }.Concat(extra))
        {
            start.ArgumentList.Add(argument);
        }

        var ide = new IdeProcess(Process.Start(start)!);
        ide.Process.OutputDataReceived += (_, e) => ide.Received(e.Data);
        ide.Process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } line)
            {
                Console.Error.WriteLine($"[ide] {line}");
            }
        };
        ide.Process.BeginOutputReadLine();
        ide.Process.BeginErrorReadLine();
        var first = await ide._url.Task.WaitAsync(TimeSpan.FromSeconds(60));
        ide.Url = JsonDocument.Parse(first).RootElement.GetProperty("url").GetString()!;
        return ide;
    }

    /// <summary>The address without the token: the root of the host.</summary>
    public string Origin => new Uri(Url).GetLeftPart(UriPartial.Authority);

    public async Task SendAsync(string line)
    {
        await Process.StandardInput.WriteLineAsync(line);
        await Process.StandardInput.FlushAsync();
    }

    public async Task<string> WaitForLineAsync(Func<string, bool> match, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (StdoutLines.FirstOrDefault(match) is { } line)
            {
                return line;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"No such stdout line within {timeout}; got:{Environment.NewLine}{string.Join(Environment.NewLine, StdoutLines)}");
    }

    public Task CloseStdinAsync()
    {
        Process.StandardInput.Close();
        return Task.CompletedTask;
    }

    private void Received(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_gate)
        {
            _lines.Add(line);
        }

        if (line.StartsWith("{\"url\"", StringComparison.Ordinal))
        {
            _url.TrySetResult(line);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!Process.HasExited)
            {
                Process.StandardInput.Close();
                if (!Process.WaitForExit(10_000))
                {
                    Process.Kill(entireProcessTree: true);
                }
            }
        }
        catch (InvalidOperationException)
        {
        }

        await Task.CompletedTask;
        Process.Dispose();
    }
}
