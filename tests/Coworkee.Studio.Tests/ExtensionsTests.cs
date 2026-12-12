using System.ComponentModel;
using System.IO.Compression;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.Tests;

public sealed class ExtensionsTests
{
    private const string Vswhere = """
        [
          { "instanceId": "abc", "installationPath": "C:\\VS\\2022\\Community", "installationVersion": "17.14.36301.6", "displayName": "Visual Studio Community 2022",
            "productId": "Microsoft.VisualStudio.Product.Community", "catalog": { "productLineVersion": "2022" } },
          { "instanceId": "def", "installationPath": "C:\\VS\\18\\Enterprise", "installationVersion": "18.0.11205.157", "displayName": "Visual Studio Enterprise 2026",
            "productId": "Microsoft.VisualStudio.Product.Enterprise", "isPrerelease": true, "catalog": { "productLineVersion": "18" } }
        ]
        """;

    internal static string Manifest(string id, string version) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011">
          <Metadata>
            <Identity Id="{id}" Version="{version}" Language="en-US" Publisher="fgilde" />
            <DisplayName>Coworkee</DisplayName>
          </Metadata>
        </PackageManifest>
        """;

    /// <summary>A plugin jar as Rider unpacks it: plugins/coworkee-ide/lib/coworkee-ide-{version}.jar with META-INF/plugin.xml.</summary>
    internal static string Jar(string plugins, string version)
    {
        var jar = Path.Combine(plugins, "coworkee-ide", "lib", $"coworkee-ide-{version}.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(jar)!);
        using var zip = ZipFile.Open(jar, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("META-INF/plugin.xml").Open());
        writer.Write($"<idea-plugin><id>de.coworkee.ide</id><name>Coworkee</name><version>{version}</version></idea-plugin>");
        return jar;
    }

    internal static IdeFolders Folders(TempFolder folder, string? vswhere = null) =>
        new(folder.File("local"), folder.File("roaming"), folder.File("home"), vswhere, [folder.File("toolbox/rider.cmd")]);

    [Fact]
    public void Visual_Studio_installs_come_from_vswhere_with_the_installed_extension_version()
    {
        using var folder = new TempFolder();
        var extension = Path.Combine(folder.Path, "Microsoft", "VisualStudio", "17.0_abc", "Extensions", "x1y2");
        Directory.CreateDirectory(extension);
        File.WriteAllText(Path.Combine(extension, "extension.vsixmanifest"), Manifest("Coworkee.VisualStudio", "0.2.0"));

        var installs = IdeDetection.VisualStudio(Vswhere, folder.Path);

        installs.Count.ShouldBe(2);
        installs[0].ShouldBe(new IdeInstall(IdeKind.VisualStudio, "abc", "Visual Studio Community 2022", "Community", "17.14.36301.6", "C:\\VS\\2022\\Community",
            Path.Combine("C:\\VS\\2022\\Community", "Common7", "IDE", "devenv.exe"), Path.Combine(folder.Path, "Microsoft", "VisualStudio", "17.0_abc", "Extensions"), "0.2.0"));
        installs[1].Name.ShouldBe("Visual Studio Enterprise 2026");
        installs[1].Edition.ShouldBe("Enterprise");
        installs[1].InstalledVersion.ShouldBeNull();
    }

    [Fact]
    public void Rider_installs_come_from_the_config_folders_with_the_plugin_version_from_its_jar()
    {
        using var folder = new TempFolder();
        var folders = Folders(folder);
        var root = folders.RiderConfigRoots[0];
        Directory.CreateDirectory(Path.Combine(root, "Rider2024.3"));
        Directory.CreateDirectory(Path.Combine(root, "Rider2025.1"));
        Directory.CreateDirectory(Path.Combine(root, "Rider"));
        Directory.CreateDirectory(Path.Combine(root, "IntelliJIdea2025.1"));
        Jar(folders.RiderPlugins("Rider2024.3"), "0.2.0");
        Directory.CreateDirectory(Path.GetDirectoryName(folder.File("toolbox/rider.cmd"))!);
        File.WriteAllText(folder.File("toolbox/rider.cmd"), "");

        var installs = IdeDetection.Rider(folders);

        installs.Select(i => (i.Name, i.Version, i.InstalledVersion)).ShouldBe([("Rider 2024.3", "2024.3", "0.2.0"), ("Rider 2025.1", "2025.1", (string?)null)]);
        installs[0].ExtensionsFolder.ShouldBe(folders.RiderPlugins("Rider2024.3"));
        installs[0].Launcher.ShouldBe(folder.File("toolbox/rider.cmd"));
    }

    [Fact]
    public void Other_vsix_manifests_are_ignored()
    {
        IdeDetection.VsixVersion(Manifest("CheckoutAndBuild.VisualStudio", "3.0.0")).ShouldBeNull();
        IdeDetection.VsixVersion(Manifest("Coworkee.VisualStudio", "0.3.1")).ShouldBe("0.3.1");
        IdeDetection.VsixVersion("<PackageManifest />").ShouldBeNull();
    }

    [Fact]
    public void A_jar_without_a_plugin_xml_has_no_version()
    {
        using var folder = new TempFolder();
        var jar = folder.File("other.jar");
        using (var zip = ZipFile.Open(jar, ZipArchiveMode.Create))
        {
            zip.CreateEntry("a.txt");
        }

        IdeDetection.PluginVersion(jar).ShouldBeNull();
        IdeDetection.PluginVersion(folder.File("missing.jar")).ShouldBeNull();
    }

    [Fact]
    public void Launcher_patterns_take_the_newest_matching_folder()
    {
        using var folder = new TempFolder();
        foreach (var version in new[] { "2024.3", "2025.1" })
        {
            Directory.CreateDirectory(folder.File($"JetBrains/JetBrains Rider {version}/bin"));
            File.WriteAllText(folder.File($"JetBrains/JetBrains Rider {version}/bin/rider64.exe"), "");
        }

        var folders = new IdeFolders("", "", "", null, [folder.File("missing.cmd"), Path.Combine(folder.Path, "JetBrains", "JetBrains Rider *", "bin", "rider64.exe")]);

        folders.RiderLauncher().ShouldBe(Path.Combine(folder.Path, "JetBrains", "JetBrains Rider 2025.1", "bin", "rider64.exe"));
    }

    internal const string Releases = """
        [
          { "tag_name": "v0.1.57", "prerelease": false, "assets": [] },
          { "tag_name": "ide-v0.1.0", "prerelease": true, "assets": [
              { "name": "Coworkee.VisualStudio-0.1.0.vsix", "browser_download_url": "https://x/ide-v0.1.0/Coworkee.VisualStudio-0.1.0.vsix" },
              { "name": "coworkee-ide-0.1.0.zip", "browser_download_url": "https://x/ide-v0.1.0/coworkee-ide-0.1.0.zip" } ] },
          { "tag_name": "ide-v0.2.0", "prerelease": false, "assets": [
              { "name": "Coworkee.VisualStudio-0.2.0.vsix", "browser_download_url": "https://x/ide-v0.2.0/Coworkee.VisualStudio-0.2.0.vsix" },
              { "name": "coworkee-ide-0.2.0.zip", "browser_download_url": "https://x/ide-v0.2.0/coworkee-ide-0.2.0.zip" } ] },
          { "tag_name": "ide-v0.10.0", "prerelease": false, "assets": [
              { "name": "Coworkee.VisualStudio-0.10.0.vsix", "browser_download_url": "https://x/ide-v0.10.0/Coworkee.VisualStudio-0.10.0.vsix" },
              { "name": "coworkee-ide-0.10.0.zip", "browser_download_url": "https://x/ide-v0.10.0/coworkee-ide-0.10.0.zip" } ] },
          { "tag_name": "ide-v0.11.0", "prerelease": false, "assets": [
              { "name": "Coworkee.VisualStudio-0.11.0.vsix", "browser_download_url": "https://x/ide-v0.11.0/Coworkee.VisualStudio-0.11.0.vsix" } ] }
        ]
        """;

    [Fact]
    public void The_latest_version_is_the_newest_ide_release_without_prereleases()
    {
        IdeReleases.Parse(Releases).ShouldBe(new IdeRelease("0.10.0", "https://x/ide-v0.10.0/Coworkee.VisualStudio-0.10.0.vsix", "https://x/ide-v0.10.0/coworkee-ide-0.10.0.zip"));
        IdeReleases.Parse("""[{ "tag_name": "ide-v0.1.0", "prerelease": true, "assets": [{ "name": "Coworkee.VisualStudio-0.1.0.vsix", "browser_download_url": "v" }, { "name": "coworkee-ide-0.1.0.zip", "browser_download_url": "z" }] }]""")
            .ShouldBeNull();
        IdeReleases.Parse("""[{ "tag_name": "ide-v0.1.0", "prerelease": true, "assets": [{ "name": "Coworkee.VisualStudio-0.1.0.vsix", "browser_download_url": "v" }, { "name": "coworkee-ide-0.1.0.zip", "browser_download_url": "z" }] }]""", includePrereleases: true)
            .ShouldBe(new IdeRelease("0.1.0", "v", "z"));
        IdeReleases.Parse("{}").ShouldBeNull();
    }

    [Fact]
    public async Task Detection_without_vswhere_or_network_finds_nothing_and_does_not_throw()
    {
        using var folder = new TempFolder();
        ProcessRunner missing = (_, _, _) => throw new Win32Exception(2, "not found");

        (await IdeDetection.FindAsync(missing, Folders(folder, vswhere: folder.File("vswhere.exe")), TestContext.Current.CancellationToken)).ShouldBeEmpty();

        using var offline = new HttpClient(new Offline());
        (await IdeReleases.LatestAsync(offline, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }
}
