using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Coworkee.Cli.Spec.Assistant;

/// <summary>Starts a tool as a child process: a headless turn with parsed output, or its own terminal UI.</summary>
public static class AssistantRunner
{
    /// <summary>
    /// One headless turn in <see cref="AssistantRequest.WorkingDirectory"/>; the events of its output go to <paramref name="onEvent"/>, a failure
    /// without an error event of its own as the last lines of its error output. Cancelling kills the tool with its children.
    /// </summary>
    public static async Task<int> RunAsync(InstalledTool tool, AssistantRequest request, Action<AssistantEvent> onEvent, CancellationToken cancellationToken)
    {
        var temp = Directory.CreateTempSubdirectory("coworkee-assistant-").FullName;
        try
        {
            var launch = tool.Tool.Adapter.Headless(request, temp);
            var start = Prepare(tool.Path, launch, request.WorkingDirectory);
            start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
            start.StandardInputEncoding = new UTF8Encoding(false);
            start.StandardOutputEncoding = start.StandardErrorEncoding = Encoding.UTF8;
            start.CreateNoWindow = true;
            using var process = Process.Start(start)!;
            using var kill = cancellationToken.Register(() => Kill(process));
            var errors = new Queue<string>();
            var failed = false;
            // a reader that fails (onEvent threw) ends the tool: else it runs on, and blocks once nobody reads its output
            Task Read(Func<Task> read) => Task.Run(async () =>
            {
                try
                {
                    await read();
                }
                catch
                {
                    Kill(process);
                    throw;
                }
            }, CancellationToken.None);
            var errorReading = Read(async () =>
            {
                while (await process.StandardError.ReadLineAsync(CancellationToken.None) is { } line)
                {
                    lock (errors)
                    {
                        errors.Enqueue(line);
                        if (errors.Count > 12)
                        {
                            errors.Dequeue();
                        }
                    }
                }
            });
            var outputReading = Read(async () =>
            {
                while (await process.StandardOutput.ReadLineAsync(CancellationToken.None) is { } line)
                {
                    foreach (var @event in tool.Tool.Adapter.Parse(line))
                    {
                        failed |= @event.Kind == AssistantEventKind.Error;
                        onEvent(@event);
                    }
                }
            });
            try
            {
                try
                {
                    await process.StandardInput.WriteAsync(launch.Input ?? string.Empty);
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                    // the tool ended before it read its input: its output says why
                }

                await Task.WhenAll(outputReading, errorReading);
                await process.WaitForExitAsync(CancellationToken.None);
            }
            catch
            {
                Kill(process);
                throw;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 && !failed)
            {
                string tail;
                lock (errors)
                {
                    tail = string.Join(Environment.NewLine, errors).Trim();
                }

                onEvent(new AssistantEvent(AssistantEventKind.Error, tail.Length > 0 ? tail : $"{tool.Tool.Name} ended with exit code {process.ExitCode}."));
            }

            return process.ExitCode;
        }
        finally
        {
            Delete(temp);
        }
    }

    /// <summary>
    /// The tool's own terminal UI in <paramref name="workingDirectory"/>, with the Coworkee MCP server; returns when the user leaves it.
    /// Ctrl+C belongs to the tool meanwhile (this process ignores it).
    /// </summary>
    public static async Task<int> RunInteractiveAsync(InstalledTool tool, IReadOnlyList<string> mcpServer, string workingDirectory)
    {
        var temp = Directory.CreateTempSubdirectory("coworkee-assistant-").FullName;
        static void Ignore(object? sender, ConsoleCancelEventArgs e) => e.Cancel = true;
        Console.CancelKeyPress += Ignore;
        try
        {
            using var process = Process.Start(Prepare(tool.Path, tool.Tool.Adapter.Interactive(mcpServer, temp), workingDirectory))!;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        finally
        {
            Console.CancelKeyPress -= Ignore;
            Delete(temp);
        }
    }

    /// <summary>The start of <paramref name="program"/> with the files and environment of <paramref name="launch"/>.</summary>
    public static ProcessStartInfo Prepare(string program, AssistantLaunch launch, string workingDirectory)
    {
        foreach (var (path, content) in launch.Files)
        {
            File.WriteAllText(path, content);
        }

        var start = Start(program, launch.Arguments, workingDirectory, OperatingSystem.IsWindows());
        start.UseShellExecute = false;
        foreach (var (name, value) in launch.Environment)
        {
            start.Environment[name] = value;
        }

        return start;
    }

    /// <summary>
    /// The start of <paramref name="program"/> with <paramref name="args"/>. A .cmd or .bat (npm installs on Windows) runs through cmd.exe, which reads
    /// the command line itself: every argument is quoted there, so <c>&amp; | &lt; &gt; ^ ( )</c> stay text; quotes and percent signs are refused.
    /// </summary>
    public static ProcessStartInfo Start(string program, IReadOnlyList<string> args, string workingDirectory, bool windows)
    {
        if (windows && Path.GetExtension(program).ToLowerInvariant() is ".cmd" or ".bat")
        {
            return new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe")
            {
                WorkingDirectory = workingDirectory,
                Arguments = "/d /s /c \"" + string.Join(' ', new[] { program }.Concat(args).Select(CmdQuote)) + "\"",
            };
        }

        var start = new ProcessStartInfo(program) { WorkingDirectory = workingDirectory };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        return start;
    }

    public static string CmdQuote(string arg) =>
        arg.Contains('"', StringComparison.Ordinal) || arg.Contains('%', StringComparison.Ordinal)
            ? throw new ArgumentException($"{arg} can not be passed through cmd.exe.", nameof(arg))
            // a backslash before the closing quote would escape it
            : "\"" + (arg.EndsWith('\\') ? arg + "\\" : arg) + "\"";

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // already ended
        }
    }

    private static void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // a tool that still holds a file: the temp folder keeps it
        }
    }
}
