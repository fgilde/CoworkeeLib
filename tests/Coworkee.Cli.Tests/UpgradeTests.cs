using System.Text.RegularExpressions;
using Coworkee.Cli.Apps;
using Coworkee.Cli.Commands;

namespace Coworkee.Cli.Tests;

public sealed class UpgradeTests
{
    private const string Props = """
        <Project>
          <PropertyGroup>
            <CoworkeeVersion>0.0.1.14</CoworkeeVersion>
          </PropertyGroup>
          <ItemGroup>
            <PackageVersion Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.12" />
            <PackageVersion Include="Aspire.Hosting.Testing" Version="13.7.0" />
          </ItemGroup>
        </Project>
        """;

    private static string Old(TempFolder folder)
    {
        void Put(string path, string text) => File.WriteAllText(folder.File(path), text);
        Put("Directory.Packages.props", Props);
        Put("src/Shop.AppHost/Shop.AppHost.csproj", """<Project Sdk="Aspire.AppHost.Sdk/13.6.0"></Project>""");
        Put("src/Shop.Web/App.razor", "<html>\n<body>\n    <Routes />\n</body>\n</html>\n");
        Put("src/Shop.Web/Program.cs", "var builder = WebApplication.CreateBuilder(args);\nvar app = builder.Build();\n");
        Put("src/Shop.Catalog/ThemeSeed.cs", "theme.LogoSvg = svg;\n");
        Put("src/Shop.Catalog/Mail.cs", "class Fake : ISmtpTransport { }\n");
        Put("tests/Shop.Api.Tests/ApiFixture.cs", "public sealed class ApiFixture : PostgresFixture { }\n");
        Put("src/Shop.Web/obj/Copy.cs", "PostgresFixture LogoSvg\n");
        return folder.Path;
    }

    [Fact]
    public void Rules_are_ordered_and_between_takes_the_versions_after_the_old_one()
    {
        UpgradeRules.All.Select(r => r.Version).ShouldBe(UpgradeRules.All.Select(r => r.Version).OrderBy(v => Version.Parse(v)));
        UpgradeRules.Between("0.0.1.21", "0.0.1.23").Select(r => r.Version).ShouldBe(["0.0.1.22", "0.0.1.23"]);
        UpgradeRules.Between(UpgradeRules.All[^1].Version, "0.1.0-dev.20261015184054").Select(r => r.Version).ShouldBeEmpty();
        UpgradeRules.Between(null, "0.0.1.15").Select(r => r.Version).ShouldBe(["0.0.1.15"]);
        UpgradeRules.All.ShouldAllBe(r => r.Breaking != null && r.Breaking.Length > 0);
        UpgradeRules.All.SelectMany(r => (r.Renames ?? []).Select(x => x.Find).Concat((r.Insertions ?? []).Select(i => i.InsertAfter)).Concat((r.Manual ?? []).Select(m => m.Find))).ShouldAllBe(p => new Regex(p) != null);
        // a word boundary written with one backslash in JSON is a backspace character, not a regex escape
        UpgradeRules.All.SelectMany(r => (r.Renames ?? []).Select(x => x.Find).Concat((r.Manual ?? []).Select(m => m.Find))).ShouldAllBe(p => !p.Any(char.IsControl));
    }

    [Fact]
    public void The_odata_rules_name_the_options_without_dollar_and_the_aliases()
    {
        var breaking = UpgradeRules.All.Single(r => r.Version == "0.0.1.42").Breaking!;

        breaking.ShouldContain(b => b.Contains("filter=") && b.Contains("aliases"));
    }

    [Fact]
    public void Apps_with_extended_attributes_are_told_to_add_the_decimal_migration()
    {
        var rule = UpgradeRules.All.Single(r => r.Version == "0.1.24").Manual!.Single(m => m.Text.Contains("cw.ExtendedAttributes.Decimal"));

        Regex.IsMatch("""<PackageReference Include="Coworkee.ExtendedAttributes" />""", rule.Find).ShouldBeTrue();
        Regex.IsMatch("""<PackageReference Include="Coworkee.ExtendedAttributesX" />""", rule.Find).ShouldBeFalse();
    }

