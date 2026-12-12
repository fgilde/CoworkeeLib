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
            var cli = HostCommand.Resolve(Environment.GetEnvironmentVariable(HostCommand.Variable), Environment.GetEnvironmentVariable("PATH"),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), windows: true);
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
            process.Exited += (_, __) => Exited?.Invoke();
            try
            {
                process.Start();
            }
            catch (Win32Exception exception)
            {
                process.Dispose();
                OnError($"{cli}: {exception.Message}");
                OnError("The Coworkee CLI was not found. Install it with: dotnet tool install -g coworkee.cli");
                Exited?.Invoke();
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

        /// <summary>Closes the host's stdin (it ends itself), kills it when it is still there after 3 seconds.</summary>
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

            try
            {
                if (!process.WaitForExit(3000))
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
            }
            catch (Win32Exception)
            {
            }
            finally
            {
                process.Dispose();
            }
        }

        public void Dispose() => Stop();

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
