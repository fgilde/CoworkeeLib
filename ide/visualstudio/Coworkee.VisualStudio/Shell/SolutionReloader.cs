using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EnvDTE;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace Coworkee.VisualStudio.Shell
{
    /// <summary>
    /// The host's <c>reloadSolution</c>: changed projects of the solution are reloaded, new ones added. When the CLI changed the
    /// solution file itself, VS reads it again on its own (new projects come with it), so nothing is added twice.
    /// </summary>
    internal static class SolutionReloader
    {
        public static void Reload(IServiceProvider services, IReadOnlyList<string> files)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!(services.GetService(typeof(SVsSolution)) is IVsSolution solution)
                || solution.GetSolutionInfo(out _, out var solutionFile, out _) != VSConstants.S_OK)
            {
                return;
            }

            var solutionChanged = files.Any(f => string.Equals(Path.GetFullPath(f), solutionFile, StringComparison.OrdinalIgnoreCase));
            var projects = Projects(solution);
            foreach (var file in files.Where(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && File.Exists(f)))
            {
                if (projects.TryGetValue(Path.GetFullPath(file), out var id))
                {
                    if (solution is IVsSolution4 reload)
                    {
                        reload.ReloadProject(ref id);
                    }
                }
                else if (!solutionChanged && services.GetService(typeof(DTE)) is DTE dte)
                {
                    dte.Solution.AddFromFile(file);
                }
            }
        }

        /// <summary>Project file -> project guid of every project in the solution.</summary>
        private static Dictionary<string, Guid> Projects(IVsSolution solution)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var projects = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            var none = Guid.Empty;
            if (solution.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_ALLINSOLUTION, ref none, out var all) != VSConstants.S_OK)
            {
                return projects;
            }

            var one = new IVsHierarchy[1];
            while (all.Next(1, one, out var fetched) == VSConstants.S_OK && fetched == 1)
            {
                if (one[0].GetCanonicalName((uint)VSConstants.VSITEMID.Root, out var name) == VSConstants.S_OK && !string.IsNullOrEmpty(name)
                    && solution.GetGuidOfProject(one[0], out var id) == VSConstants.S_OK)
                {
                    try
                    {
                        projects[Path.GetFullPath(name)] = id;
                    }
                    catch (ArgumentException)
                    {
                    }
                }
            }

            return projects;
        }
    }
}