    [Fact]
    public void Every_version_with_breaking_changes_in_the_changelog_has_rules()
    {
        var changelog = File.ReadAllText(Path.Combine(Dotnet.RepositoryRoot(), "website", "docs", "reference", "changelog.md")).ReplaceLineEndings("\n");
        var breaking = Regex.Matches(changelog, @"^## (\d+(?:\.\d+){3})\b.*?(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline)
            .Where(m => m.Value.Contains("### Breaking changes")).Select(m => m.Groups[1].Value);

        breaking.ShouldBeSubsetOf(UpgradeRules.All.Select(r => r.Version));
    }

    [Fact]
    public void Update_renames_bumps_older_packages_only_inserts_once_and_lists_manual_steps()
    {
        using var folder = new TempFolder();
        var root = Old(folder);

        UpdateCommand.Upgrade(root, "0.0.1.25", dryRun: false).ShouldBe(0);

        Read(root, "Directory.Packages.props").ShouldContain("<CoworkeeVersion>0.0.1.25</CoworkeeVersion>");
        Read(root, "Directory.Packages.props").ShouldContain("""Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.13" """.TrimEnd());
        Read(root, "Directory.Packages.props").ShouldContain("""Include="Aspire.Hosting.Testing" Version="13.7.0" """.TrimEnd());
        Read(root, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldContain("Aspire.AppHost.Sdk/13.6.1");
        Read(root, "tests/Shop.Api.Tests/ApiFixture.cs").ShouldContain(": DatabaseFixture");
        Read(root, "src/Shop.Catalog/ThemeSeed.cs").ShouldBe("theme.Logo = svg;\n");
        Read(root, "src/Shop.Web/obj/Copy.cs").ShouldBe("PostgresFixture LogoSvg\n");
        Read(root, "src/Shop.Web/App.razor").ShouldBe("<html>\n<body>\n    <Coworkee.Bff.CoworkeeLoadingScreen Logo=\"coworkee-icon.svg\" />\n    <Routes />\n</body>\n</html>\n");

        UpgradeRules.Apply(root, UpgradeRules.Between("0.0.1.14", "0.0.1.25"), dryRun: false).ShouldBeEmpty();
        var manual = UpgradeRules.All.SelectMany(r => r.Manual ?? []).SelectMany(m => UpgradeRules.Manual(root, m)).Select(h => h.ToString()).ToList();
        manual.ShouldContain("src/Shop.Catalog/Mail.cs:1: class Fake : ISmtpTransport { }");
        manual.ShouldContain("src/Shop.Web/Program.cs:2: var app = builder.Build();");
    }

    [Fact]
    public void A_dry_run_changes_nothing()
    {
        using var folder = new TempFolder();
        var root = Old(folder);

        UpgradeRules.Apply(root, UpgradeRules.Between("0.0.1.14", "0.0.1.25"), dryRun: true).Select(c => c.File).ShouldContain("tests/Shop.Api.Tests/ApiFixture.cs");
        UpdateCommand.Upgrade(root, "0.0.1.25", dryRun: true).ShouldBe(0);

        Read(root, "Directory.Packages.props").ShouldBe(Props);
        Read(root, "tests/Shop.Api.Tests/ApiFixture.cs").ShouldContain("PostgresFixture");
    }

    [Fact]
    public void Update_inserts_a_line_after_the_match_with_its_indentation_and_line_ending_once()
    {
        using var folder = new TempFolder();
        const string program = "using X;\r\n\r\n    var builder = Host.CreateApplicationBuilder(args);\r\nbuilder.AddServiceDefaults();\r\n";
        File.WriteAllText(folder.File("src/Shop.Migrations/Program.cs"), program);
        var rules = UpgradeRules.Between("0.0.1.31", "0.0.1.32");

        UpgradeRules.Apply(folder.Path, rules, dryRun: true).Select(c => c.File).ShouldBe(["src/Shop.Migrations/Program.cs"]);
        Read(folder.Path, "src/Shop.Migrations/Program.cs").ShouldBe(program);

        UpgradeRules.Apply(folder.Path, rules, dryRun: false);
        Read(folder.Path, "src/Shop.Migrations/Program.cs").ShouldBe(
            "using X;\r\n\r\n    var builder = Host.CreateApplicationBuilder(args);\r\n    builder.ConfigureContainer(new DefaultServiceProviderFactory());\r\nbuilder.AddServiceDefaults();\r\n");
        UpgradeRules.Apply(folder.Path, rules, dryRun: false).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("bin/\nobj/\n")]
    [InlineData("bin/\nobj/")]
    [InlineData("bin/\r\nobj/\r\n\r\n")]
    public void Update_ignores_the_local_data_folder_of_the_app_host_once(string gitignore)
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File(".gitignore"), gitignore);
        var rules = UpgradeRules.Between("0.0.1.85", "0.0.1.86");

        UpgradeRules.Apply(folder.Path, rules, dryRun: false).Select(c => c.File).ShouldBe([".gitignore"]);
        var text = Read(folder.Path, ".gitignore");
        text.ShouldStartWith(gitignore.TrimEnd());
        text.ShouldEndWith("\n.data/\n");
        text.Split(".data/").Length.ShouldBe(2, "added once");
        UpgradeRules.Apply(folder.Path, rules, dryRun: false).ShouldBeEmpty();
    }

