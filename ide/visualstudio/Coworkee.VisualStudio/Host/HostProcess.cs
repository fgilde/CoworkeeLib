using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Coworkee.VisualStudio.Core;

namespace Coworkee.VisualStudio.Host
{
    /// <summary>
    /// One <c>coworkee ide</c> per solution: started with the solution folder, VS's pid and theme, ended by closing its stdin.
    /// Events come on background threads.
    /// </summary>
    internal sealed class HostProcess : IDisposable
    {
        private readonly object _gate = new object();
        private readonly LinkedList<string> _errors = new LinkedList<string>();
        private Process? _process;
        private StreamWriter? _input;

        public HostProcess(string solutionDirectory) => SolutionDirectory = solutionDirectory;

        public string SolutionDirectory { get; }

        /// <summary>The page of the UI, null until the host printed it.</summary>
        public string? Url { get; private set; }

        public bool IsRunning => _process is { HasExited: false };

        /// <summary>The host ended or could not start (not: not started yet).</summary>
        public bool Ended { get; private set; }

        public event Action<HostMessage>? Message;

        /// <summary>The host ended or could not start; <see cref="Errors"/> says why.</summary>
        public event Action? Exited;

        /// <summary>The last 50 lines of the host's stderr (or why it could not start).</summary>
        public IReadOnlyList<string> Errors
        {
            get
            {
                lock (_gate)
                {
                    return new List<string>(_errors);
                }
            }
        }

        public void Start(ThemeInfo theme, string language)
        {
            Stop();
            lock (_gate)
            {
                _errors.Clear();
            }

            Url = null;
            Ended = false;
            var cli = Cli.Path;
            var start = new ProcessStartInfo(cli, CommandLine.Join(HostCommand.Args(SolutionDirectory, Process.GetCurrentProcess().Id, theme, language)))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = SolutionDirectory,
            };

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => OnOutput(e.Data);
            process.ErrorDataReceived += (_, e) => OnError(e.Data);
            // a host ended by Stop (restart, solution closed) is no failure
            process.Exited += (_, __) =>
            {
                if (_process == process)
                {
                    // Exited can come before the last stderr lines: the parameterless wait reads the output to its end
                    try
                    {
                        process.WaitForExit();
                    }
                    catch (InvalidOperationException)
                    {
                    }

                    End();
                }
            };
            try
            {
                process.Start();
            }
            catch (Win32Exception exception)
            {
                process.Dispose();
                OnError($"{cli}: {exception.Message}");
                OnError("The Coworkee CLI was not found. Install it with: dotnet tool install -g coworkee.cli");
                End();
                return;
            }

            // .NET Framework writes stdin in the system code page: the protocol is UTF-8
            _input = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            _process = process;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        /// <summary>Sends one protocol line (theme, navigate); ignored while no host runs.</summary>
        public void Send(string line)
        {
            lock (_gate)
            {
                try
                {
                    _input?.WriteLine(line);
                }
                catch (IOException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        /// <summary>
        /// Closes the host's stdin (it ends itself) and returns at once (the solution closes on the UI thread); a host still there after
        /// 3 seconds is killed with its children (<c>coworkee run</c>, the app host).
        /// </summary>
        public void Stop()
        {
            var process = _process;
            _process = null;
            lock (_gate)
            {
                try
                {
                    _input?.Dispose();
                }
                catch (IOException)
                {
                }

                _input = null;
            }

            if (process == null)
            {
                return;
            }

            _ = System.Threading.Tasks.Task.Run(() =>
            {
                using (process)
                {
                    ProcessTree.EndOrKill(process, 3000);
                }
            });
        }

        public void Dispose() => Stop();

        /// <summary>Not started (the CLI check failed): the tool window shows the reason.</summary>
        public void Fail(string reason)
        {
            Stop();
            lock (_gate)
            {
                _errors.Clear();
            }

            OnError(reason);
            End();
        }

        /// <summary>Before a new check: the tool window says "Starting" again.</summary>
        public void Reset() => Ended = false;

        private void End()
        {
            Ended = true;
            Exited?.Invoke();
        }

        private void OnOutput(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            var message = Protocol.Parse(line!);
            if (message is UrlMessage url)
            {
                Url = url.Url;
            }

            Message?.Invoke(message);
        }

        private void OnError(string? line)
        {
            if (line == null)
            {
                return;
            }

            lock (_gate)
            {
                _errors.AddLast(line);
                while (_errors.Count > 50)
                {
                    _errors.RemoveFirst();
                }
            }
        }
    }
}
