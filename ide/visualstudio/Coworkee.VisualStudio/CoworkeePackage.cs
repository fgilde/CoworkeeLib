using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Threading;
using Coworkee.VisualStudio.Core;
using Coworkee.VisualStudio.Host;
using Coworkee.VisualStudio.ToolWindow;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using SolutionEvents = Microsoft.VisualStudio.Shell.Events.SolutionEvents;
using Task = System.Threading.Tasks.Task;

namespace Coworkee.VisualStudio
{
    /// <summary>
    /// Loads in the background with any solution, stays silent unless it is a Coworkee solution; then it activates the "Coworkee solution"
    /// UI context (the command shows) and starts one <c>coworkee ide</c> host for it.
    /// </summary>
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [Guid(PackageGuidString)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExistsAndFullyLoaded_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(CoworkeeToolWindow), Style = VsDockStyle.Tabbed, Window = "3ae79031-e1bc-11d0-8f78-00a0c9110057")]
    public sealed class CoworkeePackage : AsyncPackage
    {
        public const string PackageGuidString = "fccc364b-11b5-4aa4-97c4-2f8f252eec90";
        public static readonly Guid CommandSet = new Guid("512eb3d5-e806-47fd-ae4f-6188c7f4884b");
        public static readonly Guid SolutionContext = new Guid("a1af8a55-73ab-4b0c-b2ec-4b0e8c74d12b");
        public const int ShowToolWindowCommandId = 0x0100;

        internal static CoworkeePackage? Instance { get; private set; }

        /// <summary>The host of the open Coworkee solution, null in other solutions.</summary>
        internal HostProcess? Host { get; private set; }

        /// <summary>A host started or ended (UI thread).</summary>
        internal event Action? HostChanged;

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            Instance = this;
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            if (await GetServiceAsync(typeof(IMenuCommandService)) is OleMenuCommandService commands)
            {
                var show = new OleMenuCommand((_, __) => ShowToolWindow(), new CommandID(CommandSet, ShowToolWindowCommandId));
                show.BeforeQueryStatus += (_, __) => show.Visible = show.Enabled = Host != null;
                commands.AddCommand(show);
            }

            SolutionEvents.OnAfterOpenSolution += (_, __) => OnSolutionOpened();
            SolutionEvents.OnBeforeCloseSolution += (_, __) => OnSolutionClosing();
            VSColorTheme.ThemeChanged += _ =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Host?.Send(Protocol.Theme(VsTheme.Current()));
            };

            // the package loads after the solution: look at the one that is open
            OnSolutionOpened();
        }

        internal void ShowToolWindow() => JoinableTaskFactory.RunAsync(async () =>
        {
            await ShowToolWindowAsync(typeof(CoworkeeToolWindow), 0, true, DisposalToken);
        }).FileAndForget("coworkee/showtoolwindow");

        /// <summary>Starts the host again (the tool window's "Restart").</summary>
        internal void RestartHost()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Host?.Start(VsTheme.Current(), VsTheme.Language);
            HostChanged?.Invoke();
        }

        private void OnSolutionOpened()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Host != null || !(GetService(typeof(SVsSolution)) is IVsSolution solution)
                || solution.GetSolutionInfo(out var directory, out _, out _) != VSConstants.S_OK || !CoworkeeSolution.IsCoworkee(directory))
            {
                return;
            }

            UIContext.FromUIContextGuid(SolutionContext).IsActive = true;
            Host = new HostProcess(directory);
            Host.Start(VsTheme.Current(), VsTheme.Language);
            HostChanged?.Invoke();
        }

        private void OnSolutionClosing()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            UIContext.FromUIContextGuid(SolutionContext).IsActive = false;
            var host = Host;
            Host = null;
            HostChanged?.Invoke();
            host?.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Host?.Dispose();
                Host = null;
            }

            base.Dispose(disposing);
        }
    }
}