    [Fact]
    public void Update_to_aspire_17_bumps_the_app_host_sdk_and_silences_its_obsolete_warning_once()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Directory.Packages.props"), """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Aspire.Hosting.Testing" Version="13.6.5" />
                <PackageVersion Include="Aspire.Hosting.RabbitMQ" Version="13.6.5" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(folder.File("src/Shop.AppHost/Shop.AppHost.csproj"),
            "<Project Sdk=\"Aspire.AppHost.Sdk/13.6.5\">\r\n  <PropertyGroup>\r\n    <OutputType>Exe</OutputType>\r\n    <UserSecretsId>shop-apphost</UserSecretsId>\r\n  </PropertyGroup>\r\n</Project>\r\n");
        File.WriteAllText(folder.File("src/Shop.AppHost/AppHost.cs"), "builder.AddProject<Projects.Shop_Mailer>(\"mailer\");\n");
        var rules = UpgradeRules.Between("0.0.1.94", "0.0.1.95");

        UpgradeRules.Apply(folder.Path, rules, dryRun: false);

        Read(folder.Path, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldBe(
            "<Project Sdk=\"Aspire.AppHost.Sdk/17.0.0\">\r\n  <PropertyGroup>\r\n    <OutputType>Exe</OutputType>\r\n    <SuppressAspireAppHostSdkObsoleteWarning>true</SuppressAspireAppHostSdkObsoleteWarning>\r\n    <UserSecretsId>shop-apphost</UserSecretsId>\r\n  </PropertyGroup>\r\n</Project>\r\n");
        Read(folder.Path, "Directory.Packages.props").ShouldContain("""Include="Aspire.Hosting.Testing" Version="17.0.0" """.TrimEnd());
        Read(folder.Path, "Directory.Packages.props").ShouldContain("""Include="Aspire.Hosting.RabbitMQ" Version="17.0.0" """.TrimEnd());
        UpgradeRules.Manual(folder.Path, rules.Single().Manual!.Single()).Select(h => h.File).ShouldBe(["src/Shop.AppHost/AppHost.cs"]);
        UpgradeRules.Apply(folder.Path, rules, dryRun: false).ShouldBeEmpty();
    }

