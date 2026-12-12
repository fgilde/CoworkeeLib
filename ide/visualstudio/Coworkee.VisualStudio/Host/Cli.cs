using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Coworkee.VisualStudio.Core;

namespace Coworkee.VisualStudio.Host
{
    /// <summary>Finds the Coworkee CLI, checks its version and runs <c>dotnet tool install|update</c> (background threads).</summary>
    internal static class Cli
    {
        /// <summary>The folder that holds <c>.dotnet/tools</c>: <c>DOTNET_CLI_HOME</c> when set (as dotnet does), else the profile.</summary>
        public static string DotnetHome =>
            Environment.GetEnvironmentVariable("DOTNET_CLI_HOME") is string home && home.Length > 0 ? home : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public static string Path => HostCommand.Resolve(Environment.GetEnvironmentVariable(HostCommand.Variable), Environment.GetEnvironmentVariable("PATH"), DotnetHome, windows: true);

        /// <summary><c>dotnet --version</c>, then <c>coworkee --version</c>; the state and the version the CLI printed.</summary>
        public static (CliState State, string? Version) Check(string workingDirectory)
        {
            var dotnet = Run("dotnet", new[] { "--version" }, workingDirectory, null, 60000);
            var cli = dotnet.ExitCode == null ? (null, string.Empty) : Run(Path, new[] { "--version" }, workingDirectory, null, 60000);
            var state = CliCheck.Evaluate(dotnet.ExitCode != null, cli.ExitCode, cli.Output);
            return (state, CliCheck.ParseVersion(cli.Output)?.ToString());
        }

        /// <summary>Runs a program; exit code null when it could not start (or did not end within the timeout).</summary>
        public static (int? ExitCode, string Output) Run(string file, IEnumerable<string> arguments, string workingDirectory, Action<string>? line, int timeout = -1)
        {
            var output = new StringBuilder();
            var start = new ProcessStartInfo(file, CommandLine.Join(arguments))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = workingDirectory,
            };

            // the first run of dotnet would greet in the output
            start.EnvironmentVariables["DOTNET_NOLOGO"] = "1";
            using (var process = new Process { StartInfo = start })
            {
                DataReceivedEventHandler received = (_, e) =>
                {
                    if (e.Data == null)
                    {
                        return;
                    }

                    lock (output)
                    {
                        output.AppendLine(e.Data);
                    }

                    line?.Invoke(e.Data);
                };
                process.OutputDataReceived += received;
                process.ErrorDataReceived += received;
                try
                {
                    process.Start();
                }
                catch (Win32Exception exception)
                {
                    line?.Invoke($"{file}: {exception.Message}");
                    return (null, string.Empty);
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(timeout))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }

                    return (null, output.ToString());
                }

                // the parameterless wait drains the redirected streams
                process.WaitForExit();
                lock (output)
                {
                    return (process.ExitCode, output.ToString());
                }
            }
        }
    }
}
