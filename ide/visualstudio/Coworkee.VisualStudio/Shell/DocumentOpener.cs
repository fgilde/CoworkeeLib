using System;
using System.IO;
using Microsoft.VisualStudio.Shell;

namespace Coworkee.VisualStudio.Shell
{
    /// <summary>The host's <c>open</c>: the file in VS's editor, at the line.</summary>
    internal static class DocumentOpener
    {
        public static void Open(IServiceProvider services, string path, int? line)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!File.Exists(path))
            {
                return;
            }

            VsShellUtilities.OpenDocument(services, path, Guid.Empty, out _, out _, out var frame, out var view);
            frame?.Show();
            if (view != null && line is int number && number > 0)
            {
                view.SetCaretPos(number - 1, 0);
                view.CenterLines(number - 1, 1);
            }
        }
    }
}