    [Fact]
    public void Update_to_0_1_8_names_the_breaking_changes_and_bumps_the_ui_packages_once()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Directory.Packages.props"), """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Nextended.Core" Version="10.1.59" />
                <PackageVersion Include="MudBlazor" Version="9.12.0" />
                <PackageVersion Include="MudBlazor.Extensions" Version="9.12.2" />
              </ItemGroup>
            </Project>
            """);
        var rules = UpgradeRules.Between("0.1.7", "0.1.8");

        rules.Single().Breaking!.ShouldContain(b => b.StartsWith("Notifications:") && b.Contains("NotificationAudience"));
        rules.Single().Breaking!.ShouldContain(b => b.Contains("where they said something else"));
        UpgradeRules.Apply(folder.Path, rules, dryRun: false);

        var props = Read(folder.Path, "Directory.Packages.props");
        props.ShouldContain("""Include="Nextended.Core" Version="10.1.71" """.TrimEnd());
        props.ShouldContain("""Include="MudBlazor" Version="9.14.0" """.TrimEnd());
        props.ShouldContain("""Include="MudBlazor.Extensions" Version="9.14.0" """.TrimEnd());
        UpgradeRules.Apply(folder.Path, rules, dryRun: false).ShouldBeEmpty();
    }

    [Fact]
    public void Update_to_0_1_8_points_at_types_registered_only_by_name_for_notifications()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop/ShopNotifications.cs"), "n => n.Add(\"Eta\", \"Shipment\", \"ETA changed\").Followable(\"Boxes\")");
        File.WriteAllText(folder.File("src/Shop/OrderNotifications.cs"), "n => n.Followable<Order>(\"Orders\", id => $\"/orders/{id}\")");

        var manual = UpgradeRules.Between("0.1.7", "0.1.8").Single().Manual!.ShouldHaveSingleItem();

        manual.Text.ShouldContain("Followable<TEntity>");
        UpgradeRules.Manual(folder.Path, manual).Select(h => h.File).ShouldBe(["src/Shop/ShopNotifications.cs"]);
    }

    [Fact]
    public void Update_to_0_1_11_points_at_own_query_and_api_implementations_and_layer_keys()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("tests/Shop.Tests/FakeQueries.cs"), "class FakeQueries : IODataQueries { }");
        File.WriteAllText(folder.File("tests/Shop.Tests/DoneQueries.cs"), "class DoneQueries : IODataQueries { void GetByKeyAsync() { } }");
        File.WriteAllText(folder.File("tests/Shop.Tests/FakeApi.cs"), "class FakeApi : ICoworkeeApi { }");
        File.WriteAllText(folder.File("src/Shop/Seed.cs"), "new DataFilter { LayerKey = Guid.NewGuid() }");

        var rule = UpgradeRules.Between("0.1.10", "0.1.11").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("GetLockedGroupIdsAsync"));
        rule.Breaking!.ShouldContain(b => b.Contains("member of every group"));
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["tests/Shop.Tests/FakeQueries.cs", "src/Shop/Seed.cs", "tests/Shop.Tests/FakeApi.cs"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_24_points_at_webhook_api_implementations_mocks_and_the_webhooks_package()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Web.Client/LoggingWebhooksApi.cs"), "sealed class LoggingWebhooksApi(HttpClient http) : ApiClientBase(http), IWebhooksApi { }");
        File.WriteAllText(folder.File("tests/Shop.Tests/WebhookPageTests.cs"), "var api = Substitute.For<IWebhooksApi>();");
        File.WriteAllText(folder.File("tests/Shop.Tests/Untouched.cs"), "class Untouched : IOther { }");
        File.WriteAllText(folder.File("src/Shop.Hub/HubModule.cs"), "services.AddRealtimeWatch<Shipment>(HubPermissions.View, watch => watch.ChangedAt(s => s.UpdatedUtc));");
        File.WriteAllText(folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj"), "<PackageReference Include=\"Coworkee.Webhooks\" />");

        var rule = UpgradeRules.Between("0.1.23", "0.1.24").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("cw.WebhookSubscriptions"));
        rule.Breaking!.ShouldContain(b => b.Contains("cw.RealtimeWatchMarks"));
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.Web.Client/LoggingWebhooksApi.cs", "tests/Shop.Tests/WebhookPageTests.cs", "src/Shop.Infrastructure/Shop.Infrastructure.csproj", "src/Shop.Hub/HubModule.cs"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_62_points_at_own_pages_on_the_routes_of_dynamic_entities_and_external_apis_only()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Web.Client/Pages/Moves.razor"), "@page \"/data/moves\"");
        File.WriteAllText(folder.File("src/Shop.Web.Client/Pages/Schemas.razor"), "@page \"/admin/schemas\"");
        File.WriteAllText(folder.File("src/Shop.Web.Client/Pages/Apis.razor"), "@page \"/admin/external-apis/{Id:guid}\"");
        // a page whose route only begins like one of them (shareme's /data-jobs) is no collision
        File.WriteAllText(folder.File("src/Shop.Web.Client/Pages/DataJobs.razor"), "@page \"/data-jobs\"");
        File.WriteAllText(folder.File("src/Shop.Web.Client/Pages/Database.razor"), "@page \"/database\"");

        var rule = UpgradeRules.Between("0.1.61", "0.1.62").ShouldHaveSingleItem();

        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.Web.Client/Pages/Moves.razor", "src/Shop.Web.Client/Pages/Schemas.razor", "src/Shop.Web.Client/Pages/Apis.razor"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_24_moves_the_app_host_sdk_and_the_aspire_packages_to_17_0_1()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Directory.Packages.props"), """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Aspire.Hosting.Testing" Version="17.0.0" />
                <PackageVersion Include="Aspire.StackExchange.Redis" Version="17.0.0" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(folder.File("src/Shop.AppHost/Shop.AppHost.csproj"), "<Project Sdk=\"Aspire.AppHost.Sdk/17.0.0\">\r\n</Project>\r\n");

