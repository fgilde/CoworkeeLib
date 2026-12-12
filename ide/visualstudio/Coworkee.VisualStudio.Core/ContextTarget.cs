using System;
using System.IO;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>The module a Solution Explorer item belongs to, for "Add entity here".</summary>
    public static class ContextTarget
    {
        // the app's own projects that are no module
        private static readonly string[] Libraries =
        {
            "Contracts", "Application", "Infrastructure", "Web", "Web.Client", "Api", "Auth", "AppHost", "Migrations", "ServiceDefaults",
        };

        /// <summary>
        /// <c>src/{app}.{Module}/…</c> and <c>src/{app}.Contracts/{Module}/…</c> give the module; the app's other projects
        /// (<c>Contracts</c>, <c>Web</c>, <c>Widgets*</c>, …) and everything else give null.
        /// </summary>
        public static string? ModuleOf(string path, string solutionDirectory, string appName)
        {
            string relative;
            try
            {
                var root = Path.GetFullPath(solutionDirectory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                relative = full.Substring(root.Length);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                return null;
            }

            var parts = relative.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var prefix = appName + ".";
            if (parts.Length < 2 || !parts[0].Equals("src", StringComparison.OrdinalIgnoreCase) || !parts[1].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var project = parts[1].Substring(prefix.Length);
            if (project.Equals("Contracts", StringComparison.OrdinalIgnoreCase))
            {
                // a folder of Contracts (not a file in it, not the texts)
                return parts.Length >= 3 && !Path.HasExtension(parts[2]) && !parts[2].Equals("Localization", StringComparison.OrdinalIgnoreCase) ? parts[2] : null;
            }

            if (Array.Exists(Libraries, l => l.Equals(project, StringComparison.OrdinalIgnoreCase))
                || project.StartsWith("Widgets", StringComparison.OrdinalIgnoreCase) || project.Contains(".") || project.Length == 0)
            {
                return null;
            }

            return project;
        }
    }
}
