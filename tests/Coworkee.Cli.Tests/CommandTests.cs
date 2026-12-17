using Coworkee.Cli;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class CommandTests
{
    [Fact]
    public void New_defaults_to_samples_and_tests_in_a_folder_named_like_the_app()
    {
        var settings = NewCommand.Read(CliApp.Build().Parse("new Shop"));

        settings.Spec.Name.ShouldBe("Shop");
        settings.Output.ShouldBe(Path.GetFullPath("Shop"));
        NewCommand.TemplateArgs(settings).ShouldBe(["dotnet", "new", "coworkee", "-n", "Shop", "-o", Path.GetFullPath("Shop")]);
        NewCommand.InstallArgs(settings, "1.2.3").ShouldBe(["dotnet", "new", "install", "Coworkee.Templates@1.2.3"]);
    }

    [Fact]
    public void New_passes_the_options_to_the_template()
    {
        var settings = NewCommand.Read(CliApp.Build().Parse(["new", "Shop", "-o", "apps/shop", "--no-samples", "--keycloak", "--no-tests", "--title", "My Shop", "--template-source", "t.nupkg"]));

        NewCommand.TemplateArgs(settings).ShouldBe(
            ["dotnet", "new", "coworkee", "-n", "Shop", "-o", Path.GetFullPath("apps/shop"), "--title", "My Shop", "--samples", "false", "--tests", "false", "--keycloak", "true"]);
        NewCommand.InstallArgs(settings, "1.2.3").ShouldBe(["dotnet", "new", "install", Path.GetFullPath("t.nupkg"), "--force"]);
        NewCommand.Read(CliApp.Build().Parse("new Shop --samples false")).Spec.Options["samples"]!.GetValue<bool>().ShouldBeFalse();
    }

    // the preset Everything of Studio on the command line: every switch of coworkee options, also the ones added later
    [Fact]
    public void Everything_turns_on_every_switch_of_the_catalog_like_the_Studio_preset_and_switches_given_win()
    {
        var settings = NewCommand.Read(CliApp.Build().Parse("new Shop --everything --chat false"));
        var spec = settings.Spec;

        foreach (var option in OptionCatalog.All.Where(o => o.Kind == OptionKind.Bool && o.Id is not ("git" or "deployTeardown" or "chat")))
        {
            spec.Options[option.Id]!.GetValue<bool>().ShouldBeTrue(option.Id);
        }

        foreach (var id in new[] { "widgets", "cms", "developerPortal", "uptimeKuma", "midway", "stirlingPdf" })
        {
            spec.Options[id]!.GetValue<bool>().ShouldBeTrue(id);
        }

        spec.Options["chat"]!.GetValue<bool>().ShouldBeFalse();
        spec.Options.ContainsKey("git").ShouldBeFalse();
        spec.Options.ContainsKey("deployTeardown").ShouldBeFalse();
        spec.Options["apiDocs"]!.GetValue<string>().ShouldBe("swagger,scalar,redoc");
        spec.Options["signInProviders"]!.GetValue<string>().ShouldBe("google,microsoft,entraid,apple,linkedin,auth0,github,spotify,discord");
        spec.Options["eventBus"]!.GetValue<string>().ShouldBe("rabbitMq");
        var args = NewCommand.TemplateArgs(settings);
        args.ShouldContain("--widgets");
        args.ShouldContain("--uptimeKuma");
        args.ShouldContain("--stirlingPdf");
    }

    [Fact]
    public void The_AirWorks_client_takes_the_bundled_packages_unless_npm_is_chosen()
    {
        NewCommand.TemplateArgs(NewCommand.Read(CliApp.Build().Parse("new Shop --airworks"))).ShouldNotContain("--airworksPackages");
        NewCommand.TemplateArgs(NewCommand.Read(CliApp.Build().Parse("new Shop --airworks --airworks-packages npm")))[^2..].ShouldBe(["--airworksPackages", "npm"]);
    }

    [Theory]
    [InlineData("new my.app")]
    [InlineData("new 1App")]
    [InlineData("module add Order-Lines")]
    [InlineData("entity add Sales 1Order")]
    [InlineData("migrations add")]
    [InlineData("seed add Standard-Tags")]
    [InlineData("new Shop --theme Pink")]
    [InlineData("new Shop --event-bus kafka")]
    public void Invalid_input_is_rejected(string args) => CliApp.Build().Parse(args).Errors.ShouldNotBeEmpty();

    [Fact]
    public void Run_and_migrations_target_the_projects_of_the_solution()
    {
        using var folder = new TempFolder();
        var appHost = folder.File("src/Shop.AppHost/Shop.AppHost.csproj");
        var infrastructure = folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj");
        folder.File("Shop.slnx");

        var solution = Solution.Find(Path.Combine(folder.Path, "src", "Shop.AppHost"));

        solution.Name.ShouldBe("Shop");
        RunCommand.Args(solution).ShouldBe(["dotnet", "run", "--project", appHost]);
        MigrationsCommand.AddArgs(solution, "AddOrders")
            .ShouldBe(["dotnet", "ef", "migrations", "add", "AddOrders", "--project", infrastructure, "--startup-project", infrastructure]);
    }

    [Fact]
    public void Migrations_add_restores_first_when_the_infrastructure_project_was_never_restored()
    {
        using var folder = new TempFolder();
        folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj");
        folder.File("Shop.slnx");
        var solution = Solution.Find(folder.Path);

        MigrationsCommand.NeedsRestore(solution).ShouldBeTrue();
        folder.File("src/Shop.Infrastructure/obj/project.assets.json");
        MigrationsCommand.NeedsRestore(solution).ShouldBeFalse();
    }

    [Fact]
    public void Seed_add_writes_a_contributor_into_the_migrations_project_or_a_module()
    {
        using var folder = new TempFolder();
        folder.File("Shop.slnx");
        folder.File("src/Shop.Migrations/Shop.Migrations.csproj");
        folder.File("src/Shop.Sales/Shop.Sales.csproj");
        var solution = Solution.Find(folder.Path);

        var plain = SeedCommand.File(solution, "DemoProfiles", null, host: false, development: false, deployment: false);
        var module = SeedCommand.File(solution, "StandardTagsSeed", "Sales", host: true, development: true, deployment: false);

        plain.Path.ShouldBe(Path.Combine(solution.Src, "Shop.Migrations", "Seeds", "DemoProfilesSeed.cs"));
        plain.Content.ShouldContain("namespace Shop.Migrations.Seeds;");
        plain.Content.ShouldContain("[RegisterAs(typeof(ISeedContributor))]\ninternal sealed class DemoProfilesSeed : ISeedContributor\n{\n    public Task SeedAsync(");
        plain.Content.ShouldNotContain("Environments");
        module.Path.ShouldBe(Path.Combine(solution.Src, "Shop.Sales", "Seeds", "StandardTagsSeed.cs"));
        module.Content.ShouldContain("namespace Shop.Sales.Seeds;");
        module.Content.ShouldContain("    public SeedTarget Target => SeedTarget.Host;\n\n    public SeedEnvironments Environments => SeedEnvironments.Development;\n\n    public Task SeedAsync(");
        SeedCommand.File(solution, "X", null, false, true, true).Content.ShouldNotContain("Environments");
        Should.Throw<CliException>(() => SeedCommand.File(solution, "X", "Crm", false, false, false));
        CliApp.Build().Parse("seed add StandardTags --module Sales --host --deployment").Errors.ShouldBeEmpty();
        CliApp.Build().Parse("db seed").Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Update_picks_the_newest_version_and_rewrites_the_props()
    {
        UpdateCommand.Latest(["1.0.0", "1.1.0", "1.2.0-preview.1"], prerelease: false).ShouldBe("1.1.0");
        UpdateCommand.Latest(["1.0.0", "1.1.0", "1.2.0-preview.1"], prerelease: true).ShouldBe("1.2.0-preview.1");
        UpdateCommand.SetVersion("<Project><CoworkeeVersion>1.0.0</CoworkeeVersion></Project>", "1.1.0")
            .ShouldBe("<Project><CoworkeeVersion>1.1.0</CoworkeeVersion></Project>");
        Should.Throw<CliException>(() => UpdateCommand.SetVersion("<Project />", "1.1.0"));
    }

    [Fact]
    public void Update_raises_the_apps_own_Nextended_pins_below_the_version_Coworkee_needs()
    {
        const string props = """
            <Project>
              <PackageVersion Include="Nextended.Aspire.Hosting.AspireUI" Version="10.1.73" />
              <PackageVersion Include="Nextended.CodeGen" Version="10.1.9" />
              <PackageVersion Include="Nextended.Core" Version="10.2.0" />
              <PackageVersion Include="MudBlazor" Version="9.0.0" />
            </Project>
            """;

        var (raised, pins) = UpdateCommand.RaiseNextended(props, "10.1.74");

        raised.ShouldContain("""Include="Nextended.Aspire.Hosting.AspireUI" Version="10.1.74" """.TrimEnd());
        raised.ShouldContain("""Include="Nextended.CodeGen" Version="10.1.74" """.TrimEnd());
        raised.ShouldContain("""Include="Nextended.Core" Version="10.2.0" """.TrimEnd());
        raised.ShouldContain("""Include="MudBlazor" Version="9.0.0" """.TrimEnd());
        pins.ShouldBe(["Nextended.Aspire.Hosting.AspireUI 10.1.73 -> 10.1.74", "Nextended.CodeGen 10.1.9 -> 10.1.74"]);

        UpdateCommand.NextendedOf("""<dependency id="Nextended.Core" version="10.1.74" exclude="Build,Analyzers" />""").ShouldBe("10.1.74");
        UpdateCommand.NextendedOf("""<dependency id="Nextended.Core" version="[10.1.74, )" />""").ShouldBe("10.1.74");
        UpdateCommand.NextendedOf("<dependencies />").ShouldBeNull();
    }

    [Fact]
    public void Doctor_compares_the_sdk_with_global_json()
    {
        DoctorCommand.RequiredSdk("""{ "sdk": { "version": "10.0.300" } }""").ShouldBe("10.0.300");
        DoctorCommand.RequiredSdk(null).ShouldBe("10.0.100");
        DoctorCommand.SdkSatisfies("10.0.301", "10.0.300").ShouldBeTrue();
        DoctorCommand.SdkSatisfies("11.0.100-preview.1", "10.0.300").ShouldBeTrue();
        DoctorCommand.SdkSatisfies("9.0.318", "10.0.300").ShouldBeFalse();
        DoctorCommand.SdkSatisfies(string.Empty, "10.0.300").ShouldBeFalse();
    }

    [Fact]
    public void Commands_run_the_app_host_themselves_because_aspire_run_refuses_the_publish_of_deploy()
    {
        var start = Shell.Start(["dotnet", "run", "--project", "src/Shop.AppHost/Shop.AppHost.csproj"], null);

        start.Environment[Shell.SuppressAspireRunHook].ShouldBe("1");
        start.FileName.ShouldBe("dotnet");
    }

    [Fact]
    public void Doctor_reads_the_versions_and_ports_of_the_app()
    {
        DoctorCommand.AspireSdk("""<Project Sdk="Aspire.AppHost.Sdk/13.6.1">""").ShouldBe("13.6.1");
        DoctorCommand.EfRuntime("""<PackageVersion Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.13" />""").ShouldBe("10.0.13");
        DoctorCommand.ToolVersion("Entity Framework Core .NET Command-line Tools\n10.0.13\n").ShouldBe("10.0.13");
        DoctorCommand.ToolVersion("13.1.0+4f7a2c").ShouldBe("13.1.0");
        DoctorCommand.Ports("""{ "profiles": { "https": { "applicationUrl": "https://localhost:7300;http://localhost:5300", "environmentVariables": { "ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL": "https://localhost:21000" } } } }""")
            .ShouldBe([7300, 5300, 21000]);
    }

    [Theory]
    [InlineData("13.1.0", "13.6.1", 2, -1)]
    [InlineData("13.6.0", "13.6.1", 2, 0)]
    [InlineData("10.0.12", "10.0.13", 3, -1)]
    [InlineData("0.1.0-dev.12", "0.1.0-*", 3, 0)]
    [InlineData("0.0.1.26", "0.0.1.25", 4, 1)]
    public void Doctor_compares_versions(string a, string b, int parts, int expected) =>
        DoctorCommand.Compare(a, b, parts).ShouldBe(expected);

    [Fact]
    public void Version_prints_the_plain_version()
    {
        var writer = new StringWriter();

        CliApp.Build().Parse("--version").Invoke(new System.CommandLine.InvocationConfiguration { Output = writer }).ShouldBe(0);

        writer.ToString().Trim().ShouldBe(CliApp.Version);
        writer.ToString().ShouldNotContain("+");
    }
}
