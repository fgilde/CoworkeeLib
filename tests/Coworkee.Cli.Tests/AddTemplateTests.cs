using Coworkee.Cli.Apps;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class AddTemplateTests(TemplateFixture template)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_app_without_app_json_reads_its_options_from_its_files()
    {
        string[] options =
        [
            "--samples", "false", "--reports", "false", "--chat", "false", "--files", "true", "--eventBus", "rabbitMq", "--database", "sqlite", "--keycloak", "true", "--redis", "false", "--antivirus", "true",
            "--languages", "en,fr", "--defaultLanguage", "fr", "--theme", "Forest", "--primaryColor", "#112233", "--title", "Acme Shop", "--aiProvider", "openAI",
            "--storage", "azureBlob", "--colorMode", "dark", "--registration", "false", "--translationProvider", "deepL", "--signInLayout", "Card",
        ];
        var app = await template.CreateAsync("infer", options);

        var inferred = SpecOptions.Resolve(ExistingApp.Infer(app));

        for (var i = 0; i < options.Length; i += 2)
        {
            inferred[options[i][2..]].ShouldBe(options[i + 1], options[i]);
        }

        inferred["grafana"].ShouldBe("true");
        inferred["auditing"].ShouldBe("true");
    }

    [Fact]
    public async Task Add_with_a_spec_brings_a_new_logo_from_the_spec_folder_into_the_web_client()
    {
        var app = await template.CreateAsync("add-logo", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        using var specFolder = new TempFolder();
        File.WriteAllText(specFolder.File("brand.svg"), "<svg/>");
        var (current, _) = AppState.Read(solution);
        var target = SpecJson.Read(SpecJson.Write(current));
        target.Options["logo"] = "brand.svg";
        var wwwroot = Path.Combine(app, "src/Shop.Web.Client/wwwroot");

        var dryRun = await AddCommand.RunAsync(solution, current, target, "AppUpdate", new ApplyOptions(DryRun: true, RequireClean: false, Hive: template.Hive, Migration: false, SpecFolder: specFolder.Path), Ct);
        dryRun.ShouldBe(0);
        File.Exists(Path.Combine(wwwroot, "brand.svg")).ShouldBeFalse();

        var exit = await AddCommand.RunAsync(solution, current, target, "AppUpdate", new ApplyOptions(DryRun: false, RequireClean: false, Hive: template.Hive, Migration: false, SpecFolder: specFolder.Path), Ct);

        exit.ShouldBe(0);
        File.ReadAllText(Path.Combine(wwwroot, "brand.svg")).ShouldBe("<svg/>");
        File.ReadAllText(Path.Combine(app, "src/Shop.AppHost/AppHost.cs")).ShouldContain("/brand.svg");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["logo"].ShouldBe("brand.svg");

        // the same logo again is no change, and a missing file is refused before anything is touched
        (await AddCommand.RunAsync(solution, AppState.Read(solution).Spec, target, "AppUpdate", new ApplyOptions(DryRun: true, RequireClean: false, Hive: template.Hive, Migration: false, SpecFolder: specFolder.Path), Ct)).ShouldBe(0);
        target.Options["logo"] = "missing.svg";
        await Should.ThrowAsync<CliException>(() => AddCommand.RunAsync(solution, AppState.Read(solution).Spec, target, "AppUpdate", new ApplyOptions(DryRun: true, RequireClean: false, Hive: template.Hive, Migration: false, SpecFolder: specFolder.Path), Ct));
    }

    [Fact]
    public async Task Add_merges_the_option_into_an_app_the_user_changed_and_stores_its_options()
    {
        var app = await template.CreateAsync("add-reports", "--samples", "false", "--tests", "false", "--reports", "false");
        var solution = Solution.Find(app);
        var appHost = Path.Combine(app, "src/Shop.AppHost/AppHost.cs");
        File.WriteAllText(appHost, "// my own line\n" + File.ReadAllText(appHost));
        var navigation = Path.Combine(app, "src/Shop.Web.Client/Navigation/ShopNavigation.cs");
        var (current, inferred) = AppState.Read(solution);
        inferred.ShouldBeTrue();

        var dryRun = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["reports"], remove: false), "AddReports", new ApplyOptions(DryRun: true, RequireClean: false, Hive: template.Hive, Migration: false), Ct);
        dryRun.ShouldBe(0);
        File.Exists(AppState.PathOf(app)).ShouldBeFalse();
        File.ReadAllText(navigation).ShouldNotContain("/reports");

        var exit = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["reports"], remove: false), "AddReports", new ApplyOptions(DryRun: false, RequireClean: false, Hive: template.Hive, Migration: false), Ct);

        exit.ShouldBe(0);
        File.ReadAllText(Path.Combine(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj")).ShouldContain("\"Coworkee.Reporting\"");
        File.ReadAllText(navigation).ShouldContain("/reports");
        File.ReadAllText(appHost).ShouldStartWith("// my own line");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["reports"].ShouldBe("true");
        Directory.EnumerateFiles(app, "*.rej", SearchOption.AllDirectories).ShouldBeEmpty();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_cms_wires_the_packages_the_module_the_client_registration_and_the_routes()
    {
        var app = await template.CreateAsync("add-cms", "--samples", "false", "--tests", "false", "--reports", "false");
        var solution = Solution.Find(app);
        var current = AppState.Read(solution).Spec;
        string Read(string path) => File.ReadAllText(Path.Combine(app, path));
        Read("src/Shop.Web.Client/Program.cs").ShouldNotContain("AddCoworkeeCms");

        var exit = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["cms"], remove: false), "AddCms",
            new ApplyOptions(DryRun: false, RequireClean: false, Hive: template.Hive, Migration: false), Ct);

        exit.ShouldBe(0);
        Read("src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Cms\"");
        Read("src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Cms.CoworkeeCmsModule)");
        Read("src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("\"Coworkee.Client.Blazor.Cms\"");
        Read("src/Shop.Web.Client/Program.cs").ShouldContain("builder.Services.AddCoworkeeCms(baseAddress);");
        Read("src/Shop.Web.Client/Routes.razor").ShouldContain("typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["cms"].ShouldBe("true");
        Directory.EnumerateFiles(app, "*.rej", SearchOption.AllDirectories).ShouldBeEmpty();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_dynamic_entities_wires_the_packages_the_module_the_client_registration_and_the_routes()
    {
        var app = await template.CreateAsync("add-dynamic", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var current = AppState.Read(solution).Spec;
        string Read(string path) => File.ReadAllText(Path.Combine(app, path));
        Read("src/Shop.Web.Client/Program.cs").ShouldNotContain("DynamicEntities");

        var exit = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["files", "dynamicEntities"], remove: false), "AddDynamicEntities",
            new ApplyOptions(DryRun: false, RequireClean: false, Hive: template.Hive, Migration: false), Ct);

        exit.ShouldBe(0);
        Read("src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.DynamicEntities\"");
        Read("src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.DynamicEntities.CoworkeeDynamicEntitiesModule)");
        Read("src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("\"Coworkee.Client.Blazor.DynamicEntities\"");
        Read("src/Shop.Web.Client/Program.cs").ShouldContain("builder.Services.AddCoworkeeDynamicEntities(baseAddress);");
        Read("src/Shop.Web.Client/Routes.razor").ShouldContain("typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["dynamicEntities"].ShouldBe("true");
        Directory.EnumerateFiles(app, "*.rej", SearchOption.AllDirectories).ShouldBeEmpty();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_developer_portal_and_scalar_wire_the_module_the_audit_lines_and_the_api_settings()
    {
        var app = await template.CreateAsync("add-developer", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var current = AppState.Read(solution).Spec;
        string Read(string path) => File.ReadAllText(Path.Combine(app, path));

        var exit = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["developerPortal", "apiDocs=scalar"], remove: false), "AddDeveloperPortal",
            new ApplyOptions(DryRun: false, RequireClean: false, Hive: template.Hive, Migration: false), Ct);

        exit.ShouldBe(0);
        Read("src/Shop.Api/Shop.Api.csproj").ShouldContain("\"Coworkee.Developer\"");
        Read("src/Shop.Api/ShopApiModule.cs").ShouldContain("typeof(Coworkee.Developer.CoworkeeDeveloperModule)");
        Read("Directory.Build.props").ShouldContain("GHSA-rm89-rhwj-9j92");
        var settings = Read("src/Shop.Api/appsettings.json");
        settings.ShouldContain("\"Uis\": \"swagger,scalar\"");
        settings.ShouldContain("\"Portal\": true");
        Directory.EnumerateFiles(app, "*.rej", SearchOption.AllDirectories).ShouldBeEmpty();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_and_remove_antivirus_switch_the_clamav_container_of_the_app_host()
    {
        var app = await template.CreateAsync("add-antivirus", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var appHost = Path.Combine(app, "src/Shop.AppHost/AppHost.cs");
        File.ReadAllText(appHost).ShouldNotContain("UseAntivirus");
        var current = AppState.Read(solution).Spec;

        (await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["antivirus"], remove: false), "AddAntivirus",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldContain("options.UseAntivirus();");
        var added = AppState.Read(solution).Spec;
        SpecOptions.Resolve(added)["antivirus"].ShouldBe("true");

        (await AddCommand.RunAsync(solution, added, OptionChanges.Apply(added, ["antivirus"], remove: true), "RemoveAntivirus",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldNotContain("UseAntivirus");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["antivirus"].ShouldBe("false");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_and_remove_midway_switch_the_debugging_proxy_of_the_app_host()
    {
        var app = await template.CreateAsync("add-midway", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var appHost = Path.Combine(app, "src/Shop.AppHost/AppHost.cs");
        File.ReadAllText(appHost).ShouldNotContain("UseMidway");
        var current = AppState.Read(solution).Spec;

        (await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["midway"], remove: false), "AddMidway",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldContain("options.UseMidway();");
        File.ReadAllText(Path.Combine(app, "LOGIN.md")).ShouldContain("- *midway*: Midway");
        var added = AppState.Read(solution).Spec;
        SpecOptions.Resolve(added)["midway"].ShouldBe("true");

        (await AddCommand.RunAsync(solution, added, OptionChanges.Apply(added, ["midway"], remove: true), "RemoveMidway",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldNotContain("UseMidway");
        File.ReadAllText(Path.Combine(app, "LOGIN.md")).ShouldNotContain("midway");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["midway"].ShouldBe("false");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_and_remove_uptime_kuma_switch_the_monitoring_of_the_app_host()
    {
        var app = await template.CreateAsync("add-uptimekuma", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var appHost = Path.Combine(app, "src/Shop.AppHost/AppHost.cs");
        File.ReadAllText(appHost).ShouldNotContain("UseUptimeKuma");
        var current = AppState.Read(solution).Spec;

        (await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["uptimeKuma"], remove: false), "AddUptimeKuma",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldContain("options.UseUptimeKuma();");
        File.ReadAllText(Path.Combine(app, "LOGIN.md")).ShouldContain("- *uptimekuma-signin*: Uptime Kuma");
        var added = AppState.Read(solution).Spec;
        SpecOptions.Resolve(added)["uptimeKuma"].ShouldBe("true");

        (await AddCommand.RunAsync(solution, added, OptionChanges.Apply(added, ["uptimeKuma"], remove: true), "RemoveUptimeKuma",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldNotContain("UseUptimeKuma");
        File.ReadAllText(Path.Combine(app, "LOGIN.md")).ShouldNotContain("uptimekuma");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["uptimeKuma"].ShouldBe("false");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Add_and_remove_the_pdf_tools_switch_stirling_in_the_app_host()
    {
        var app = await template.CreateAsync("add-stirlingpdf", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var appHost = Path.Combine(app, "src/Shop.AppHost/AppHost.cs");
        File.ReadAllText(appHost).ShouldNotContain("UseStirlingPdf");
        var current = AppState.Read(solution).Spec;

        (await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["stirlingPdf"], remove: false), "AddStirlingPdf",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldContain("options.UseStirlingPdf();");
        File.ReadAllText(Path.Combine(app, "LOGIN.md")).ShouldContain("- *stirlingpdf-signin*");
        var added = AppState.Read(solution).Spec;
        SpecOptions.Resolve(added)["stirlingPdf"].ShouldBe("true");

        (await AddCommand.RunAsync(solution, added, OptionChanges.Apply(added, ["stirlingPdf"], remove: true), "RemoveStirlingPdf",
            new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct)).ShouldBe(0);

        File.ReadAllText(appHost).ShouldNotContain("UseStirlingPdf");
        File.ReadAllText(Path.Combine(app, "LOGIN.md")).ShouldNotContain("stirlingpdf");
        SpecOptions.Resolve(AppState.Read(solution).Spec)["stirlingPdf"].ShouldBe("false");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Remove_is_skipped_when_a_touched_file_conflicts()
    {
        var app = await template.CreateAsync("remove-chat", "--samples", "false", "--tests", "false");
        var solution = Solution.Find(app);
        var csproj = Path.Combine(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj");
        var text = File.ReadAllText(csproj).Replace("<CoworkeePackage Include=\"Coworkee.Chat\" />", "<CoworkeePackage Include=\"Coworkee.Chat\" /><!-- mine -->");
        File.WriteAllText(csproj, text);
        var current = AppState.Read(solution).Spec;

        var exit = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["chat"], remove: true), "RemoveChat", new ApplyOptions(DryRun: false, RequireClean: true, Hive: template.Hive, Migration: false), Ct);

        exit.ShouldBe(1);
        File.ReadAllText(csproj).ShouldBe(text);
        File.Exists(AppState.PathOf(app)).ShouldBeFalse();
    }

    [Fact]
    public async Task An_app_with_reports_added_later_builds_and_its_migrations_cover_the_model()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        var app = await template.CreateAsync("add-build", "--samples", "false", "--reports", "false");
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");
        await Dotnet.RunAsync(app, "restore", "Shop.slnx");
        var solution = Solution.Find(app);
        await Dotnet.RunAsync(app, MigrationsCommand.AddArgs(solution, "Initial")[1..]);
        var current = AppState.Read(solution).Spec;

        var exit = await AddCommand.RunAsync(solution, current, OptionChanges.Apply(current, ["reports"], remove: false), "AddReports", new ApplyOptions(DryRun: false, RequireClean: false, Hive: template.Hive), Ct);

        exit.ShouldBe(0);
        Directory.EnumerateFiles(Path.Combine(app, "src/Shop.Infrastructure/Migrations"), "*_AddReports.cs").ShouldHaveSingleItem();
        await Dotnet.RunAsync(app, "build", "Shop.slnx");
        await Dotnet.RunAsync(app, "test", "--project", "tests/Shop.Migrations.Tests", "--no-build", "--filter-class", "Shop.Migrations.Tests.ModelTests");
    }
}