        UpgradeRules.Apply(folder.Path, UpgradeRules.Between("0.1.23", "0.1.24"), dryRun: false);

        Read(folder.Path, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldStartWith("<Project Sdk=\"Aspire.AppHost.Sdk/17.0.1\">");
        Read(folder.Path, "Directory.Packages.props").ShouldContain("""Include="Aspire.Hosting.Testing" Version="17.0.1" """.TrimEnd());
        Read(folder.Path, "Directory.Packages.props").ShouldContain("""Include="Aspire.StackExchange.Redis" Version="17.0.1" """.TrimEnd());
    }

    [Fact]
    public void Update_to_0_1_64_moves_the_app_host_sdk_and_the_aspire_packages_to_17_0_2()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Directory.Packages.props"), """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Aspire.Hosting.Testing" Version="17.0.1" />
                <PackageVersion Include="Aspire.Hosting.RabbitMQ" Version="17.0.1" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(folder.File("src/Shop.AppHost/Shop.AppHost.csproj"), "<Project Sdk=\"Aspire.AppHost.Sdk/17.0.1\">\r\n</Project>\r\n");

        UpgradeRules.Apply(folder.Path, UpgradeRules.Between("0.1.62", "0.1.64"), dryRun: false);

        Read(folder.Path, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldStartWith("<Project Sdk=\"Aspire.AppHost.Sdk/17.0.2\">");
        Read(folder.Path, "Directory.Packages.props").ShouldContain("""Include="Aspire.Hosting.Testing" Version="17.0.2" """.TrimEnd());
        Read(folder.Path, "Directory.Packages.props").ShouldContain("""Include="Aspire.Hosting.RabbitMQ" Version="17.0.2" """.TrimEnd());
    }

    [Fact]
    public void The_template_uses_the_aspire_version_of_the_newest_upgrade_rule()
    {
        var sdk = UpgradeRules.All.OrderBy(r => System.Version.Parse(r.Version)).SelectMany(r => r.Packages ?? []).Last(p => p.Id == "Aspire.AppHost.Sdk").Version;
        var root = Path.Combine(Dotnet.RepositoryRoot(), "templates", "Coworkee.Templates", "content", "CoworkeeApp");

        File.ReadAllText(Path.Combine(root, "src", "MyApp.AppHost", "MyApp.AppHost.csproj")).ShouldStartWith($"<Project Sdk=\"Aspire.AppHost.Sdk/{sdk}\">");
        File.ReadAllText(Path.Combine(root, "Directory.Packages.props")).ShouldContain($"""Include="Aspire.Hosting.Testing" Version="{sdk}" """.TrimEnd());
    }

    [Fact]
    public void Update_to_0_1_20_points_at_the_hand_wired_rabbitmq_and_own_status_sections()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.AppHost/AppHost.cs"), "var rabbitMq = builder.AddRabbitMQ(\"rabbitmq\");");
        File.WriteAllText(folder.File("src/Shop.AppHost/Shop.AppHost.csproj"), "<PackageReference Include=\"Aspire.Hosting.RabbitMQ\" />");
        File.WriteAllText(folder.File("src/Other.AppHost/AppHost.cs"), "options.UseRabbitMq(); // was builder.AddRabbitMQ(\"rabbitmq\")");
        File.WriteAllText(folder.File("src/Shop.Catalog/StockStatus.cs"), "return new SystemStatusSection(\"stock\", \"Stock\", entries);");

