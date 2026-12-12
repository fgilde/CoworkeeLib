using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Model;
using Coworkee.Studio.ViewModels;
using Coworkee.Studio.Views;

namespace Coworkee.Studio.Tests;

public sealed class ExtensionsTests
{
    private const string Vswhere = """
        [
          { "instanceId": "abc", "installationPath": "C:\\VS\\2022\\Community", "installationVersion": "17.14.36301.6", "displayName": "Visual Studio Community 2022",
            "productId": "Microsoft.VisualStudio.Product.Community", "catalog": { "productLineVersion": "2022" } },
          { "instanceId": "vs2019", "installationPath": "C:\\VS\\2019\\Community", "installationVersion": "16.11.5", "displayName": "Visual Studio Community 2019",
            "productId": "Microsoft.VisualStudio.Product.Community" },
          { "instanceId": "old2022", "installationPath": "C:\\VS\\2022\\Pro", "installationVersion": "17.8.3", "displayName": "Visual Studio Professional 2022",
            "productId": "Microsoft.VisualStudio.Product.Professional" },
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
        new(folder.File("local"), folder.File("roaming"), folder.File("home"), vswhere, [Path.Combine(folder.Path, "programs", "*Rider*", "product-info.json")]);

    /// <summary>An installed Rider as Toolbox puts it: programs/Rider x/product-info.json naming its config folder.</summary>
    internal static string RiderInstall(TempFolder folder, string dataDirectory, string productCode = "RD")
    {
        var install = Path.Combine(folder.Path, "programs", $"{(productCode == "RD" ? "Rider" : "IntelliJ IDEA")} {dataDirectory}");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "product-info.json"), $$"""{ "name": "x", "version": "1", "productCode": "{{productCode}}", "dataDirectoryName": "{{dataDirectory}}" }""");
        return install;
    }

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
        // left behind by an uninstalled Rider: no card
        Directory.CreateDirectory(Path.Combine(root, "Rider2023.3"));
        Jar(folders.RiderPlugins("Rider2024.3"), "0.2.0");
        var install = RiderInstall(folder, "Rider2024.3");
        RiderInstall(folder, "Rider2025.1");
        RiderInstall(folder, "IntelliJIdea2025.1", productCode: "IU");

        var installs = IdeDetection.Rider(folders);

        installs.Select(i => (i.Name, i.Version, i.InstalledVersion)).ShouldBe([("Rider 2024.3", "2024.3", "0.2.0"), ("Rider 2025.1", "2025.1", (string?)null)]);
        installs[0].ExtensionsFolder.ShouldBe(folders.RiderPlugins("Rider2024.3"));
        installs[0].InstallPath.ShouldBe(install);
        installs[0].Launcher.ShouldBeNull();
    }

    [Fact]
    public void A_failing_plugin_swap_keeps_the_old_plugin()
    {
        using var folder = new TempFolder();
        var plugins = folder.File("plugins");
        Jar(plugins, "0.1.0");
        var staging = folder.File("staging");
        Jar(staging, "0.2.0");
        ZipFile.CreateFromDirectory(staging, folder.File("new.zip"));

        Should.Throw<IOException>(() => IdeInstaller.UnzipPlugin(folder.File("new.zip"), plugins, (_, _) => throw new IOException("locked")));

        File.Exists(Path.Combine(plugins, "coworkee-ide", "lib", "coworkee-ide-0.1.0.jar")).ShouldBeTrue();
        Directory.GetDirectories(plugins).ShouldBe([Path.Combine(plugins, "coworkee-ide")]);
    }

    [Fact]
    public void Downloads_are_checked_against_the_digest_of_the_release()
    {
        using var folder = new TempFolder();
        var file = folder.File("a.zip");
        File.WriteAllText(file, "abc");
        const string Sha = "sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

        IdeReleases.Verify(file, Sha);
        IdeReleases.Verify(file, null);
        Should.Throw<InvalidDataException>(() => IdeReleases.Verify(file, "sha256:" + new string('0', 64)));
        IdeReleases.Parse("""[{ "tag_name": "ide-v0.2.0", "assets": [{ "name": "Coworkee.VisualStudio-0.2.0.vsix", "browser_download_url": "v", "digest": "sha256:aa" }, { "name": "coworkee-ide-0.2.0.zip", "browser_download_url": "z" }] }]""")
            .ShouldBe(new IdeRelease("0.2.0", "v", "z", "sha256:aa", null));
    }

    [Fact]
    public async Task A_download_that_does_not_match_its_digest_is_not_installed()
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder);
        await machine.Page.RefreshAsync();
        machine.Page.Show(machine.Page.Cards.Select(c => c.Install).ToList(), new IdeRelease("0.2.0", "https://x/v.vsix", "https://x/z.zip", "sha256:" + new string('0', 64)));

        await machine.Card("abc").ActionCommand.ExecuteAsync(null);

        machine.Started.ShouldBeEmpty();
        machine.Card("abc").Message.ShouldStartWith("The extension could not be installed:");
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
    public void Patterns_match_every_folder_of_each_star()
    {
        using var folder = new TempFolder();
        foreach (var path in new[] { "apps/Rider/ch-0/243.1/product-info.json", "apps/Rider/ch-1/251.2/product-info.json", "apps/Rider/ch-1/251.3/other.json" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(folder.File(path))!);
            File.WriteAllText(folder.File(path), "{}");
        }

        IdeFolders.Expand(Path.Combine(folder.Path, "apps", "Rider", "*", "*", "product-info.json")).ShouldBe(
        [
            Path.Combine(folder.Path, "apps", "Rider", "ch-0", "243.1", "product-info.json"),
            Path.Combine(folder.Path, "apps", "Rider", "ch-1", "251.2", "product-info.json"),
        ]);
        IdeFolders.Expand(Path.Combine(folder.Path, "missing", "*", "product-info.json")).ShouldBeEmpty();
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

    private const string Release020 = """
        [{ "tag_name": "ide-v0.2.0", "prerelease": false, "assets": [
            { "name": "Coworkee.VisualStudio-0.2.0.vsix", "browser_download_url": "https://x/Coworkee.VisualStudio-0.2.0.vsix" },
            { "name": "coworkee-ide-0.2.0.zip", "browser_download_url": "https://x/coworkee-ide-0.2.0.zip" } ] }]
        """;

    /// <summary>GitHub answers with the 0.2.0 release; JetBrains does not list the plugin.</summary>
    private sealed class Web : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.Host == "api.github.com"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Release020) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    /// <summary>The page on fake folders: vswhere answers with <see cref="Vswhere"/>, every other program is recorded and succeeds.</summary>
    private sealed class Machine : IDisposable
    {
        private readonly HttpClient _http = new(new Web());

        public Machine(TempFolder folder)
        {
            Folders = Folders(folder, vswhere: folder.File("vswhere.exe"));
            Main = Studio.Create(folder);
            Page = new ExtensionsViewModel(Main, Run, _http, Folders, install => Running, Download)
            {
                DownloadFolder = folder.File("downloads"),
                PollInterval = TimeSpan.FromMilliseconds(10),
            };
        }

        public IdeFolders Folders { get; }

        public MainViewModel Main { get; }

        public ExtensionsViewModel Page { get; }

        public List<ProcessStartInfo> Started { get; } = [];

        public bool Running { get; set; }

        public ExtensionCardViewModel Card(string id) => Page.Cards.Single(c => c.Install.Id == id);

        public void Dispose() => _http.Dispose();

        private Task<int> Run(ProcessStartInfo start, Action<string, bool> output, CancellationToken cancellationToken)
        {
            if (start.FileName.EndsWith("vswhere.exe", StringComparison.Ordinal))
            {
                output(Vswhere, false);
                return Task.FromResult(0);
            }

            Started.Add(start);
            return Task.FromResult(0);
        }

        // the vsix is any file; the zip holds coworkee-ide/lib/coworkee-ide-<version>.jar like the one of buildPlugin
        private static Task Download(string url, string path, CancellationToken cancellationToken)
        {
            if (path.EndsWith(".zip", StringComparison.Ordinal))
            {
                var staging = Path.Combine(Path.GetDirectoryName(path)!, "staging");
                Jar(staging, "0.2.0");
                ZipFile.CreateFromDirectory(staging, path);
            }
            else
            {
                File.WriteAllText(path, "vsix");
            }

            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Install_runs_the_vsix_installer_for_the_instance_quietly()
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder);
        await machine.Page.RefreshAsync();

        await machine.Card("abc").ActionCommand.ExecuteAsync(null);

        var installer = machine.Started.ShouldHaveSingleItem();
        installer.FileName.ShouldBe(Path.Combine("C:\\VS\\2022\\Community", "Common7", "IDE", "VSIXInstaller.exe"));
        installer.ArgumentList.ShouldBe(["/q", "/instanceIds:abc", Path.Combine(folder.File("downloads"), "0.2.0", "Coworkee.VisualStudio-0.2.0.vsix")]);
        File.Exists(installer.ArgumentList[2]).ShouldBeTrue();
        machine.Card("abc").Install.InstalledVersion.ShouldBe("0.2.0");
        machine.Card("abc").StateText.ShouldBe("Up to date");
    }

    [Fact]
    public async Task A_running_visual_studio_blocks_the_install_and_the_card_says_so()
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder) { Running = true };
        await machine.Page.RefreshAsync();
        var card = machine.Card("abc");

        await card.ActionCommand.ExecuteAsync(null);

        card.BlockedText.ShouldBe("Close Visual Studio first");
        machine.Started.ShouldBeEmpty();

        var wait = card.WaitCommand.ExecuteAsync(null);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        machine.Started.ShouldBeEmpty();
        machine.Running = false;
        await wait;

        machine.Started.ShouldHaveSingleItem().FileName.ShouldEndWith("VSIXInstaller.exe");
        card.IsBlocked.ShouldBeFalse();
    }

    [Fact]
    public async Task Rider_gets_the_release_zip_unpacked_into_the_plugins_folder_of_its_own_version()
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder);
        Directory.CreateDirectory(Path.Combine(machine.Folders.RiderConfigRoots[0], "Rider2025.1"));
        Directory.CreateDirectory(Path.Combine(machine.Folders.RiderConfigRoots[0], "Rider2025.2"));
        RiderInstall(folder, "Rider2025.1");
        RiderInstall(folder, "Rider2025.2");
        var plugins = machine.Folders.RiderPlugins("Rider2025.1");
        Jar(plugins, "0.1.0");
        await machine.Page.RefreshAsync();
        var card = machine.Card("Rider2025.1");
        card.StateText.ShouldBe("Update to 0.2.0");

        await card.ActionCommand.ExecuteAsync(null);

        machine.Started.ShouldBeEmpty();
        File.Exists(Path.Combine(plugins, "coworkee-ide", "lib", "coworkee-ide-0.2.0.jar")).ShouldBeTrue();
        File.Exists(Path.Combine(plugins, "coworkee-ide", "lib", "coworkee-ide-0.1.0.jar")).ShouldBeFalse();
        Directory.GetDirectories(plugins).ShouldBe([Path.Combine(plugins, "coworkee-ide")]);
        IdeDetection.Rider(machine.Folders).Select(i => i.InstalledVersion).ShouldBe(["0.2.0", null]);
        Directory.Exists(machine.Folders.RiderPlugins("Rider2025.2")).ShouldBeFalse();
    }

    [Fact]
    public async Task Remove_takes_the_extension_out()
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder);
        var extension = Path.Combine(folder.File("local"), "Microsoft", "VisualStudio", "17.0_abc", "Extensions", "x1y2");
        Directory.CreateDirectory(extension);
        File.WriteAllText(Path.Combine(extension, "extension.vsixmanifest"), Manifest("Coworkee.VisualStudio", "0.2.0"));
        Directory.CreateDirectory(Path.Combine(machine.Folders.RiderConfigRoots[0], "Rider2025.1"));
        RiderInstall(folder, "Rider2025.1");
        var plugins = machine.Folders.RiderPlugins("Rider2025.1");
        Jar(plugins, "0.2.0");
        await machine.Page.RefreshAsync();

        await machine.Card("abc").RemoveCommand.ExecuteAsync(null);
        await machine.Card("Rider2025.1").RemoveCommand.ExecuteAsync(null);

        machine.Started.ShouldHaveSingleItem().ArgumentList.ShouldBe(["/q", "/instanceIds:abc", "/u:Coworkee.VisualStudio"]);
        Directory.Exists(Path.Combine(plugins, "coworkee-ide")).ShouldBeFalse();
        machine.Page.Cards.ShouldAllBe(c => c.Install.InstalledVersion == null && c.StateText == "Not installed" && c.HasAction && !c.CanRemove);
    }

    [Fact]
    public async Task Cards_show_installed_latest_and_the_matching_action()
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder);
        var vs = new IdeInstall(IdeKind.VisualStudio, "abc", "Visual Studio Community 2022", "Community", "17.14", "C:\\VS", null, "x", "0.1.0");
        var rider = new IdeInstall(IdeKind.Rider, "Rider2025.1", "Rider 2025.1", "", "2025.1", "y", null, "z", "0.2.0");
        var fresh = rider with { Id = "Rider2024.3", InstalledVersion = null };

        machine.Page.Show([vs, rider, fresh], new IdeRelease("0.2.0", "v", "z"));

        var cards = machine.Page.Cards;
        (cards[0].StateText, cards[0].HasAction, cards[0].ActionText, cards[0].CanRemove).ShouldBe(("Update to 0.2.0", true, "Update", true));
        (cards[1].StateText, cards[1].HasAction, cards[1].IsCurrent).ShouldBe(("Up to date", false, true));
        (cards[2].StateText, cards[2].HasAction, cards[2].ActionText, cards[2].CanRemove).ShouldBe(("Not installed", true, "Install", false));

        machine.Page.Show([vs], null);
        (machine.Page.Cards[0].StateText, machine.Page.Cards[0].HasAction).ShouldBe(("Installed 0.1.0", false));
        machine.Page.HasNoRelease.ShouldBeTrue();
        ExtensionCardViewModel.IsNewer("0.10.0", "0.9.0").ShouldBeTrue();
        ExtensionCardViewModel.IsNewer("0.2.0", "0.2.0-preview.1").ShouldBeFalse();
    }

    [Fact]
    public Task The_top_bar_opens_the_extensions_page() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        using var machine = new Machine(folder);
        var main = machine.Main;
        main.Extensions = machine.Page;
        var window = new MainWindow { DataContext = main };
        window.Show();

        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Command == main.ShowExtensionsCommand);
        ToolTip.GetTip(button).ShouldBe("Extensions for Visual Studio and Rider");
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        main.Page.ShouldBeSameAs(machine.Page);
        window.GetVisualDescendants().OfType<ExtensionsView>().ShouldHaveSingleItem();
        window.Close();
    });
}
