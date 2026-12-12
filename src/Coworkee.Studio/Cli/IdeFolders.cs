using System.Text.Json;

namespace Coworkee.Studio.Cli;

/// <summary>Where the IDEs live on this machine; tests pass fake folders.</summary>
/// <param name="RiderProductInfos">Paths of Rider's <c>product-info.json</c> (Toolbox and standalone installs); a <c>*</c> in a folder name matches any folder.</param>
public sealed record IdeFolders(string LocalAppData, string AppData, string Home, string? Vswhere, IReadOnlyList<string> RiderProductInfos)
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
                Path.Combine(local, "Programs", "*Rider*", "product-info.json"),
                Path.Combine(local, "JetBrains", "Toolbox", "apps", "Rider", "*", "*", "product-info.json"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "JetBrains", "*Rider*", "product-info.json"),
            ]);
        }

        return OperatingSystem.IsMacOS()
            ? new IdeFolders(local, roaming, home, null,
                ["/Applications/Rider*.app/Contents/Resources/product-info.json", Path.Combine(home, "Applications", "Rider*.app", "Contents", "Resources", "product-info.json")])
            : new IdeFolders(local, roaming, home, null,
                [Path.Combine(home, ".local", "share", "JetBrains", "Toolbox", "apps", "*rider*", "product-info.json"), "/opt/*rider*/product-info.json", "/snap/rider/current/product-info.json"]);
    }

    /// <summary>The folders with one <c>Rider2024.3</c>-like folder per Rider version that ever ran.</summary>
    public IReadOnlyList<string> RiderConfigRoots => OperatingSystem.IsWindows()
        ? [Path.Combine(AppData, "JetBrains")]
        : OperatingSystem.IsMacOS()
            ? [Path.Combine(Home, "Library", "Application Support", "JetBrains")]
            : [Path.Combine(Home, ".config", "JetBrains")];

    /// <summary>The plugins folder of a Rider version (<c>Rider2024.3</c>); Linux keeps them apart from the config.</summary>
    public string RiderPlugins(string configFolderName) => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? Path.Combine(RiderConfigRoots[0], configFolderName, "plugins")
        : Path.Combine(Home, ".local", "share", "JetBrains", configFolderName);

    /// <summary>
    /// The installed Riders: config folder name (<c>dataDirectoryName</c> of product-info.json, <c>Rider2026.3</c>) to install folder.
    /// Config folders of uninstalled versions stay on disk; only these have a Rider that loads the plugin.
    /// </summary>
    public IReadOnlyDictionary<string, string> RiderInstalls()
    {
        var installs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in RiderProductInfos.SelectMany(Expand))
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(file));
                if (json.RootElement.TryGetProperty("productCode", out var code) && code.GetString() == "RD"
                    && json.RootElement.TryGetProperty("dataDirectoryName", out var data) && data.GetString() is { Length: > 0 } name)
                {
                    installs.TryAdd(name, Path.GetDirectoryName(file)!);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
            }
        }

        return installs;
    }

    /// <summary>Every existing file of the pattern; each <c>*</c> matches the folder names of its level.</summary>
    public static IEnumerable<string> Expand(string pattern)
    {
        var parts = pattern.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var star = Array.FindIndex(parts, p => p.Contains('*'));
        if (star < 0)
        {
            return File.Exists(pattern) ? [pattern] : [];
        }

        var parent = string.Join(Path.DirectorySeparatorChar, parts[..star]);
        if (parent.Length == 0)
        {
            parent = Path.DirectorySeparatorChar.ToString();
        }

        return Directory.Exists(parent)
            ? Directory.GetDirectories(parent, parts[star]).Order(StringComparer.OrdinalIgnoreCase).SelectMany(folder => Expand(Path.Combine([folder, .. parts[(star + 1)..]])))
            : [];
    }
}
