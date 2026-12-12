using System;
using System.Text.RegularExpressions;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>What the shell found before it starts the host.</summary>
    public enum CliState
    {
        Missing,
        TooOld,
        Ok,
        NoSdk,
    }

    /// <summary>Is the Coworkee CLI there and new enough for <c>coworkee ide</c>; how to install or update it.</summary>
    public static class CliCheck
    {
        /// <summary>The first CLI with <c>coworkee ide</c> (the Rider plugin has the same constant).</summary>
        public const string MinimumVersion = "0.1.57";

        public const string SdkDownload = "https://dotnet.microsoft.com/download";

        // 0.1.57, 0.1.57-preview.1; CLIs before 0.1.57 print the build metadata too (0.1.56+04d191b2)
        private static readonly Regex VersionLine = new Regex(@"^(\d+)\.(\d+)\.(\d+)(-[\w.]+)?(\+[\w.]+)?$");

        /// <summary>The version of the last line of <c>coworkee --version</c> that is one; prerelease and build suffix ignored.</summary>
        public static Version? ParseVersion(string output)
        {
            Version? version = null;
            foreach (var line in (output ?? string.Empty).Split('\n'))
            {
                var match = VersionLine.Match(line.Trim());
                if (match.Success)
                {
                    version = new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value));
                }
            }

            return version;
        }

        /// <param name="dotnetFound">Whether <c>dotnet --version</c> ran.</param>
        /// <param name="exitCode">The exit code of <c>coworkee --version</c>, null when it could not start.</param>
        /// <param name="output">Its output.</param>
        public static CliState Evaluate(bool dotnetFound, int? exitCode, string output)
        {
            if (!dotnetFound)
            {
                return CliState.NoSdk;
            }

            if (exitCode != 0 || !(ParseVersion(output) is Version version))
            {
                return CliState.Missing;
            }

            return version < Version.Parse(MinimumVersion) ? CliState.TooOld : CliState.Ok;
        }

        /// <summary>Whether <paramref name="latest"/> is a newer version than <paramref name="current"/> (as printed, suffixes ignored).</summary>
        public static bool IsNewer(string? latest, string? current)
        {
            if (!(ParseVersion(latest ?? string.Empty) is Version newest))
            {
                return false;
            }

            return !(ParseVersion(current ?? string.Empty) is Version installed) || newest > installed;
        }

        /// <summary>The <c>dotnet</c> arguments that fix the state; empty when there is nothing to run.</summary>
        public static string[] DotnetArgs(CliState state) => state switch
        {
            CliState.Missing => new[] { "tool", "install", "-g", "coworkee.cli" },
            CliState.TooOld => new[] { "tool", "update", "-g", "coworkee.cli" },
            _ => new string[0],
        };
    }
}