        var rule = UpgradeRules.Between("0.1.19", "0.1.20").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("options.UseRabbitMq()"));
        rule.Breaking!.ShouldContain(b => b.Contains("Coworkee:Services:{name}:Title"));
        rule.Breaking!.ShouldContain(b => b.Contains("coworkee add redisCommander"));
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.AppHost/AppHost.cs", "src/Shop.AppHost/Shop.AppHost.csproj", "src/Shop.Catalog/StockStatus.cs"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_20_points_at_own_sign_in_and_registration_views_without_the_captcha()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/Login.cshtml"), "<form method=\"post\"><input asp-for=\"Input.Password\" /></form>");
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/Register.cshtml"), "<form method=\"post\" asp-page=\"Register\"></form>");
        File.WriteAllText(folder.File("src/Other.Auth/Pages/Account/Login.cshtml"), "<input asp-for=\"Input.Password\" /><partial name=\"_Captcha\" model=\"captcha\" />");
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/ResetPassword.cshtml"), "<input asp-for=\"Input.Password\" />");

        var rule = UpgradeRules.Between("0.1.19", "0.1.20").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("Coworkee:Captcha:Disabled"));
        rule.Manual!.Where(m => m.Text.Contains("_Captcha")).SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.Auth/Pages/Account/Login.cshtml", "src/Shop.Auth/Pages/Account/Register.cshtml"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_20_points_at_the_api_docs_changes()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Web.Client/Program.cs"), "menu.Hide(\"/swagger\");");
        File.WriteAllText(folder.File("tests/Shop.Tests/FakeApi.cs"), "internal sealed class FakeApi : IDisposable, ICoworkeeApi");
        File.WriteAllText(folder.File("src/Shop.AirWorks/ClientApp/src/orders.ts"), "await fetch('/odata/Orders', { method: 'POST' });");
        File.WriteAllText(folder.File("src/Shop.Api/Shop.Api.csproj"), "<CoworkeePackage Include=\"Coworkee.Developer\" />");
        File.WriteAllText(folder.File("src/Shop.Web.Client/Api/OwnApi.cs"), "public sealed class OwnApi(ICoworkeeApi api)");

        var rule = UpgradeRules.Between("0.1.19", "0.1.20").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("/api-docs instead of /swagger"));
        rule.Breaking!.ShouldContain(b => b.Contains("X-CSRF: 1") && b.Contains("/odata"));
        rule.Breaking!.ShouldContain(b => b.Contains("names only a path in servers"));
        rule.Breaking!.ShouldContain(b => b.Contains("GetApiDocsAsync"));
        rule.Breaking!.ShouldContain(b => b.Contains("GHSA-rm89-rhwj-9j92"));
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.Web.Client/Program.cs", "tests/Shop.Tests/FakeApi.cs", "src/Shop.AirWorks/ClientApp/src/orders.ts", "src/Shop.Api/Shop.Api.csproj"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_21_points_at_apps_using_the_cms_and_direct_callers_of_the_key_ring()
    {
        // the template's Directory.Packages.props lists Coworkee.Cms in every app; only a project reference means the app uses it
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Directory.Packages.props"), """<PackageVersion Include="Coworkee.Cms" Version="$(CoworkeeVersion)" />""");
        File.WriteAllText(folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj"), """<CoworkeePackage Include="Coworkee.Cms" />""");
        File.WriteAllText(folder.File("src/Shop.Web.Client/Shop.Web.Client.csproj"), """<CoworkeePackage Include="Coworkee.Client.Blazor.Cms" />""");
        File.WriteAllText(folder.File("src/Shop.Migrations/Program.cs"), "DataProtectionKeyRing.EnsureCurrentKey(host.Services);");
        File.WriteAllText(folder.File("src/Shop.Api/Program.cs"), "await DataProtectionKeyRing.EnsureCurrentKeyAsync(app.Services);");

        var rule = UpgradeRules.Between("0.1.20", "0.1.21").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("NavIcons.Safe") && b.Contains("fallback"));
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.Infrastructure/Shop.Infrastructure.csproj", "src/Shop.Migrations/Program.cs"], ignoreOrder: true);

        using var withoutCms = new TempFolder();
        File.WriteAllText(withoutCms.File("Directory.Packages.props"), """<PackageVersion Include="Coworkee.Cms" Version="$(CoworkeeVersion)" />""");
        File.WriteAllText(withoutCms.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj"), """<CoworkeePackage Include="Coworkee.Chat" />""");
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(withoutCms.Path, m)).ShouldBeEmpty();
    }

    [Fact]
    public void Update_to_0_1_53_writes_the_open_mode_for_new_tab_and_points_at_the_rest()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Web.Client/ShopFooter.cs"), "new FooterLink(\"Status\", \"https://status.test\", 1, NewTab: true); var l = new HeaderLink(\"A\", \"i\") { NewTab = true };");
        File.WriteAllText(folder.File("src/Shop.Web.Client/Menu.cs"), "if (entry.NewTab) { }");
        File.WriteAllText(folder.File("tests/Shop.Tests/PageTests.cs"), "Services.AddScoped<Navigation.NavigationBadges>();");
        File.WriteAllText(folder.File("tests/Shop.Tests/DoneTests.cs"), "Services.AddScoped<Navigation.NavigationBadges>(); Services.AddScoped<Navigation.VisibleNavigation>();");

        var rule = UpgradeRules.Between("0.1.52", "0.1.53").ShouldHaveSingleItem();
        UpgradeRules.Apply(folder.Path, [rule], dryRun: false);

        Read(folder.Path, "src/Shop.Web.Client/ShopFooter.cs").ShouldBe(
            "new FooterLink(\"Status\", \"https://status.test\", 1, OpenMode: Coworkee.Contracts.Settings.NavOpenMode.Standalone); var l = new HeaderLink(\"A\", \"i\") { OpenMode = Coworkee.Contracts.Settings.NavOpenMode.Standalone };");
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File).Distinct()
            .ShouldBe(["src/Shop.Web.Client/Menu.cs", "src/Shop.Web.Client/ShopFooter.cs", "tests/Shop.Tests/PageTests.cs"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_58_asks_for_the_sign_in_providers_migration_and_points_at_hand_built_setting_writers_and_own_login_pages()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("tests/Shop.Tests/SettingsTests.cs"), "var writer = new SettingWriter(db, definitions, protector);");
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/Login.cshtml"), "@foreach (var (scheme, name) in Model.Providers) { }");
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/Register.cshtml.cs"), "Input = ExternalSignIn.Prefill(login, returnUrl);");
        File.WriteAllText(folder.File("src/Shop.Api/Program.cs"), "app.Run();");

        var rule = UpgradeRules.Between("0.1.57", "0.1.58").ShouldHaveSingleItem();

        rule.NeedsMigration.ShouldBeTrue();
        rule.Breaking!.ShouldContain(b => b.Contains("cw.SignInProviders"));
        rule.Breaking!.ShouldContain(b => b.Contains("/api/v1/identity/sign-in-providers"));
        rule.Manual!.SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["tests/Shop.Tests/SettingsTests.cs", "src/Shop.Auth/Pages/Account/Login.cshtml", "src/Shop.Auth/Pages/Account/Register.cshtml.cs"], ignoreOrder: true);
    }

    [Fact]
    public void Update_to_0_1_58_names_the_user_fields_migration_and_points_at_own_registration_steps()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/_RegisterProfile.cshtml"), "<input asp-for=\"Input.FirstName\" />");
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/Login.cshtml"), "<input asp-for=\"Input.Email\" />");

        var rule = UpgradeRules.Between("0.1.57", "0.1.58").ShouldHaveSingleItem();

        rule.NeedsMigration.ShouldBeTrue();
        rule.Breaking!.ShouldContain(b => b.Contains("cw.UserFields") && b.Contains("Users.Properties"));
        rule.Breaking!.ShouldContain(b => b.Contains("/api/v1/identity/user-fields"));
        rule.Breaking!.ShouldContain(b => b.Contains("yyyy-MM-dd"));
        rule.Manual!.Where(m => m.Text.Contains("_UserFields")).SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File)
            .ShouldBe(["src/Shop.Auth/Pages/Account/_RegisterProfile.cshtml"]);
    }

    [Fact]
    public void Update_to_0_1_58_points_at_calls_of_the_changed_registration_helpers()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Auth/Pages/Account/Register.cshtml.cs"), "var steps = RegistrationSteps.For(options, hasRoles);");
        File.WriteAllText(folder.File("tests/Shop.Tests/RegistrationTests.cs"), "AccountRegistration.NeedsCompletion(options, false, \"Ada\", null).ShouldBeTrue();");
        File.WriteAllText(folder.File("src/Shop.Auth/Other.cs"), "var title = RegistrationSteps.Title(step);");

        var rule = UpgradeRules.Between("0.1.57", "0.1.58").ShouldHaveSingleItem();

        rule.Breaking!.ShouldContain(b => b.Contains("AccountRegistration.NeedsCompletion") && b.Contains("RegistrationSteps.For"));
        rule.Manual!.Where(m => m.Text.Contains("RegistrationSteps.For")).SelectMany(m => UpgradeRules.Manual(folder.Path, m)).Select(h => h.File).Order(StringComparer.Ordinal)
            .ShouldBe(["src/Shop.Auth/Pages/Account/Register.cshtml.cs", "tests/Shop.Tests/RegistrationTests.cs"]);
    }

    private static string Read(string root, string path) => File.ReadAllText(Path.Combine(root, path));
}
