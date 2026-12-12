using System.Diagnostics;
using System.Text;

namespace Coworkee.Ide;

/// <summary>Runs <paramref name="command"/> in <paramref name="workingDirectory"/>, hands every output line to <paramref name="line"/> and returns the exit code.</summary>
public delegate Task<int> ProcessLauncher(IReadOnlyList<string> command, string workingDirectory, Action<string> line, CancellationToken cancellationToken);

public static class ProcessLaunchers
{
    /// <summary>A real process: no input (a prompt reads the end and takes its default), stdout and stderr as lines, the whole tree killed on cancel.</summary>
    public static ProcessLauncher Default { get; } = async (command, workingDirectory, line, cancellationToken) =>
    {
        var start = new ProcessStartInfo(command[0])
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in command.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["NO_COLOR"] = "1";
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Forward(e.Data);
        process.ErrorDataReceived += (_, e) => Forward(e.Data);
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using (cancellationToken.Register(() => Kill(process)))
        {
            await process.WaitForExitAsync(CancellationToken.None);
        }

        // the output events can trail the exit
        process.WaitForExit();
        cancellationToken.ThrowIfCancellationRequested();
        return process.ExitCode;

        void Forward(string? text)
        {
            if (text is not null)
            {
                line(text);
            }
        }
    };

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // ended already
        }
    }
}
