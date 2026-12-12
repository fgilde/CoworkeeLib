using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>How the shell starts <c>coworkee ide</c>.</summary>
    public static class HostCommand
    {
        /// <summary>The environment variable that points at a CLI of its own (development, tests).</summary>
        public const string Variable = "COWORKEE_CLI";

        /// <summary>
        /// The CLI: <see cref="Variable"/> when that file exists, <c>coworkee(.exe)</c> in <c>PATH</c>, the global tools folder
        /// <c>~/.dotnet/tools</c> (an IDE started before the CLI was installed has an old <c>PATH</c>), else <c>coworkee</c>.
        /// </summary>
        public static string Resolve(string? environmentValue, string? pathVariable, string home, bool windows)
        {
            if (!string.IsNullOrEmpty(environmentValue) && File.Exists(environmentValue))
            {
                return environmentValue!;
            }

            var name = windows ? "coworkee.exe" : "coworkee";
            foreach (var folder in (pathVariable ?? string.Empty).Split(new[] { windows ? ';' : ':' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate;
                try
                {
                    candidate = Path.Combine(folder.Trim().Trim('"'), name);
                }
                catch (ArgumentException)
                {
                    continue;
                }

                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            var tools = Path.Combine(home, ".dotnet", "tools", name);
            return File.Exists(tools) ? tools : "coworkee";
        }

        public static IReadOnlyList<string> Args(string solutionDirectory, int parentPid, ThemeInfo theme, string language) => new[]
        {
            "ide", "--solution", solutionDirectory, "--parent", parentPid.ToString(CultureInfo.InvariantCulture),
            "--theme", theme.Dark ? "dark" : "light", "--accent", theme.Accent, "--background", theme.Background, "--foreground", theme.Foreground,
            "--font", theme.Font, "--font-size", theme.FontSize.ToString(CultureInfo.InvariantCulture), "--lang", language,
        };
    }
}
