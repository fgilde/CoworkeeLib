using System;
using System.Diagnostics;
using Coworkee.VisualStudio.Core;
using Coworkee.VisualStudio.Host;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;
using Task = System.Threading.Tasks.Task;
using TaskScheduler = System.Threading.Tasks.TaskScheduler;

namespace Coworkee.VisualStudio.Shell
{
    /// <summary>
    /// Before the host starts: is the .NET SDK there, is the CLI there and new enough. If not, an info bar offers to install or update it
    /// (the output goes to the "Coworkee" pane of the Output window), checks again and starts the host.
    /// </summary>
    internal sealed class CliSetup
    {
        private const string Bar = "cli";
        private static readonly Guid PaneGuid = new Guid("5b0f9c3e-7f53-4a8e-9b0a-3f3c1e6c2d41");
        private readonly CoworkeePackage _package;
        private readonly InfoBars _bars;

        public CliSetup(CoworkeePackage package, InfoBars bars)
        {
            _package = package;
            _bars = bars;
        }

        private static string Language => VsTheme.Language;

        public async Task CheckAndStartAsync(HostProcess host)
        {
            await TaskScheduler.Default;
            var (state, version) = Cli.Check(host.SolutionDirectory);
            await _package.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (_package.Host != host)
            {
                return;
            }

            switch (state)
            {
                case CliState.Ok:
                    _bars.Close(Bar);
                    _package.StartHost();
                    return;
                case CliState.NoSdk:
                    Fail(host, ShellTexts.Get(Language, "NoSdk"), (ShellTexts.Get(Language, "DownloadSdk"), () => Browse(CliCheck.SdkDownload)));
                    return;
                case CliState.TooOld:
                    Fail(host, ShellTexts.Format(Language, "CliTooOld", version ?? "?", CliCheck.MinimumVersion), (ShellTexts.Get(Language, "Update"), () => Fix(host, state)));
                    return;
                default:
                    Fail(host, ShellTexts.Get(Language, "CliMissing"), (ShellTexts.Get(Language, "Install"), () => Fix(host, state)));
                    return;
            }
        }

        private void Fail(HostProcess host, string text, (string Text, Action Run) action)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            host.Fail(text);
            _bars.Warning(Bar, text, action);
        }

        private void Fix(HostProcess host, CliState state) => _package.JoinableTaskFactory.RunAsync(async () =>
        {
            await _package.JoinableTaskFactory.SwitchToMainThreadAsync();
            var pane = Pane();
            pane?.Clear();
            pane?.Activate();
            ShowOutputWindow();
            _bars.Info(Bar, ShellTexts.Get(Language, "Installing"));
            var arguments = CliCheck.DotnetArgs(state);
            pane?.OutputStringThreadSafe("dotnet " + CommandLine.Join(arguments) + Environment.NewLine);

            await TaskScheduler.Default;
#pragma warning disable VSTHRD010 // OutputStringThreadSafe is meant for any thread
            var (exitCode, _) = Cli.Run("dotnet", arguments, host.SolutionDirectory, line => pane?.OutputStringThreadSafe(line + Environment.NewLine));
#pragma warning restore VSTHRD010
            await _package.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (exitCode != 0)
            {
                _bars.Error(Bar, ShellTexts.Get(Language, "InstallFailed"), (ShellTexts.Get(Language, state == CliState.TooOld ? "Update" : "Install"), () => Fix(host, state)));
                return;
            }

            _bars.Close(Bar);
            _package.StatusText(ShellTexts.Get(Language, "Ready"));
            host.Reset();
            _package.RaiseHostChanged();
            await CheckAndStartAsync(host);
        }).FileAndForget("coworkee/installcli");

        private IVsOutputWindowPane? Pane()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!(((IServiceProvider)_package).GetService(typeof(SVsOutputWindow)) is IVsOutputWindow output))
            {
                return null;
            }

            var id = PaneGuid;
            if (output.GetPane(ref id, out var pane) != VSConstants.S_OK)
            {
                output.CreatePane(ref id, "Coworkee", 1, 1);
                output.GetPane(ref id, out pane);
            }

            return pane;
        }

        private void ShowOutputWindow()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var id = new Guid(ToolWindowGuids80.Outputwindow);
            if (((IServiceProvider)_package).GetService(typeof(SVsUIShell)) is IVsUIShell shell
                && shell.FindToolWindow((uint)__VSFINDTOOLWIN.FTW_fForceCreate, ref id, out var frame) == VSConstants.S_OK)
            {
                frame.Show();
            }
        }

        private static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
