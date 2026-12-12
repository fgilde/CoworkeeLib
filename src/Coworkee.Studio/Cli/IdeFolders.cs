namespace Coworkee.Studio.Cli;

/// <summary>Where the IDEs live on this machine; tests pass fake folders.</summary>
public sealed record IdeFolders(string LocalAppData, string AppData, string Home, string? Vswhere, IReadOnlyList<string> RiderLauncherCandidates)
{
    public static IdeFolders ForCurrentOs()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (OperatingSystem.IsWindows())
        {
            var vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
            return new IdeFolders(local, roaming, home, File.Exists(vswhere) ? vswhere : null,
            [
                Path.Combine(local, "JetBrains", "Toolbox", "scripts", "rider.cmd"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "JetBrains", "JetBrains Rider *", "bin", "rider64.exe"),
            ]);
        }

        return OperatingSystem.IsMacOS()
            ? new IdeFolders(local, roaming, home, null,
                [Path.Combine(home, "Library", "Application Support", "JetBrains", "Toolbox", "scripts", "rider"), "/Applications/Rider.app/Contents/MacOS/rider"])
            : new IdeFolders(local, roaming, home, null, [Path.Combine(home, ".local", "share", "JetBrains", "Toolbox", "scripts", "rider"), "/opt/*rider*/bin/rider.sh"]);
    }

    /// <summary>The folders with one <c>Rider2024.3</c>-like folder per installed Rider version.</summary>
    public IReadOnlyList<string> RiderConfigRoots => OperatingSystem.IsWindows()
        ? [Path.Combine(AppData, "JetBrains")]
        : OperatingSystem.IsMacOS()
            ? [Path.Combine(Home, "Library", "Application Support", "JetBrains")]
            : [Path.Combine(Home, ".config", "JetBrains")];

    /// <summary>The plugins folder of a Rider version (<c>Rider2024.3</c>); Linux keeps them apart from the config.</summary>
    public string RiderPlugins(string configFolderName) => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? Path.Combine(RiderConfigRoots[0], configFolderName, "plugins")
        : Path.Combine(Home, ".local", "share", "JetBrains", configFolderName);

    /// <summary>The first launcher that exists; a <c>*</c> in a folder name matches any folder (the newest name wins).</summary>
    public string? RiderLauncher() => RiderLauncherCandidates.Select(Expand).FirstOrDefault(p => p is not null);

    private static string? Expand(string pattern)
    {
        var parts = pattern.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var star = Array.FindIndex(parts, p => p.Contains('*'));
        if (star < 0)
        {
            return File.Exists(pattern) ? pattern : null;
        }

        var parent = string.Join(Path.DirectorySeparatorChar, parts[..star]);
        if (parent.Length == 0)
        {
            parent = Path.DirectorySeparatorChar.ToString();
        }

        if (!Directory.Exists(parent))
        {
            return null;
        }

        return Directory.GetDirectories(parent, parts[star]).OrderDescending(StringComparer.OrdinalIgnoreCase)
            .Select(folder => Path.Combine([folder, .. parts[(star + 1)..]]))
            .FirstOrDefault(File.Exists);
    }
}
