using System.IO;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>Tells a Coworkee solution from any other: the extension stays silent in the others.</summary>
    public static class CoworkeeSolution
    {
        /// <summary>
        /// True when <c>.coworkee/app.json</c> is in the folder, or the nearest <c>Directory.Packages.props</c> at or above it has
        /// <c>&lt;CoworkeeVersion&gt;</c> or <c>Coworkee.*</c> packages.
        /// </summary>
        public static bool IsCoworkee(string solutionDirectory)
        {
            if (string.IsNullOrEmpty(solutionDirectory) || !Directory.Exists(solutionDirectory))
            {
                return false;
            }

            if (File.Exists(Path.Combine(solutionDirectory, ".coworkee", "app.json")))
            {
                return true;
            }

            for (var folder = new DirectoryInfo(solutionDirectory); folder != null; folder = folder.Parent)
            {
                var props = Path.Combine(folder.FullName, "Directory.Packages.props");
                if (File.Exists(props))
                {
                    var text = File.ReadAllText(props);
                    return text.Contains("<CoworkeeVersion>") || text.Contains("Include=\"Coworkee.");
                }
            }

            return false;
        }
    }
}
