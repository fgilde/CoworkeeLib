using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.Cli;

/// <summary>Finds the Visual Studio and Rider installs and which Coworkee extension version each one has.</summary>
public static partial class IdeDetection
{
    public const string VsixIdentity = "Coworkee.VisualStudio";

    /// <summary>The folder the plugin zip unpacks to inside Rider's plugins folder.</summary>
    public const string PluginFolder = "coworkee-ide";

    /// <summary>The oldest Visual Studio the VSIX installs into (InstallationTarget of source.extension.vsixmanifest).</summary>
    public static readonly Version MinimumVisualStudio = new(17, 14);

    /// <summary>The installs of <c>vswhere -all -prerelease -format json</c>, with the extension version of each instance.</summary>
    public static IReadOnlyList<IdeInstall> VisualStudio(string vswhereJson, string localAppData)
    {
        var installs = new List<IdeInstall>();
        using var document = JsonDocument.Parse(vswhereJson);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return installs;
        }

        foreach (var vs in document.RootElement.EnumerateArray())
        {
            if (Text(vs, "instanceId") is not { } id || Text(vs, "installationPath") is not { } path)
            {
                continue;
            }

            var version = Text(vs, "installationVersion") ?? string.Empty;
            // the extension needs 17.14 (its SDK and System.Text.Json); VS 2019 and older 2022 builds get no card
            if (!System.Version.TryParse(version, out var number) || number < MinimumVisualStudio)
            {
                continue;
            }

            var major = version.Split('.')[0];
            var userExtensions = Path.Combine(localAppData, "Microsoft", "VisualStudio", $"{major}.0_{id}", "Extensions");
            var edition = Text(vs, "productId")?.Split('.')[^1] ?? string.Empty;
            // displayName ("Visual Studio Enterprise 2026"): catalog.productLineVersion says 18 for 2026
            var name = Text(vs, "displayName") ?? "Visual Studio";
            installs.Add(new IdeInstall(IdeKind.VisualStudio, id, name, edition, version, path, Path.Combine(path, "Common7", "IDE", "devenv.exe"), userExtensions,
                InstalledVsix(userExtensions) ?? InstalledVsix(Path.Combine(path, "Common7", "IDE", "Extensions"))));
        }

        return installs;
    }

    /// <summary>One install per <c>Rider2024.3</c> folder of the config roots that an installed Rider uses, with the plugin version of its jar.</summary>
    public static IReadOnlyList<IdeInstall> Rider(IdeFolders folders)
    {
        var installed = folders.RiderInstalls();
        var installs = new List<IdeInstall>();
        foreach (var root in folders.RiderConfigRoots.Where(Directory.Exists))
        {
            foreach (var config in Directory.GetDirectories(root, "Rider*").Order(StringComparer.OrdinalIgnoreCase))
            {
                var folderName = Path.GetFileName(config);
                if (RiderFolder().Match(folderName) is not { Success: true } match || !installed.TryGetValue(folderName, out var installPath))
                {
                    continue;
                }

                var plugins = folders.RiderPlugins(folderName);
                var jar = Path.Combine(plugins, PluginFolder, "lib");
                var plugin = Directory.Exists(jar) ? Directory.GetFiles(jar, $"{PluginFolder}-*.jar").Select(PluginVersion).FirstOrDefault(v => v is not null) : null;
                installs.Add(new IdeInstall(IdeKind.Rider, folderName, $"Rider {match.Groups[1].Value}", string.Empty, match.Groups[1].Value, installPath, null, plugins, plugin));
            }
        }

        return installs;
    }

    /// <summary>The version of an <c>extension.vsixmanifest</c> when it is the Coworkee extension's.</summary>
    public static string? VsixVersion(string manifestXml, string identity = VsixIdentity)
    {
        var match = VsixIdentityRegex().Match(manifestXml);
        return match.Success && match.Groups["id"].Value == identity ? match.Groups["version"].Value : null;
    }

    /// <summary>The <c>&lt;version&gt;</c> of <c>META-INF/plugin.xml</c> inside the plugin's jar; null for anything else.</summary>
    public static string? PluginVersion(string jarPath)
    {
        try
        {
            using var jar = ZipFile.OpenRead(jarPath);
            if (jar.GetEntry("META-INF/plugin.xml") is not { } entry)
            {
                return null;
            }

            using var reader = new StreamReader(entry.Open());
            var match = PluginVersionRegex().Match(reader.ReadToEnd());
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Every IDE of this machine; a missing vswhere or a failing run finds no Visual Studio, never throws.</summary>
    public static async Task<IReadOnlyList<IdeInstall>> FindAsync(ProcessRunner runner, IdeFolders folders, CancellationToken cancellationToken)
    {
        var installs = new List<IdeInstall>();
        if (folders.Vswhere is { } vswhere)
        {
            var output = new System.Text.StringBuilder();
            try
            {
                var start = new ProcessStartInfo(vswhere) { ArgumentList = { "-all", "-prerelease", "-format", "json", "-utf8" } };
                if (await runner(start, (line, error) =>
                    {
                        if (!error)
                        {
                            output.AppendLine(line);
                        }
                    }, cancellationToken) == 0)
                {
                    installs.AddRange(VisualStudio(output.ToString(), folders.LocalAppData));
                }
            }
            catch (Exception exception) when (exception is Win32Exception or JsonException or IOException)
            {
            }
        }

        try
        {
            installs.AddRange(Rider(folders));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return installs;
    }

    private static string? InstalledVsix(string extensions)
    {
        if (!Directory.Exists(extensions))
        {
            return null;
        }

        // per-user and machine-wide VSIX installs sit one folder deep
        foreach (var folder in Directory.EnumerateDirectories(extensions))
        {
            var manifest = Path.Combine(folder, "extension.vsixmanifest");
            if (File.Exists(manifest) && VsixVersion(File.ReadAllText(manifest)) is { } version)
            {
                return version;
            }
        }

        return null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex(@"^Rider(\d{4}\.\d+)$")]
    private static partial Regex RiderFolder();

    [GeneratedRegex("""<Identity\b(?=[^>]*\bId="(?<id>[^"]+)")(?=[^>]*\bVersion="(?<version>[^"]+)")""")]
    private static partial Regex VsixIdentityRegex();

    [GeneratedRegex(@"<version>([^<]+)</version>")]
    private static partial Regex PluginVersionRegex();
}
