using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using Coworkee.VisualStudio.Core;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace Coworkee.VisualStudio.Shell
{
    /// <summary>Solution Explorer's "Coworkee" submenu: each entry shows the tool window at its page.</summary>
    internal static class ContextCommands
    {
        public const int AddModule = 0x0110, AddEntityHere = 0x0111, Texts = 0x0112, Migrations = 0x0113;

        public static void Register(CoworkeePackage package, OleMenuCommandService commands)
        {
            Add(package, commands, AddModule, () => "/modules/new");
            Add(package, commands, AddEntityHere, () =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                var module = Module(package);
                return module == null ? "/entities/new" : "/entities/new?module=" + Uri.EscapeDataString(module);
            });
            Add(package, commands, Texts, () => "/texts");
            Add(package, commands, Migrations, () => "/migrations");
        }

        private static void Add(CoworkeePackage package, OleMenuCommandService commands, int id, Func<string> page)
        {
            var command = new OleMenuCommand((_, __) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                package.ShowPage(page());
            }, new CommandID(CoworkeePackage.CommandSet, id));
            command.BeforeQueryStatus += (_, __) => command.Visible = command.Enabled = package.Host != null;
            commands.AddCommand(command);
        }

        /// <summary>The item's path as it is written (canonical names are lower case, the module name is not).</summary>
        private static string? Path(IVsHierarchy hierarchy, uint item)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (hierarchy is IVsProject project && project.GetMkDocument(item, out var document) == VSConstants.S_OK && !string.IsNullOrEmpty(document))
            {
                return document;
            }

            return hierarchy.GetCanonicalName(item, out var name) == VSConstants.S_OK && !string.IsNullOrEmpty(name) ? name : null;
        }

        /// <summary>The module of the item selected in Solution Explorer, null for anything else.</summary>
        private static string? Module(CoworkeePackage package)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!(((IServiceProvider)package).GetService(typeof(SVsShellMonitorSelection)) is IVsMonitorSelection selection)
                || !(((IServiceProvider)package).GetService(typeof(SVsSolution)) is IVsSolution solution)
                || solution.GetSolutionInfo(out var directory, out var file, out _) != VSConstants.S_OK
                || selection.GetCurrentSelection(out var hierarchyPointer, out var item, out _, out var containerPointer) != VSConstants.S_OK)
            {
                return null;
            }

            try
            {
                if (hierarchyPointer == IntPtr.Zero || item == (uint)VSConstants.VSITEMID.Selection
                    || !(Marshal.GetObjectForIUnknown(hierarchyPointer) is IVsHierarchy hierarchy)
                    || !(Path(hierarchy, item) is string path))
                {
                    return null;
                }

                return ContextTarget.ModuleOf(path, directory, System.IO.Path.GetFileNameWithoutExtension(file));
            }
            finally
            {
                if (hierarchyPointer != IntPtr.Zero)
                {
                    Marshal.Release(hierarchyPointer);
                }

                if (containerPointer != IntPtr.Zero)
                {
                    Marshal.Release(containerPointer);
                }
            }
        }
    }
}
