using Coworkee.Cli.Apps;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class TemplateOptionTests(TemplateFixture template)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Webhooks_bring_their_module_and_let_every_entity_of_the_app_send_events_with_settings_for_the_admins()
    {
        var app = await template.CreateAsync("webhooks", "--webhooks", "true");
        var plain = await template.CreateAsync("no-webhooks");

        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Webhooks\"");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Webhooks.CoworkeeWebhooksModule)");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("webhooks.AddAllEntities().WithAdminUI()");
        Read(app, "src/Shop.Catalog/CatalogModule.cs").ShouldNotContain("Webhooks");
        Read(app, "src/Shop.Catalog/Shop.Catalog.csproj").ShouldNotContain("Coworkee.Webhooks");
        Read(plain, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldNotContain("Webhooks");
        Read(plain, "src/Shop.Catalog/CatalogModule.cs").ShouldNotContain("Webhooks");
        Read(plain, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldNotContain("Coworkee.Webhooks");
    }

    [Fact]
    public async Task Alerts_bring_their_module_with_every_entity_of_the_app_and_need_the_notifications()
    {
        var app = await template.CreateAsync("alerts", "--alerts", "true");
        var silent = await template.CreateAsync("alerts-silent", "--alerts", "true", "--notifications", "false");

        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Alerts\"");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Alerts.CoworkeeAlertsModule)");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("alerts.AddAllEntities()");
        Read(silent, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldNotContain("Alerts");
        Read(silent, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldNotContain("Coworkee.Alerts");
    }

    [Fact]
    public async Task Pdf_is_off_by_default_and_brings_the_module_and_a_new_initial_migration()
    {
        var app = await template.CreateAsync("pdf", "--pdf", "true");
        var plain = await template.CreateAsync("no-pdf");

        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Pdf\"");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Pdf.CoworkeePdfModule)");
        // the app host adds Gotenberg for the services with the module by itself
        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("Gotenberg");
        // the shipped Initial migration has no table for PDF templates: coworkee new adds Initial with it after the restore
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        Read(plain, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldNotContain("Coworkee.Pdf");
        Read(plain, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldNotContain("Pdf");
    }

    [Fact]
    public async Task Cms_is_off_by_default_and_brings_the_module_the_client_pages_and_their_routes_next_to_the_reports()
    {
        var app = await template.CreateAsync("cms", "--cms", "true");
        var plain = await template.CreateAsync("no-cms");

        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Cms\"");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Cms.CoworkeeCmsModule)");
        Read(app, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("\"Coworkee.Client.Blazor.Cms\"");
        Read(app, "src/Shop.Web.Client/Program.cs").ShouldContain("builder.Services.AddCoworkeeCms(baseAddress);");
        Read(app, "src/Shop.Web.Client/Routes.razor").ShouldContain("typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly");
        // the shipped Initial migration has no CMS tables: the template leaves it out and coworkee new adds Initial with them after the restore
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        var solution = Solution.Find(app);
        NewCommand.MigrationName(solution, AppState.Read(solution).Spec).ShouldBe("Initial");
        var plainSolution = Solution.Find(plain);
        NewCommand.MigrationName(plainSolution, AppState.Read(plainSolution).Spec).ShouldBeNull();
        foreach (var file in new[] { "src/Shop.Infrastructure/Shop.Infrastructure.csproj", "src/Shop.Web.Client/Program.cs", "src/Shop.Web.Client/Routes.razor", "src/Shop.Web/Program.cs" })
        {
            Read(plain, file).ShouldNotContain("Cms");
        }

        Directory.Exists(Path.Combine(plain, "src/Shop.Infrastructure/Migrations")).ShouldBeTrue();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Dynamic_entities_is_off_by_default_needs_the_files_and_brings_its_packages_module_client_and_assembly()
    {
        var app = await template.CreateAsync("dynamic", "--dynamicEntities", "true", "--files", "true");
        // without the files its module builds on, the option is left out
        var plain = await template.CreateAsync("no-dynamic", "--dynamicEntities", "true");

        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.DynamicEntities\"");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.DynamicEntities.CoworkeeDynamicEntitiesModule)");
        Read(app, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("\"Coworkee.Client.Blazor.DynamicEntities\"");
        Read(app, "src/Shop.Web.Client/Program.cs").ShouldContain("builder.Services.AddCoworkeeDynamicEntities(baseAddress);");
        Read(app, "src/Shop.Web.Client/Routes.razor").ShouldContain("typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly");
        // the shipped Initial migration has no schema tables: coworkee new adds Initial with them after the restore
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        var solution = Solution.Find(app);
        NewCommand.MigrationName(solution, AppState.Read(solution).Spec).ShouldBe("Initial");
        foreach (var file in new[] { "src/Shop.Infrastructure/Shop.Infrastructure.csproj", "src/Shop.Infrastructure/ShopDatabaseModule.cs", "src/Shop.Web.Client/Shop.Web.Client.csproj", "src/Shop.Web.Client/Program.cs", "src/Shop.Web.Client/Routes.razor" })
        {
            Read(plain, file).ShouldNotContain("DynamicEntities");
        }

        Directory.Exists(Path.Combine(plain, "src/Shop.Infrastructure/Migrations")).ShouldBeTrue();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task External_apis_is_off_by_default_and_brings_its_packages_module_client_and_assembly()
    {
        var app = await template.CreateAsync("external-apis", "--externalApis", "true");
        var plain = await template.CreateAsync("no-external-apis");

        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.ExternalApis\"");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.ExternalApis.CoworkeeExternalApisModule)");
        Read(app, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("\"Coworkee.Client.Blazor.ExternalApis\"");
        Read(app, "src/Shop.Web.Client/Program.cs").ShouldContain("builder.Services.AddCoworkeeExternalApis(baseAddress);");
        Read(app, "src/Shop.Web.Client/Routes.razor").ShouldContain("typeof(Coworkee.Client.Blazor.ExternalApis.ExternalApisClientExtensions).Assembly");
        // the shipped Initial migration has no tables of external APIs: coworkee new adds Initial with them after the restore
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        foreach (var file in new[] { "src/Shop.Infrastructure/Shop.Infrastructure.csproj", "src/Shop.Infrastructure/ShopDatabaseModule.cs", "src/Shop.Web.Client/Shop.Web.Client.csproj", "src/Shop.Web.Client/Program.cs", "src/Shop.Web.Client/Routes.razor" })
        {
            Read(plain, file).ShouldNotContain("ExternalApis");
        }

        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task The_demo_schemas_come_only_with_samples_and_the_option()
    {
        var demo = await template.CreateAsync("dynamic-demo", "--dynamicEntities", "true", "--files", "true");
        var bare = await template.CreateAsync("dynamic-bare", "--dynamicEntities", "true", "--files", "true", "--samples", "false");
        var none = await template.CreateAsync("dynamic-none");

        Read(demo, "src/Shop.Infrastructure/DemoSchemas.cs").ShouldContain(".Schema(\"DemoMove\"");
        // a value list with a rate per period, a formula reading it and a time series
        Read(demo, "src/Shop.Infrastructure/DemoSchemas.cs").ShouldContain(".ValueList(\"MoveTypes\"");
        Read(demo, "src/Shop.Infrastructure/DemoSchemas.cs").ShouldContain(".Formula(\"round({Volume} * {Type.Rate}, 2)\")");
        Read(demo, "src/Shop.Infrastructure/DemoSchemas.cs").ShouldContain("s.TimeSeries(\"Revenue\", \"Since\", \"Until\")");
        // every German title has an English one beside it: English users read titles, not property names
        Read(demo, "src/Shop.Infrastructure/DemoSchemas.cs").Split('\n').Where(l => l.Contains(".Title(\"de\"")).ShouldAllBe(l => l.Contains(".Title(\"en\""));
        Read(demo, "src/Shop.Migrations/DemoRecords.cs").ShouldContain("DynamicValueListBuilder.ValueId(\"MoveTypes\", type)");
        Read(demo, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("context.Services.AddDemoSchemas();");
        Read(demo, "src/Shop.Migrations/DemoRecords.cs").ShouldContain("dynamicEntities.Set(\"DemoMoves\")");
        Read(demo, "src/Shop.Migrations/DemoSeed.cs").ShouldContain("DynamicEntitiesPermissions.View(\"DemoCustomer\")");
        File.Exists(Path.Combine(demo, "tests/Shop.Api.Tests/DemoSchemaTests.cs")).ShouldBeTrue();
        foreach (var app in new[] { bare, none })
        {
            File.Exists(Path.Combine(app, "src/Shop.Infrastructure/DemoSchemas.cs")).ShouldBeFalse();
            File.Exists(Path.Combine(app, "src/Shop.Migrations/DemoRecords.cs")).ShouldBeFalse();
            File.Exists(Path.Combine(app, "tests/Shop.Api.Tests/DemoSchemaTests.cs")).ShouldBeFalse();
            Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldNotContain("DemoSchemas");
        }

        Read(bare, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("CoworkeeDynamicEntitiesModule");
        TemplateTests.ShouldHaveNoLeftovers(demo);
    }

    // one list in Routes.razor, a line per client package; the web host maps the same list
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public async Task Additional_assemblies_are_right_for_every_combination_of_client_packages(bool reports, bool cms, bool dynamicEntities)
    {
        var app = await template.CreateAsync($"assemblies-{reports}-{cms}-{dynamicEntities}".ToLowerInvariant(),
            "--reports", reports ? "true" : "false", "--cms", cms ? "true" : "false", "--dynamicEntities", dynamicEntities ? "true" : "false", "--files", "true");

        var routes = Read(app, "src/Shop.Web.Client/Routes.razor");
        var listed = System.Text.RegularExpressions.Regex.Matches(routes, @"^\s+typeof\(Coworkee\.Client\.Blazor\.([\w.]+)\)\.Assembly,\r?$", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToArray();
        string[] expected = ["CoworkeeClientOptions", .. reports ? ["Reporting.ReportingOptions"] : Array.Empty<string>(), .. cms ? ["Cms.CmsOptions"] : Array.Empty<string>(),
            .. dynamicEntities ? ["DynamicEntities.DynamicEntitiesClientExtensions"] : Array.Empty<string>()];
        listed.ShouldBe(expected);
        routes.ShouldContain("AdditionalAssemblies=\"Assemblies\"");
        Read(app, "src/Shop.Web/Program.cs").ShouldContain(".AddAdditionalAssemblies([typeof(Shop.Web.Client._Imports).Assembly, .. Shop.Web.Client.Routes.Assemblies]);");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task An_app_with_cms_gets_an_initial_migration_with_the_cms_tables_that_covers_the_model()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        var app = await template.CreateAsync("cms-build", "--samples", "false", "--cms", "true");
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");
        await Dotnet.RunAsync(app, "restore", "Shop.slnx");
        var solution = Solution.Find(app);

        // what coworkee new runs after the restore
        await Dotnet.RunAsync(app, MigrationsCommand.AddArgs(solution, NewCommand.MigrationName(solution, AppState.Read(solution).Spec)!)[1..]);

        var migration = File.ReadAllText(Directory.EnumerateFiles(Path.Combine(app, "src/Shop.Infrastructure/Migrations"), "*_Initial.cs").Single());
        migration.ShouldContain("\"CmsPages\"");
        migration.ShouldContain("\"CmsPageVersions\"");
        await Dotnet.RunAsync(app, "build", "Shop.slnx");
        await Dotnet.RunAsync(app, "test", "--project", "tests/Shop.Migrations.Tests", "--no-build", "--filter-class", "Shop.Migrations.Tests.ModelTests");
    }

    [Fact]
    public async Task Api_docs_options_go_into_the_api_settings_and_the_portal_brings_its_module_and_audit_lines()
    {
        var app = await template.CreateAsync("apidocs", "--samples", "false", "--apiDocs", "scalar,redoc", "--apiDocsDefault", "redoc", "--developerPortal", "true");
        var uis = await template.CreateAsync("apidocs-uis", "--samples", "false", "--apiDocs", "swagger,scalar");
        var scalar = await template.CreateAsync("apidocs-scalar", "--samples", "false", "--apiDocs", "scalar");
        var plain = await template.CreateAsync("apidocs-plain", "--samples", "false");

        OpenApi(app).ShouldBe(("scalar,redoc", "redoc", true));
        // without a default the API takes the first of the UIs (ApiDocsOptions): no DefaultUi is written
        OpenApi(uis).ShouldBe(("swagger,scalar", null, false));
        OpenApi(scalar).ShouldBe(("scalar", null, false));
        OpenApi(plain).ShouldBe((null, null, null));
        Read(app, "src/Shop.Api/Shop.Api.csproj").ShouldContain("\"Coworkee.Developer\"");
        Read(app, "src/Shop.Api/ShopApiModule.cs").ShouldContain("typeof(Coworkee.Developer.CoworkeeDeveloperModule)");
        Read(app, "Directory.Build.props").ShouldContain("GHSA-rm89-rhwj-9j92");
        Read(app, "Directory.Build.props").ShouldContain("GHSA-6gw6-rv2g-25mg");
        foreach (var file in new[] { "src/Shop.Api/Shop.Api.csproj", "src/Shop.Api/ShopApiModule.cs", "Directory.Build.props" })
        {
            Read(plain, file).ShouldNotContain("Developer");
            Read(plain, file).ShouldNotContain("GHSA-rm89");
        }

        var inferred = SpecOptions.Resolve(ExistingApp.Infer(app));
        (inferred["apiDocs"], inferred["apiDocsDefault"], inferred["developerPortal"]).ShouldBe(("scalar,redoc", "redoc", "true"));
        SpecOptions.Resolve(ExistingApp.Infer(plain))["apiDocs"].ShouldBeNull();
        TemplateTests.ShouldHaveNoLeftovers(app);
        TemplateTests.ShouldHaveNoLeftovers(plain);
    }

    // Coworkee:OpenApi of the api's appsettings.json: Uis, DefaultUi, Portal
    private static (string? Uis, string? DefaultUi, bool? Portal) OpenApi(string app)
    {
        using var settings = System.Text.Json.JsonDocument.Parse(Read(app, "src/Shop.Api/appsettings.json"));
        if (!settings.RootElement.GetProperty("Coworkee").TryGetProperty("OpenApi", out var openApi))
        {
            return (null, null, null);
        }

        return (openApi.TryGetProperty("Uis", out var uis) ? uis.GetString() : null, openApi.TryGetProperty("DefaultUi", out var ui) ? ui.GetString() : null,
            openApi.TryGetProperty("Portal", out var portal) ? portal.GetBoolean() : null);
    }

    [Fact]
    public async Task Social_opts_the_sample_products_in_and_shows_them_in_the_product_rows()
    {
        var app = await template.CreateAsync("social", "--social", "true");
        var plain = await template.CreateAsync("no-social");

        Read(app, "src/Shop.Catalog/Shop.Catalog.csproj").ShouldContain("\"Coworkee.Social\"");
        Read(app, "src/Shop.Catalog/CatalogModule.cs").ShouldContain(".Ratings<Product>(\"Products\")");
        Read(app, "src/Shop.Web.Client/Pages/Catalog/Products.razor").ShouldContain("<CoworkeeSocial EntityType=\"Products\"");
        Read(app, "src/Shop.Migrations/DemoSeed.cs").ShouldContain("SocialPermissions.Comments.Create");
        Read(plain, "src/Shop.Catalog/CatalogModule.cs").ShouldNotContain("Social");
        Read(plain, "src/Shop.Web.Client/Pages/Catalog/Products.razor").ShouldNotContain("CoworkeeSocial");
        Read(plain, "src/Shop.Migrations/DemoSeed.cs").ShouldNotContain("SocialPermissions");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Modules_switch_off_and_on_with_their_packages_wiring_and_app_host_resources()
    {
        var app = await template.CreateAsync("modules", "--samples", "false", "--chat", "false", "--ai", "false", "--mcp", "false", "--backup", "false", "--notifications", "false", "--auditing", "false",
            "--files", "true", "--features", "true", "--social", "true", "--extendedAttributes", "true", "--elasticsearch", "true", "--eventBus", "rabbitMq", "--storage", "azureBlob", "--clientEntities", "true");

        var infrastructure = Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj");
        foreach (var off in new[] { "Chat", "Ai", "Backup", "Notifications", "Auditing" })
        {
            infrastructure.ShouldNotContain($"\"Coworkee.{off}\"");
        }

        foreach (var on in new[] { "Files", "Features", "Social", "ExtendedAttributes", "Search.Elasticsearch", "EventBus.RabbitMq" })
        {
            infrastructure.ShouldContain($"\"Coworkee.{on}\"");
        }

        var database = Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs");
        database.ShouldContain("typeof(Coworkee.Files.CoworkeeFilesModule)");
        database.ShouldContain("typeof(Coworkee.EventBus.RabbitMq.CoworkeeRabbitMqEventBusModule)");
        database.ShouldNotContain("Chat");
        database.ShouldNotContain("Auditing");
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        Read(app, "README.md").ShouldContain("coworkee migrations add Initial");
        var appHost = Read(app, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.UseRabbitMq();");
        appHost.ShouldNotContain("AddRabbitMQ");
        appHost.ShouldContain("AddAzureStorage(\"storage\").RunAsEmulator()");
        // Coworkee.Aspire brings the RabbitMQ hosting along
        Read(app, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldNotContain("Aspire.Hosting.RabbitMQ");
        Read(app, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("Coworkee.Client.Blazor.ClientEntities");
        Read(app, "src/Shop.Web.Client/Program.cs").ShouldContain("builder.Services.AddCoworkeeClientEntities();");
        Read(app, "src/Shop.Web.Client/Navigation/ShopNavigation.cs").ShouldNotContain("/chat");
        Read(app, "src/Shop.Migrations/DemoSeed.cs").ShouldNotContain("ChatPermissions");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Workflows_bring_the_module_and_the_product_approval_and_elsa_the_api_with_a_sample_workflow()
    {
        var off = await template.CreateAsync("workflows-off");
        Read(off, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldNotContain("Coworkee.Workflows");
        Read(off, "src/Shop.Catalog/CatalogModule.cs").ShouldNotContain("AddProductApproval");
        Read(off, "src/Shop.Web.Client/Pages/Catalog/Products.razor").ShouldNotContain("CoworkeeWorkflowColumn");
        File.Exists(Path.Combine(off, "src/Shop.Catalog/Features/Products/ProductApproval.cs")).ShouldBeFalse();
        Directory.Exists(Path.Combine(off, "src/Shop.Api/Workflows")).ShouldBeFalse();

        var on = await template.CreateAsync("workflows-elsa", "--workflows", "true", "--elsa", "true");
        Read(on, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Workflows\"");
        Read(on, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Workflows.CoworkeeWorkflowsModule)");
        Read(on, "src/Shop.Catalog/CatalogModule.cs").ShouldContain("context.Services.AddProductApproval();");
        Read(on, "src/Shop.Web.Client/Pages/Catalog/Products.razor").ShouldContain("<CoworkeeWorkflowColumn T=\"ProductDto\" EntityType=\"Products\"");
        Read(on, "src/Shop.Migrations/DemoSeed.cs").ShouldContain("WorkflowPermissions.View, WorkflowPermissions.Transition");
        Read(on, "src/Shop.Api/Shop.Api.csproj").ShouldContain("\"Coworkee.Workflows.Elsa\"");
        Read(on, "src/Shop.Api/ShopApiModule.cs").ShouldContain("typeof(Coworkee.Workflows.Elsa.CoworkeeWorkflowsElsaModule)");
        Read(on, "src/Shop.Api/ShopApiModule.cs").ShouldContain("AddWorkflow<Workflows.ProductApprovedWorkflow>()");
        Read(on, "src/Shop.Api/ShopApiModule.cs").ShouldContain("elsa.Watch<Catalog.Domain.Product>(\"Products\").Watch<Catalog.Domain.Brand>(\"Brands\")");
        Directory.Exists(Path.Combine(on, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        Directory.Exists(Path.Combine(on, "src/Shop.ElsaStudio")).ShouldBeFalse();
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("AddElsaStudio");
        TemplateTests.ShouldHaveNoLeftovers(on);

        var studio = await template.CreateAsync("workflows-elsa-studio", "--workflows", "true", "--elsa", "true", "--elsaStudio", "true");
        Read(studio, "src/Shop.ElsaStudio/Shop.ElsaStudio.csproj").ShouldContain("\"Coworkee.Workflows.Elsa.Studio\"");
        Read(studio, "src/Shop.ElsaStudio/Program.cs").ShouldContain("builder.AddCoworkeeElsaStudio();");
        Read(studio, "src/Shop.AppHost/AppHost.cs").ShouldContain("app.AddElsaStudio<Projects.Shop_ElsaStudio>();");
        Read(studio, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldContain("Shop.ElsaStudio.csproj");
        Read(studio, "Shop.slnx").ShouldContain("src/Shop.ElsaStudio/Shop.ElsaStudio.csproj");
        Read(studio, "Directory.Packages.props").ShouldContain("\"Coworkee.Workflows.Elsa.Studio\"");
        TemplateTests.ShouldHaveNoLeftovers(studio);

        var studioWithoutElsa = await template.CreateAsync("studio-without-elsa", "--workflows", "true", "--elsaStudio", "true");
        Directory.Exists(Path.Combine(studioWithoutElsa, "src/Shop.ElsaStudio")).ShouldBeFalse();

        var builtIn = await template.CreateAsync("workflows-only", "--workflows", "true");
        Read(builtIn, "src/Shop.Api/Shop.Api.csproj").ShouldNotContain("Elsa");
        Directory.Exists(Path.Combine(builtIn, "src/Shop.Api/Workflows")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("sqlServer", "options.UseSqlServer();", "DatabaseProviders.SqlServer", true)]
    [InlineData("sqlite", "options.UseSqlite();", "DatabaseProviders.Sqlite", false)]
    public async Task Database_reaches_the_app_host_and_the_infrastructure_without_the_postgres_migration_and_backups_only_with_sql_server(
        string database, string appHostCall, string provider, bool backups)
    {
        var app = await template.CreateAsync($"db-{database}", "--database", database);

        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain(appHostCall);
        Read(app, "src/Shop.Infrastructure/ShopInfrastructureModule.cs").ShouldContain($"public const string DatabaseProvider = {provider};");
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").Contains("\"Coworkee.Backup\"", StringComparison.Ordinal).ShouldBe(backups);
        Read(app, "src/Shop.Web.Client/Navigation/ShopNavigation.cs").Contains("/admin/backups", StringComparison.Ordinal).ShouldBe(backups);
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Samples_without_ai_leave_out_the_ai_tests_and_the_migration_stays_only_with_the_shipped_modules()
    {
        var app = await template.CreateAsync("no-ai", "--ai", "false", "--mcp", "false");

        File.Exists(Path.Combine(app, "tests/Shop.Api.Tests/AiToolTests.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(app, "tests/Shop.Api.Tests/CatalogTests.cs")).ShouldBeTrue();
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeFalse();
        Directory.Exists(Path.Combine(await template.CreateAsync("samples-attributes", "--extendedAttributes", "true"), "src/Shop.Infrastructure/Migrations")).ShouldBeTrue();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task The_mcp_server_and_the_self_registration_of_its_clients_come_without_the_assistant()
    {
        var mcp = await template.CreateAsync("mcp-only", "--samples", "false", "--ai", "false");
        Read(mcp, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Ai\"");
        Read(mcp, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Ai.CoworkeeAiModule)");
        var appHost = Read(mcp, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldNotContain("Ai.Provider");
        appHost.ShouldContain("app.AddAuthServer<Projects.Shop_Auth>().WithSetting(s => s.Coworkee.Auth.DynamicRegistration.Enabled, true);");
        appHost.ShouldContain("using Coworkee.Aspire.Settings;");
        var inferred = SpecOptions.Resolve(ExistingApp.Infer(mcp));
        (inferred["ai"], inferred["mcp"], inferred["dynamicRegistration"]).ShouldBe(("false", "true", "true"));
        TemplateTests.ShouldHaveNoLeftovers(mcp);

        var manual = await template.CreateAsync("mcp-manual", "--samples", "false", "--dynamicRegistration", "false");
        Read(manual, "src/Shop.AppHost/AppHost.cs").ShouldContain("app.AddAuthServer<Projects.Shop_Auth>();");
        Read(manual, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("DynamicRegistration");

        // the assistant without the MCP server: /mcp lists no tools until an administrator switches it on
        var assistant = await template.CreateAsync("ai-no-mcp", "--samples", "false", "--mcp", "false");
        appHost = Read(assistant, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("Defaults[\"Mcp.Enabled\"], false");
        appHost.ShouldNotContain("DynamicRegistration");
        inferred = SpecOptions.Resolve(ExistingApp.Infer(assistant));
        (inferred["ai"], inferred["mcp"], inferred["dynamicRegistration"]).ShouldBe(("true", "false", "false"));

        var neither = await template.CreateAsync("no-mcp", "--samples", "false", "--ai", "false", "--mcp", "false");
        Read(neither, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldNotContain("\"Coworkee.Ai\"");
        Read(neither, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("DynamicRegistration");
    }

    [Fact]
    public async Task Ai_provider_and_redis_reach_the_app_host_and_the_service_defaults()
    {
        var ollama = await template.CreateAsync("ai-ollama", "--samples", "false", "--aiProvider", "ollama", "--redis", "false");
        var appHost = Read(ollama, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("builder.AddOllama(\"ollama\")");
        appHost.ShouldContain("Defaults[\"Ai.Provider\"], \"ollama\")");
        appHost.ShouldContain("options.WithoutRedis();");
        Read(ollama, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldContain("CommunityToolkit.Aspire.Hosting.Ollama");
        var defaults = Read(ollama, "src/Shop.ServiceDefaults/Extensions.cs");
        defaults.ShouldNotContain("AddRedisClient");
        defaults.ShouldNotContain("http.Name"); // the AI module takes its client out of the resilience handler itself
        TemplateTests.ShouldHaveNoLeftovers(ollama);

        var azure = await template.CreateAsync("ai-azure", "--samples", "false", "--aiProvider", "azureOpenAI");
        appHost = Read(azure, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("Defaults[\"Ai.Provider\"], \"azureOpenAI\")");
        appHost.ShouldNotContain("AddOllama");
        appHost.ShouldNotContain("WithoutRedis");
        Read(azure, "src/Shop.ServiceDefaults/Extensions.cs").ShouldContain("builder.AddRedisClient(\"redis\")");
        Read(azure, "src/Shop.ServiceDefaults/Shop.ServiceDefaults.csproj").ShouldContain("Aspire.StackExchange.Redis");
        TemplateTests.ShouldHaveNoLeftovers(azure);

        var router = await template.CreateAsync("ai-router", "--samples", "false", "--aiProvider", "openRouter", "--aiModel", "openai/gpt-5", "--aiEndpoint", "https://proxy.acme.test/v1");
        appHost = Read(router, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("Defaults[\"Ai.Provider\"], \"openRouter\")");
        appHost.ShouldContain("string aiModel = \"openai/gpt-5\", aiEndpoint = \"https://proxy.acme.test/v1\";");
        appHost.ShouldContain("if (aiParameters.ContainsKey(\"ApiKey\"))");
        TemplateTests.ShouldHaveNoLeftovers(router);

        var lmStudio = await template.CreateAsync("ai-lmstudio", "--samples", "false", "--aiProvider", "lmStudio");
        appHost = Read(lmStudio, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("string aiModel = \"\", aiEndpoint = \"\";");
        appHost.ShouldContain("LM Studio serves the model");
        appHost.ShouldNotContain("AddOllama");

        var none = await template.CreateAsync("ai-none", "--samples", "false", "--ai", "false", "--aiProvider", "ollama");
        Read(none, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("Ai.Provider");
        Read(none, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldNotContain("Ollama");
        Read(none, "src/Shop.ServiceDefaults/Extensions.cs").ShouldNotContain("Coworkee.Ai");
    }

    [Fact]
    public async Task Grafana_and_webdatastudio_are_on_by_default_and_can_be_left_out()
    {
        var on = await template.CreateAsync("tools-on", "--samples", "false");
        var appHost = Read(on, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.UseGrafana();");
        appHost.ShouldContain("options.UseWebDataStudio();");
        appHost.ShouldContain("options.Administrator = new(administrator.Email, administrator.Password);");
        appHost.ShouldContain("using Shop.Migrations;");
        Read(on, "src/Shop.ServiceDefaults/Extensions.cs").ShouldContain("GRAFANA_OTLP_ENDPOINT");

        var off = await template.CreateAsync("tools-off", "--samples", "false", "--grafana", "false", "--webDataStudio", "false");
        appHost = Read(off, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldNotContain("UseGrafana");
        appHost.ShouldNotContain("UseWebDataStudio");
        appHost.ShouldNotContain("Administrator");
        appHost.ShouldNotContain("using Shop.Migrations;");
        Read(off, "LOGIN.md").ShouldNotContain("grafana");
        TemplateTests.ShouldHaveNoLeftovers(off);
    }

    [Fact]
    public async Task Signoz_is_off_by_default_and_comes_next_to_grafana_or_alone()
    {
        var off = await template.CreateAsync("signoz-off", "--samples", "false");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("UseSigNoz");
        Read(off, "LOGIN.md").ShouldNotContain("signoz");
        // the exporter waits for the setting, which only an app host with SigNoz sets
        Read(off, "src/Shop.ServiceDefaults/Extensions.cs").ShouldContain("SIGNOZ_OTLP_ENDPOINT");
        SpecOptions.Resolve(ExistingApp.Infer(off))["signoz"].ShouldBe("false");

        var both = await template.CreateAsync("signoz-both", "--samples", "false", "--signoz", "true");
        var appHost = Read(both, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.UseGrafana();");
        appHost.ShouldContain("options.UseSigNoz();");
        Read(both, "LOGIN.md").ShouldContain("*signoz-signin*");
        SignInInfo.Read(both)!.Tools.ShouldContain("SigNoz");
        SpecOptions.Resolve(ExistingApp.Infer(both))["signoz"].ShouldBe("true");

        var alone = await template.CreateAsync("signoz-alone", "--samples", "false", "--signoz", "true", "--grafana", "false", "--webDataStudio", "false");
        appHost = Read(alone, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldNotContain("UseGrafana");
        appHost.ShouldContain("options.UseSigNoz();");
        // SigNoz takes the administrator too
        appHost.ShouldContain("options.Administrator = new(administrator.Email, administrator.Password);");
        appHost.ShouldContain("using Shop.Migrations;");
        TemplateTests.ShouldHaveNoLeftovers(alone);
    }

    [Fact]
    public async Task Kibana_comes_with_the_search_only()
    {
        var on = await template.CreateAsync("kibana-on", "--samples", "false", "--elasticsearch", "true", "--kibana", "true");
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseKibana();");
        Read(on, "LOGIN.md").ShouldContain("*kibana*");
        SignInInfo.Read(on)!.Tools.ShouldContain("Kibana");

        var alone = await template.CreateAsync("kibana-alone", "--samples", "false", "--kibana", "true");
        Read(alone, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("UseKibana");
        TemplateTests.ShouldHaveNoLeftovers(alone);
    }

    [Fact]
    public async Task The_search_engine_picks_the_package_the_module_and_the_tool()
    {
        var open = await template.CreateAsync("search-open", "--samples", "false", "--elasticsearch", "true", "--searchEngine", "openSearch", "--kibana", "true");
        var openProject = Read(open, "src/Shop.Infrastructure/Shop.Infrastructure.csproj");
        openProject.ShouldContain("\"Coworkee.Search.OpenSearch\"");
        openProject.ShouldNotContain("Coworkee.Search.Elasticsearch");
        Read(open, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Search.OpenSearch.CoworkeeOpenSearchModule)");
        Read(open, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseKibana();");
        Read(open, "LOGIN.md").ShouldContain("*opensearch-dashboards*");
        SpecOptions.Resolve(ExistingApp.Infer(open))["searchEngine"].ShouldBe("openSearch");
        TemplateTests.ShouldHaveNoLeftovers(open);

        var meili = await template.CreateAsync("search-meili", "--samples", "false", "--elasticsearch", "true", "--searchEngine", "meilisearch", "--kibana", "true");
        var meiliProject = Read(meili, "src/Shop.Infrastructure/Shop.Infrastructure.csproj");
        meiliProject.ShouldContain("\"Coworkee.Search.Meilisearch\"");
        meiliProject.ShouldNotContain("Coworkee.Search.Elasticsearch");
        Read(meili, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Coworkee.Search.Meilisearch.CoworkeeMeilisearchModule)");
        Read(meili, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("UseKibana");
        var login = Read(meili, "LOGIN.md");
        login.ShouldContain("*meilisearch*");
        login.ShouldNotContain("*kibana*");
        var inferred = SpecOptions.Resolve(ExistingApp.Infer(meili));
        (inferred["elasticsearch"], inferred["searchEngine"]).ShouldBe(("true", "meilisearch"));
        TemplateTests.ShouldHaveNoLeftovers(meili);
    }

    [Fact]
    public async Task Redis_tools_come_with_redis_only_and_sign_in_at_the_auth_server()
    {
        var on = await template.CreateAsync("redistools-on", "--samples", "false", "--redisCommander", "true", "--redisInsight", "true", "--eventBus", "rabbitMq");
        var appHost = Read(on, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.UseRedisCommander();");
        appHost.ShouldContain("options.UseRedisInsight();");
        var login = Read(on, "LOGIN.md");
        login.ShouldContain("*rediscommander-signin*");
        login.ShouldContain("*redisinsight-signin*");
        login.ShouldContain("*rabbitmq*");
        SignInInfo.Read(on)!.Tools.ShouldBe(["Grafana", "WebDataStudio", "Redis Commander", "RedisInsight", "RabbitMQ"], ignoreOrder: true);
        var inferred = SpecOptions.Resolve(ExistingApp.Infer(on));
        (inferred["redisCommander"], inferred["redisInsight"]).ShouldBe(("true", "true"));
        TemplateTests.ShouldHaveNoLeftovers(on);

        var noRedis = await template.CreateAsync("redistools-noredis", "--samples", "false", "--redis", "false", "--redisCommander", "true");
        Read(noRedis, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("UseRedisCommander");
        Read(noRedis, "LOGIN.md").ShouldNotContain("rediscommander");
        SpecOptions.Resolve(ExistingApp.Infer(noRedis))["redisCommander"].ShouldBe("false");
    }

    [Fact]
    public async Task N8n_signs_in_with_the_administrator_and_brings_the_sample_workflow_with_samples_and_webhooks()
    {
        var sample = await template.CreateAsync("n8n-sample", "--n8n", "true", "--webhooks", "true", "--aiProvider", "ollama", "--grafana", "false", "--webDataStudio", "false");
        var appHost = Read(sample, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("using Nextended.Aspire.Hosting.N8n.Builders;");
        appHost.ShouldContain("options.Administrator = new(administrator.Email, administrator.Password);");
        appHost.ShouldContain("n8n.WithWorkflowsFromDirectory(Path.Combine(builder.AppHostDirectory, \"n8n\"));");
        appHost.ShouldContain("options.SendWebhooksToN8n(\"coworkee-products\", \"products.created\");");
        appHost.ShouldContain("APP_OLLAMA_MODEL");
        appHost.ShouldContain("options.WithN8nPermissions(\"Catalog.Products.View\", \"Catalog.Products.Edit\");");
        var workflow = System.Text.Json.JsonDocument.Parse(Read(sample, "src/Shop.AppHost/n8n/coworkee-products.json")).RootElement;
        workflow.GetProperty("active").GetBoolean().ShouldBeTrue();
        workflow.GetProperty("name").GetString().ShouldNotContain("COWORKEE_APP_TITLE");
        var nodes = workflow.GetProperty("nodes").EnumerateArray().ToList();
        nodes.Single(n => n.GetProperty("type").GetString() == "n8n-nodes-base.webhook").GetProperty("parameters").GetProperty("path").GetString().ShouldBe("coworkee-products");
        nodes.Single(n => n.GetProperty("name").GetString() == "Verify signature").GetProperty("parameters").GetProperty("jsCode").GetString()
            .ShouldContain("$env.APP_WEBHOOK_SECRET");
        // small models wrap the sentence in quotes: they are stripped before the description is saved
        nodes.Single(n => n.GetProperty("name").GetString() == "Write a description").GetProperty("parameters").GetProperty("jsCode").GetString()!
            .ShouldContain(".trim().replace(/^[\"'“„]+|[\"'“”]+$/g, '').trim()");
        // reads the product again before it writes the description back, both with the API credential
        var calls = nodes.Where(n => n.GetProperty("type").GetString() == "n8n-nodes-base.httpRequest").ToList();
        calls.Select(n => n.GetProperty("parameters").GetProperty("method").GetString()).ShouldBe(["GET", "PUT"]);
        calls.ShouldAllBe(n => n.GetProperty("credentials").GetProperty("httpHeaderAuth").GetProperty("id").GetString() == "coworkeeapi00001"); // CoworkeeApp.N8nApiCredentialId
        var login = Read(sample, "LOGIN.md");
        login.ShouldContain("*n8n-signin*");
        login.ShouldContain("describe new products");
        SignInInfo.Read(sample)!.Tools.ShouldContain("n8n");
        SpecOptions.Resolve(ExistingApp.Infer(sample))["n8n"].ShouldBe("true");
        TemplateTests.ShouldHaveNoLeftovers(sample);

        // without webhooks n8n comes alone, without a sample
        var plain = await template.CreateAsync("n8n-plain", "--samples", "false", "--n8n", "true");
        Read(plain, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseN8n();");
        Read(plain, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("SendWebhooksToN8n");
        File.Exists(Path.Combine(plain, "src/Shop.AppHost/n8n/coworkee-products.json")).ShouldBeFalse();
        Read(plain, "LOGIN.md").ShouldNotContain("describe new products");
        TemplateTests.ShouldHaveNoLeftovers(plain);

        var off = await template.CreateAsync("n8n-off", "--samples", "false");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("N8n");
        Read(off, "LOGIN.md").ShouldNotContain("n8n");
        SpecOptions.Resolve(ExistingApp.Infer(off))["n8n"].ShouldBe("false");
    }

    [Fact]
    public async Task Midway_comes_with_its_sign_in_line_and_is_inferred_from_the_app_host()
    {
        var on = await template.CreateAsync("midway-on", "--samples", "false", "--midway", "true");
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseMidway();");
        Read(on, "LOGIN.md").ShouldContain("- *midway*: Midway");
        SignInInfo.Read(on)!.Tools.ShouldContain("Midway");
        SpecOptions.Resolve(ExistingApp.Infer(on))["midway"].ShouldBe("true");
        TemplateTests.ShouldHaveNoLeftovers(on);

        var off = await template.CreateAsync("midway-off", "--samples", "false");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("Midway");
        Read(off, "LOGIN.md").ShouldNotContain("midway");
        SpecOptions.Resolve(ExistingApp.Infer(off))["midway"].ShouldBe("false");
    }

    [Fact]
    public async Task Uptime_kuma_comes_with_its_sign_in_line_the_administrator_and_is_inferred_from_the_app_host()
    {
        var on = await template.CreateAsync("uptimekuma-on", "--samples", "false", "--uptimeKuma", "true");
        var appHost = Read(on, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.UseUptimeKuma();");
        // Kuma's administrator is the app's
        appHost.ShouldContain("options.Administrator = new(administrator.Email, administrator.Password);");
        Read(on, "LOGIN.md").ShouldContain("- *uptimekuma-signin*: Uptime Kuma");
        Read(on, "LOGIN.md").ShouldContain("`/status/shop`");
        SignInInfo.Read(on)!.Tools.ShouldContain("Uptime Kuma");
        SpecOptions.Resolve(ExistingApp.Infer(on))["uptimeKuma"].ShouldBe("true");
        TemplateTests.ShouldHaveNoLeftovers(on);

        var off = await template.CreateAsync("uptimekuma-off", "--samples", "false");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("UptimeKuma");
        Read(off, "LOGIN.md").ShouldNotContain("uptimekuma");
        SpecOptions.Resolve(ExistingApp.Infer(off))["uptimeKuma"].ShouldBe("false");
    }

    [Fact]
    public async Task The_pdf_tools_come_with_their_sign_in_line_and_are_inferred_from_the_app_host()
    {
        var on = await template.CreateAsync("stirlingpdf-on", "--samples", "false", "--stirlingPdf", "true");
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseStirlingPdf();");
        Read(on, "LOGIN.md").ShouldContain("- *stirlingpdf-signin*: the PDF tools (Stirling-PDF)");
        Read(on, "LOGIN.md").ShouldContain("*PdfTools.Use*");
        SignInInfo.Read(on)!.Tools.ShouldContain("PDF tools");
        SpecOptions.Resolve(ExistingApp.Infer(on))["stirlingPdf"].ShouldBe("true");
        TemplateTests.ShouldHaveNoLeftovers(on);

        var off = await template.CreateAsync("stirlingpdf-off", "--samples", "false");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("StirlingPdf");
        Read(off, "LOGIN.md").ShouldNotContain("stirlingpdf");
        SpecOptions.Resolve(ExistingApp.Infer(off))["stirlingPdf"].ShouldBe("false");
    }

    [Fact]
    public async Task Sign_in_providers_add_their_calls_buttons_and_the_oauth_package_only_when_needed()
    {
        var oauth = await template.CreateAsync("signin-oauth", "--samples", "false", "--signInProviders", "google,github");
        var appHost = Read(oauth, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.UseGoogleSignIn();");
        appHost.ShouldContain("options.UseGitHubSignIn();");
        appHost.ShouldNotContain("options.UseDiscordSignIn();");
        appHost.ShouldContain("options.SignIn.ProviderButtons = Coworkee.Contracts.Theming.ProviderButtons.IconAndText;");
        // once, in the module both hosts that know the provider types depend on: the api (its admin page) and the auth server
        Read(oauth, "src/Shop.Infrastructure/ShopInfrastructureModule.cs").ShouldContain("typeof(Coworkee.Auth.OAuth.CoworkeeAuthOAuthModule)");
        Read(oauth, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldNotContain("OAuth");
        Read(oauth, "src/Shop.Auth/Program.cs").ShouldNotContain("OAuth");
        Read(oauth, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("\"Coworkee.Auth.OAuth\"");
        TemplateTests.ShouldHaveNoLeftovers(oauth);

        var google = await template.CreateAsync("signin-google", "--samples", "false", "--signInProviders", "google");
        Read(google, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseGoogleSignIn();");
        Read(google, "src/Shop.AppHost/AppHost.cs").ShouldContain("ProviderButtons.IconAndText");
        Read(google, "src/Shop.Infrastructure/ShopInfrastructureModule.cs").ShouldNotContain("OAuth");
        Read(google, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldNotContain("Coworkee.Auth.OAuth");
        TemplateTests.ShouldHaveNoLeftovers(google);
    }

    [Fact]
    public async Task Without_providers_the_app_host_is_unchanged()
    {
        var plain = await template.CreateAsync("signin-plain", "--samples", "false");

        Read(plain, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("SignIn(");
        Read(plain, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("ProviderButtons");
        Read(plain, "src/Shop.Infrastructure/ShopInfrastructureModule.cs").ShouldNotContain("OAuth");
        SpecOptions.Resolve(ExistingApp.Infer(plain))["signInProviders"].ShouldBeNull();
    }

    [Fact]
    public async Task An_existing_app_reads_its_providers_back()
    {
        var all = string.Join(',', OptionCatalog.Find("signInProviders")!.Choices!.Select(c => c.Value));
        var app = await template.CreateAsync("signin-all", "--samples", "false", "--signInProviders", all);

        SpecOptions.Resolve(ExistingApp.Infer(app))["signInProviders"].ShouldBe(all);
        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseEntraIdSignIn();");
        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseLinkedInSignIn();");
        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.UseAuth0SignIn();");
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Generated_app_with_every_sign_in_provider_builds()
    {
        var app = await template.CreateAsync("build-signin", "--signInProviders", string.Join(',', OptionCatalog.Find("signInProviders")!.Choices!.Select(c => c.Value)));

        await Dotnet.RunAsync(app, ["build", "Shop.slnx", "-p:CoworkeeReferenceMode=Project", $"-p:CoworkeeRoot={Dotnet.RepositoryRoot()}{Path.DirectorySeparatorChar}"]);
    }

    [Fact]
    public async Task Open_webui_comes_with_ollama_only()
    {
        var on = await template.CreateAsync("openwebui-on", "--samples", "false", "--aiProvider", "ollama", "--openWebUI", "true");
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldContain("app.AddOpenWebUI(ollama);");
        Read(on, "LOGIN.md").ShouldContain("*openwebui*");
        SignInInfo.Read(on)!.Tools.ShouldContain("Open WebUI");
        TemplateTests.ShouldHaveNoLeftovers(on);

        var other = await template.CreateAsync("openwebui-other", "--samples", "false", "--openWebUI", "true");
        Read(other, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("AddOpenWebUI");
        Read(other, "LOGIN.md").ShouldNotContain("openwebui");
    }

    [Fact]
    public async Task AspireUI_is_off_by_default_and_adds_the_host_the_package_and_the_sign_on_with_keycloak()
    {
        var off = await template.CreateAsync("aspireui-off", "--samples", "false", "--keycloak", "true");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("AddAspireUI");
        Read(off, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldNotContain("AspireUI");
        Read(off, "LOGIN.md").ShouldNotContain("aspireui");
        TemplateTests.ShouldHaveNoLeftovers(off);

        var plain = await template.CreateAsync("aspireui-plain", "--samples", "false", "--aspireUI", "true", "--grafana", "false", "--webDataStudio", "false");
        var appHost = Read(plain, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("using Nextended.Aspire.Hosting.AspireUI;");
        appHost.ShouldContain("var administrator = DemoUsers.All.First(u => u.IsAdmin);");
        appHost.ShouldContain("if (app.Deploys(CoworkeeTools.AspireUI))");
        appHost.ShouldContain("builder.AddAspireUI().WithCoworkee(app).WithRetrieveApi();");
        appHost.ShouldContain("options.Administrator = new(administrator.Email, administrator.Password);");
        appHost.ShouldContain("aspireUi.WithSeedFromDirectory(builder.AppHostDirectory);");
        Read(plain, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldContain("<PackageReference Include=\"Nextended.Aspire.Hosting.AspireUI\" />");
        Read(plain, "Directory.Packages.props").ShouldContain("Nextended.Aspire.Hosting.AspireUI");
        Read(plain, "LOGIN.md").ShouldContain("*aspireui*");
        SignInInfo.Read(plain)!.Tools.ShouldBe(["AspireUI"]);
        TemplateTests.ShouldHaveNoLeftovers(plain);

        var keycloak = await template.CreateAsync("aspireui-keycloak", "--samples", "false", "--aspireUI", "true", "--keycloak", "true");
        appHost = Read(keycloak, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain(".WithCoworkee(app)");
        appHost.ShouldContain("options.UseGrafana();");
        SignInInfo.Read(keycloak)!.Tools.ShouldBe(["Grafana", "WebDataStudio", "AspireUI"]);
        TemplateTests.ShouldHaveNoLeftovers(keycloak);
    }

    [Fact]
    public async Task AirWorks_is_off_by_default_and_adds_the_client_project_its_app_host_line_and_the_about_credit()
    {
        var off = await template.CreateAsync("airworks-off", "--samples", "false");
        Directory.Exists(Path.Combine(off, "src", "Shop.AirWorks")).ShouldBeFalse();
        Read(off, "Shop.slnx").ShouldNotContain("AirWorks");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("AirWorks");
        Read(off, "src/Shop.Web.Client/Program.cs").ShouldNotContain("AirWorks");
        TemplateTests.ShouldHaveNoLeftovers(off);

        var on = await template.CreateAsync("airworks-on", "--airworks", "true", "--logo", "brand.png");
        Read(on, "Shop.slnx").ShouldContain("src/Shop.AirWorks/Shop.AirWorks.csproj");
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldContain("app.AddAirWorks<Projects.Shop_AirWorks>();");
        Read(on, "src/Shop.AppHost/Shop.AppHost.csproj").ShouldContain("..\\Shop.AirWorks\\Shop.AirWorks.csproj");
        Read(on, "src/Shop.Web.Client/Program.cs").ShouldContain("AboutCredit.AirWorks(");
        Read(on, "src/Shop.AirWorks/Shop.AirWorks.csproj").ShouldContain("<CoworkeePackage Include=\"Coworkee.Bff\" />");
        var main = Read(on, "src/Shop.AirWorks/ClientApp/src/main.ts");
        main.ShouldContain("'../../../Shop.Web.Client/wwwroot/brand.png?url'");
        main.ShouldContain("entityApp({ entitySet: 'Products'");
        main.ShouldNotContain("#if");
        var package = Read(on, "src/Shop.AirWorks/ClientApp/package.json");
        package.ShouldContain("\"name\": \"shop-airworks\"");
        package.ShouldContain("file:vendor/coworkee-airworks.tgz");
        File.Exists(Path.Combine(on, "src", "Shop.AirWorks", "ClientApp", "vendor", "coworkee-client.tgz")).ShouldBeTrue();
        Read(on, "src/Shop.AirWorks/ClientApp/.npmrc").ShouldContain("allow-git=root");
        Read(on, "LOGIN.md").ShouldContain("*shop-airworks*");
        Read(on, "src/Shop.AirWorks/appsettings.json").ShouldContain("\"Launcher\": \"menu\"");
        TemplateTests.ShouldHaveNoLeftovers(on);

        var npm = await template.CreateAsync("airworks-npm", "--airworks", "true", "--airworksPackages", "npm", "--airworksLauncher", "overlay");
        Read(npm, "src/Shop.AirWorks/appsettings.json").ShouldContain("\"Launcher\": \"overlay\"");
        Read(npm, "src/Shop.AirWorks/ClientApp/package.json").ShouldContain($"\"@coworkee/airworks\": \"{template.Version}\"");
        Directory.Exists(Path.Combine(npm, "src", "Shop.AirWorks", "ClientApp", "vendor")).ShouldBeFalse();
        TemplateTests.ShouldHaveNoLeftovers(npm);

        var plain = await template.CreateAsync("airworks-plain", "--airworks", "true", "--samples", "false");
        Read(plain, "src/Shop.AirWorks/ClientApp/src/main.ts").ShouldNotContain("entityApp({");
    }

    [Fact]
    public async Task Widgets_is_off_by_default_and_adds_the_widgets_project_its_api_wiring_and_app_host_line()
    {
        var off = await template.CreateAsync("widgets-off");
        Directory.Exists(Path.Combine(off, "src", "Shop.Widgets")).ShouldBeFalse();
        Directory.Exists(Path.Combine(off, "src", "Shop.Widgets.Components")).ShouldBeFalse();
        File.Exists(Path.Combine(off, "tests", "Shop.Api.Tests", "WidgetTests.cs")).ShouldBeFalse();
        Read(off, "Shop.slnx").ShouldNotContain("Widgets");
        Read(off, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("WithWidgets");
        Read(off, "src/Shop.Api/Shop.Api.csproj").ShouldNotContain("Widgets");
        Read(off, "src/Shop.Api/ShopApiModule.cs").ShouldNotContain("Widget");
        Read(off, "README.md").ShouldNotContain("Shop.Widgets");
        Read(off, ".gitignore").ShouldNotContain("Widgets");
        TemplateTests.ShouldHaveNoLeftovers(off);

        var on = await template.CreateAsync("widgets-on", "--widgets", "true", "--workflows", "true", "--elsa", "true", "--developerPortal", "true");
        var solution = Read(on, "Shop.slnx");
        solution.ShouldContain("src/Shop.Widgets/Shop.Widgets.csproj");
        solution.ShouldContain("src/Shop.Widgets.Components/Shop.Widgets.Components.csproj");
        Read(on, "src/Shop.AppHost/AppHost.cs").ShouldContain("app.WithWidgets(api);");
        var api = Read(on, "src/Shop.Api/Shop.Api.csproj");
        api.ShouldContain("<CoworkeePackage Include=\"Coworkee.Widgets.Server\" />");
        api.ShouldContain("..\\Shop.Widgets\\Shop.Widgets.csproj");
        api.ShouldContain("..\\Shop.Widgets.Components\\Shop.Widgets.Components.csproj");
        var module = Read(on, "src/Shop.Api/ShopApiModule.cs");
        module.Split("[DependsOn").Length.ShouldBe(2);
        module.ShouldContain("typeof(CoworkeeWidgetsServerModule)");
        module.ShouldContain("typeof(Coworkee.Developer.CoworkeeDeveloperModule)");
        module.ShouldContain("AddCoworkeeWidgetsHost(WidgetCatalog.Register)");
        Read(on, "src/Shop.Widgets.Components/WidgetCatalog.cs").ShouldContain("\"shop-product\"");
        Read(on, "src/Shop.Widgets/Shop.Widgets.csproj").ShouldContain("<CoworkeeWidgetsApp>true</CoworkeeWidgetsApp>");
        Read(on, "src/Shop.Widgets/.gitignore").ShouldContain("wwwroot/css/widgets.css");
        Read(on, "README.md").ShouldContain("Shop.Widgets");
        File.Exists(Path.Combine(on, "tests", "Shop.Api.Tests", "WidgetTests.cs")).ShouldBeTrue();
        TemplateTests.ShouldHaveNoLeftovers(on);

        var plain = await template.CreateAsync("widgets-plain", "--widgets", "true", "--samples", "false");
        Read(plain, "src/Shop.Widgets.Components/WidgetCatalog.cs").ShouldNotContain("shop-product");
        Read(plain, "src/Shop.Api/ShopApiModule.cs").Split("[DependsOn").Length.ShouldBe(2);
        TemplateTests.ShouldHaveNoLeftovers(plain);
    }

    [Fact]
    public async Task Cms_and_widgets_together_wire_the_web_components_into_cms_pages()
    {
        var both = await template.CreateAsync("cms-widgets", "--cms", "true", "--widgets", "true");
        Read(both, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain(@"..\Shop.Widgets.Components\Shop.Widgets.Components.csproj");
        var program = Read(both, "src/Shop.Web.Client/Program.cs");
        program.ShouldContain("AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);");
        program.IndexOf("AddCoworkeeCmsWidgets(", StringComparison.Ordinal).ShouldBeGreaterThan(program.IndexOf("AddCoworkeeCms(", StringComparison.Ordinal));
        TemplateTests.ShouldHaveNoLeftovers(both);

        var widgetsOnly = await template.CreateAsync("widgets-only", "--widgets", "true");
        Read(widgetsOnly, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldNotContain("Shop.Widgets.Components");
        Read(widgetsOnly, "src/Shop.Web.Client/Program.cs").ShouldNotContain("AddCoworkeeCmsWidgets");
        TemplateTests.ShouldHaveNoLeftovers(widgetsOnly);

        var cmsOnly = await template.CreateAsync("cms-only", "--cms", "true");
        Read(cmsOnly, "src/Shop.Web.Client/Program.cs").ShouldNotContain("AddCoworkeeCmsWidgets");
        Read(cmsOnly, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldNotContain("Shop.Widgets.Components");
    }

    // the CMS renders the app's web components in its pages (AddCoworkeeCmsWidgets): both options together must compile. Build only: the CMS migration
    // has its own test (An_app_with_cms_gets_an_initial_migration_...), the widgets endpoints theirs (Generated_app_with_widgets_builds_and_scopes_the_css)
    [Fact]
    public async Task Generated_app_with_cms_and_widgets_builds()
    {
        var app = await template.CreateAsync("build-cms-widgets", "--cms", "true", "--widgets", "true", "--grafana", "false", "--webDataStudio", "false");

        await Dotnet.RunAsync(app, ["build", "Shop.slnx", "-p:CoworkeeReferenceMode=Project", $"-p:CoworkeeRoot={Dotnet.RepositoryRoot()}{Path.DirectorySeparatorChar}"]);

        Read(app, "src/Shop.Widgets/wwwroot/css/widgets.css").ShouldStartWith(".cw-root{all:initial");
    }

    [Fact]
    public async Task Generated_app_with_widgets_builds_and_scopes_the_css()
    {
        var app = await template.CreateAsync("build-widgets", "--widgets", "true", "--samples", "true", "--grafana", "false", "--webDataStudio", "false");
        Read(app, "src/Shop.Api/ShopApiModule.cs").Split("[DependsOn").Length.ShouldBe(2);

        // project mode: the library of this repository, so the build needs no packed feed
        string[] projectMode = ["-p:CoworkeeReferenceMode=Project", $"-p:CoworkeeRoot={Dotnet.RepositoryRoot()}{Path.DirectorySeparatorChar}"];
        await Dotnet.RunAsync(app, ["build", "Shop.slnx", .. projectMode]);

        Read(app, "src/Shop.Widgets/wwwroot/css/widgets.css").ShouldStartWith(".cw-root{all:initial");
        // the api serves the loader, the manifest, the boot call and the widgets app with MudBlazor's script (needs Docker for the database)
        Assert.SkipUnless(DockerRuns(), "The app built; its API tests need Docker for the database.");
        await Dotnet.RunAsync(app, ["test", "--project", "tests/Shop.Api.Tests", "--no-build", "--filter-class", "Shop.Api.Tests.WidgetTests", .. projectMode]);
    }

    // the page tests render the dashboard (ReportDashboard with the reports) and the shared file preview, which make the client APIs of their options;
    // the lists of products and documents expand their brand and type, so reading the list reads the lookup
    [Fact]
    public async Task The_page_tests_register_the_client_apis_of_the_options_and_reading_a_list_reads_its_lookup()
    {
        var full = await template.CreateAsync("pages-full", "--files", "true");
        var plain = await template.CreateAsync("pages-plain", "--reports", "false");

        Read(full, "tests/Shop.Web.Client.Tests/PageTests.cs").ShouldContain("Substitute.For<Coworkee.Client.Blazor.Reporting.Api.IReportsApi>()");
        Read(full, "tests/Shop.Web.Client.Tests/PageTests.cs").ShouldContain("new Coworkee.Client.Blazor.Reporting.ReportingOptions()");
        Read(plain, "tests/Shop.Web.Client.Tests/PageTests.cs").ShouldNotContain("Reporting");
        foreach (var app in new[] { full, plain })
        {
            Read(app, "tests/Shop.Web.Client.Tests/PageTests.cs").ShouldContain("Substitute.For<Coworkee.Client.Blazor.Files.IFilesApi>()");
            Read(app, "src/Shop.Documents/Permissions/DocumentPermissionDefinitions.cs").ShouldContain("\"View public and own documents\", DocumentPermissions.Types.View)");
            Read(app, "src/Shop.Catalog/Permissions/CatalogPermissionDefinitions.cs").ShouldContain("\"View products\", CatalogPermissions.Brands.View)");
        }

        TemplateTests.ShouldHaveNoLeftovers(full);
        TemplateTests.ShouldHaveNoLeftovers(plain);
    }

    [Fact]
    public async Task A_generated_app_with_the_samples_passes_its_page_and_catalog_tests()
    {
        var app = await template.CreateAsync("build-samples", "--grafana", "false", "--webDataStudio", "false");
        string[] projectMode = ["-p:CoworkeeReferenceMode=Project", $"-p:CoworkeeRoot={Dotnet.RepositoryRoot()}{Path.DirectorySeparatorChar}"];
        await Dotnet.RunAsync(app, ["build", "Shop.slnx", .. projectMode]);

        await Dotnet.RunAsync(app, ["test", "--project", "tests/Shop.Web.Client.Tests", "--no-build", .. projectMode]);
        Assert.SkipUnless(DockerRuns(), "The page tests passed; the catalog tests need Docker for the database.");
        await Dotnet.RunAsync(app, ["test", "--project", "tests/Shop.Api.Tests", "--no-build", "--filter-class", "Shop.Api.Tests.CatalogTests", .. projectMode]);
    }

    // the page tests register the reporting client only #if (reports): without reports they compile and pass too
    [Fact]
    public async Task The_page_tests_of_an_app_without_reports_compile_and_pass()
    {
        var app = await template.CreateAsync("build-no-reports", "--reports", "false");
        string[] projectMode = ["-p:CoworkeeReferenceMode=Project", $"-p:CoworkeeRoot={Dotnet.RepositoryRoot()}{Path.DirectorySeparatorChar}"];

        await Dotnet.RunAsync(app, ["test", "--project", "tests/Shop.Web.Client.Tests", .. projectMode]);
    }

    private static bool DockerRuns()
    {
        try
        {
            // the streams are drained so a full pipe cannot block it, and a docker that hangs is killed instead of left behind
            using var docker = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("docker", "version --format {{.Server.Version}}") { RedirectStandardOutput = true, RedirectStandardError = true });
            if (docker is null)
            {
                return false;
            }

            docker.BeginOutputReadLine();
            docker.BeginErrorReadLine();

            if (!docker.WaitForExit(20_000))
            {
                docker.Kill(entireProcessTree: true);
                return false;
            }

            return docker.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // no docker command
        }
    }

    [Fact]
    public async Task Generated_app_with_airworks_builds_its_client()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        var app = await template.CreateAsync("build-airworks", "--airworks", "true", "--keycloak", "true", "--grafana", "false", "--webDataStudio", "false");
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");

        await Dotnet.RunAsync(app, "build", "Shop.slnx");

        File.ReadAllText(Path.Combine(app, "src", "Shop.AirWorks", "wwwroot", "index.html")).ShouldContain("<title>Shop</title>");
        Directory.GetFiles(Path.Combine(app, "src", "Shop.AirWorks", "wwwroot", "icons"), "logo-air.png").ShouldNotBeEmpty();
        File.Exists(Path.Combine(app, "src", "Shop.AirWorks", "wwwroot", "mudex", "mudex.js")).ShouldBeTrue();
        File.Exists(Path.Combine(app, "src", "Shop.AirWorks", "wwwroot", "mudex", "coworkee-frame.html")).ShouldBeTrue();
    }

    [Fact]
    public async Task Generated_app_without_grafana_and_webdatastudio_builds()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        var app = await template.CreateAsync("build-no-tools", "--samples", "false", "--grafana", "false", "--webDataStudio", "false", "--keycloak", "true", "--aspireUI", "true");
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");

        await Dotnet.RunAsync(app, "build", "Shop.slnx");
    }

    [Fact]
    public async Task Generated_app_with_workflows_elsa_and_the_samples_builds()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        var app = await template.CreateAsync("build-workflows", "--workflows", "true", "--elsa", "true", "--elsaStudio", "true", "--grafana", "false", "--webDataStudio", "false");
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");

        await Dotnet.RunAsync(app, "build", "Shop.slnx");
    }

    [Fact]
    public async Task Generated_app_with_ollama_and_without_redis_builds()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        var app = await template.CreateAsync("build-ollama", "--samples", "false", "--aiProvider", "ollama", "--redis", "false");
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");

        await Dotnet.RunAsync(app, "build", "Shop.slnx");
    }

    [Fact]
    public async Task Branding_reaches_the_theme_the_client_and_the_sign_in_pages()
    {
        var app = await template.CreateAsync("brand", "--title", "Acme Shop", "--theme", "HighContrast", "--primaryColor", "#0a7d5a", "--secondaryColor", "#ff8f00", "--logo", "logo.png",
            "--signInLayout", "Split", "--signInMedia", "/media/welcome.mp4", "--signInMediaSide", "Right", "--signInBackground", "/media/page.jpg");

        var infrastructure = Read(app, "src/Shop.Infrastructure/ShopInfrastructureModule.cs");
        infrastructure.ShouldContain("themes.DefaultTheme = \"Acme Shop\";");
        infrastructure.ShouldContain("new Coworkee.Theming.AppTheme(\"Acme Shop\", \"High Contrast\"");
        infrastructure.ShouldContain("[\"Primary\"] = \"#0a7d5a\",");
        infrastructure.ShouldContain("[\"Secondary\"] = \"#ff8f00\",");
        var appHost = Read(app, "src/Shop.AppHost/AppHost.cs");
        appHost.ShouldContain("options.LogoUrl = \"/logo.png\";");
        appHost.ShouldContain("options.SignIn.Layout = \"Split\";");
        appHost.ShouldContain("options.SignIn.MediaSide = Coworkee.Contracts.Theming.SignInMediaSide.Right;");
        appHost.ShouldContain("options.SignIn.MediaUrl = \"/media/welcome.mp4\";");
        appHost.ShouldContain("options.SignIn.BackgroundUrl = \"/media/page.jpg\";");
        Read(app, "src/Shop.Web.Client/Program.cs").ShouldContain("options.AppLogo = \"logo.png\";");
        Read(app, "src/Shop.Web/App.razor").ShouldContain("<link rel=\"icon\" href=\"logo.png\" />");
        File.Exists(Path.Combine(app, "src/Shop.Web.Client/wwwroot/coworkee-icon.svg")).ShouldBeFalse();
        Directory.Exists(Path.Combine(app, "src/Shop.Infrastructure/Migrations")).ShouldBeTrue();
        TemplateTests.ShouldHaveNoLeftovers(app);

        Read(await template.CreateAsync("theme-only", "--theme", "Forest"), "src/Shop.Infrastructure/ShopInfrastructureModule.cs").ShouldContain("themes.DefaultTheme = \"Forest\";");
        var plain = await template.CreateAsync("default-theme");
        Read(plain, "src/Shop.Infrastructure/ShopInfrastructureModule.cs").ShouldNotContain("ThemingOptions");
        Read(plain, "src/Shop.AppHost/AppHost.cs").ShouldNotContain("SignIn");
    }

    [Fact]
    public async Task The_sign_in_design_beyond_the_app_host_goes_into_the_appsettings_of_auth_and_api()
    {
        var app = await template.CreateAsync("sign-in-design", "--signInLayout", "Stack");
        var spec = new AppSpec
        {
            Name = "Shop",
            Branding = new BrandingSpec
            {
                SignInLayout = "Stack",
                SignInPanelFill = new SignInFillSpec { Color = "#112233" },
                SignInPageFill = new SignInFillSpec { Gradient = new SignInGradientSpec { Kind = GradientKind.Conic, Angle = 30, Stops = [new() { Color = "primary", Position = 0 }, new() { Color = "#ffffff80", Position = 100 }], Animated = true } },
                SignInTilt = 9,
                SignInAnimation = "Aurora",
                SignInSurface = "Glass", // Stack has no surface: left out
            },
        };

        SignInDesignWriter.Write(Solution.Find(app), SpecOptions.Resolve(spec));

        foreach (var project in new[] { "Auth", "Api" })
        {
            var settings = System.Text.Json.Nodes.JsonNode.Parse(Read(app, $"src/Shop.{project}/appsettings.json"))!;
            var design = settings["Coworkee"]!["Auth"]!["Design"]!;
            design["PanelFill"]!["Color"]!.GetValue<string>().ShouldBe("#112233");
            design["PageFill"]!["Gradient"]!["Kind"]!.GetValue<string>().ShouldBe("Conic");
            design["PageFill"]!["Gradient"]!["Stops"]![1]!["Color"]!.GetValue<string>().ShouldBe("#ffffff80");
            design["Tilt"]!.GetValue<int>().ShouldBe(9);
            design["Animation"]!.GetValue<string>().ShouldBe("Aurora");
            design["Surface"].ShouldBeNull();
        }

        // what the api had stays
        Read(app, "src/Shop.Api/appsettings.json").ShouldContain("Retention.outbox.Days");
        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.SignIn.Layout = \"Stack\";");
    }

    [Fact]
    public async Task Sign_in_blocks_reach_the_design_settings_and_an_existing_app_reads_them_back()
    {
        var app = await template.CreateAsync("sign-in-blocks", "--samples", "false");
        var spec = new AppSpec
        {
            Name = "Shop",
            Branding = new BrandingSpec { SignInFieldStyle = "Inline", SignInFont = "Montserrat", SignInCorners = "Square", SignInLanguageSwitch = "Globe" },
        };

        SignInDesignWriter.Write(Solution.Find(app), SpecOptions.Resolve(spec));

        foreach (var project in new[] { "Auth", "Api" })
        {
            var design = System.Text.Json.Nodes.JsonNode.Parse(Read(app, $"src/Shop.{project}/appsettings.json"))!["Coworkee"]!["Auth"]!["Design"]!;
            (design["FieldStyle"]!.GetValue<string>(), design["Font"]!.GetValue<string>(), design["Corners"]!.GetValue<string>(), design["LanguageSwitch"]!.GetValue<string>())
                .ShouldBe(("Inline", "Montserrat", "Square", "Globe"));
        }

        var inferred = SpecOptions.Resolve(ExistingApp.Infer(app));
        (inferred["signInFieldStyle"], inferred["signInFont"], inferred["signInCorners"], inferred["signInLanguageSwitch"]).ShouldBe(("Inline", "Montserrat", "Square", "Globe"));
        // the defaults write nothing: the look the pages had before these options
        SignInStyle.DesignSettings(SpecOptions.Resolve(new AppSpec { Name = "Shop", Branding = new BrandingSpec { SignInFieldStyle = "Stacked", SignInFont = "System", SignInCorners = "Round", SignInLanguageSwitch = "Hidden" } }))
            .ShouldBeNull();
    }

    [Fact]
    public async Task A_background_video_is_set_on_the_app_host_and_read_back()
    {
        var app = await template.CreateAsync("sign-in-video", "--samples", "false", "--signInBackgroundVideo", Assets.TemplateValue("signInBackgroundVideo", "clips/bg.mp4"));

        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.SignIn.BackgroundVideoUrl = \"/media/bg.mp4\";");
        SpecOptions.Resolve(ExistingApp.Infer(app))["signInBackgroundVideo"].ShouldBe("/media/bg.mp4");
        TemplateTests.ShouldHaveNoLeftovers(app);
        // a video only: an image is the background, not its video
        SpecValidator.FileProblem("signInBackgroundVideo", "clips/bg.jpg", null, trusted: true).ShouldBe("is no video (mp4, webm, ogg) or http(s) address");
        SpecValidator.FileProblem("signInBackgroundVideo", "https://cdn.test/bg.webm", null, trusted: false).ShouldBeNull();

        var plain = Read(await template.CreateAsync("sign-in-no-video", "--samples", "false"), "src/Shop.AppHost/AppHost.cs");
        plain.ShouldNotContain("BackgroundVideoUrl");
    }

    [Fact]
    public async Task Provider_buttons_follow_their_option()
    {
        var app = await template.CreateAsync("signin-buttons", "--samples", "false", "--signInProviders", "google", "--signInProviderButtons", "IconOnly");

        Read(app, "src/Shop.AppHost/AppHost.cs").ShouldContain("options.SignIn.ProviderButtons = Coworkee.Contracts.Theming.ProviderButtons.IconOnly;");
        SpecOptions.Resolve(ExistingApp.Infer(app))["signInProviderButtons"].ShouldBe("IconOnly");
        TemplateTests.ShouldHaveNoLeftovers(app);
        OptionCatalog.IsActive(OptionCatalog.Find("signInProviderButtons")!, SpecOptions.Resolve(new AppSpec { Name = "Shop" })).ShouldBeFalse();
    }

    [Fact]
    public async Task Generated_modules_wire_into_the_files_of_the_template()
    {
        var app = await template.CreateAsync("features", "--samples", "false");
        var solution = Solution.Find(app);
        var order = new EntitySpec { Name = "Order", ClientEntity = true, Properties = [new PropertySpec { Name = "Number", Required = true, MaxLength = 50 }] };

        await FeatureWriter.AddModuleAsync(solution, "Sales", [new EntityModel("Shop", "Sales", order, MappingStrategy.Mapperly)], [], Ct);
        await FeatureWriter.AddEntityAsync(solution, new EntityModel("Shop", "Sales", new EntitySpec { Name = "Invoice", Properties = [new PropertySpec { Name = "Total", Type = PropertyType.Decimal }] }, MappingStrategy.Manual), [], Ct);

        Read(app, "Shop.slnx").ShouldContain("<Project Path=\"src/Shop.Sales/Shop.Sales.csproj\" />");
        Read(app, "src/Shop.Infrastructure/Shop.Infrastructure.csproj").ShouldContain("..\\Shop.Sales\\Shop.Sales.csproj");
        Read(app, "src/Shop.Infrastructure/ShopDatabaseModule.cs").ShouldContain("typeof(Shop.Sales.ShopSalesModule)");
        var program = Read(app, "src/Shop.Web.Client/Program.cs");
        program.ShouldContain("builder.Services.AddSingleton<INavigationContributor, Shop.Web.Client.Navigation.InvoicesNavigation>();");
        program.ShouldContain("using Coworkee.Client.Blazor.ClientEntities;");
        program.IndexOf("AddCoworkeeClientEntities", StringComparison.Ordinal).ShouldBeLessThan(program.IndexOf("var host = builder.Build();", StringComparison.Ordinal));
        Read(app, "src/Shop.Web.Client/Shop.Web.Client.csproj").ShouldContain("Coworkee.Client.Blazor.ClientEntities");
        Read(app, "Directory.Packages.props").ShouldContain("Riok.Mapperly");
        Read(app, "src/Shop.Sales/ShopSalesModule.cs").ShouldContain("app.MapInvoiceEndpoints();");
        File.Exists(Path.Combine(app, "src/Shop.Web.Client/Pages/Sales/OrdersPage.razor")).ShouldBeTrue();
        TemplateTests.ShouldHaveNoLeftovers(app);
    }

    [Fact]
    public async Task Generated_app_with_options_branding_and_spec_entities_builds_and_its_migration_covers_the_model()
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.");
        using var assets = new TempFolder();
        File.WriteAllText(assets.File("brand.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        var spec = new AppSpec
        {
            Name = "Shop",
            Options = { ["samples"] = false, ["chat"] = false, ["files"] = true, ["social"] = true, ["eventBus"] = "rabbitMq", ["storage"] = "azureBlob", ["mapping"] = "manual" },
            Branding = new BrandingSpec { Title = "Acme", Theme = "Midnight", PrimaryColor = "#0a7d5a", Logo = "brand.svg", SignInLayout = "Split", SignInMedia = "https://cdn.test/welcome.mp4" },
            Modules =
            [
                new ModuleSpec
                {
                    Name = "Sales",
                    Entities =
                    [
                        new EntitySpec { Name = "Customer", Properties = [new PropertySpec { Name = "Name", Required = true, MaxLength = 200 }, new PropertySpec { Name = "IsActive", Type = PropertyType.Bool }] },
                        new EntitySpec
                        {
                            Name = "Order",
                            ClientEntity = true,
                            Mapping = MappingStrategy.Mapperly,
                            Properties =
                            [
                                new PropertySpec { Name = "Number", Required = true, MaxLength = 50 },
                                new PropertySpec { Name = "Total", Type = PropertyType.Decimal, Required = true },
                                new PropertySpec { Name = "OrderedAt", Type = PropertyType.DateTime },
                                new PropertySpec { Name = "CustomerId", Type = PropertyType.Guid },
                                new PropertySpec { Name = "Lines", Type = PropertyType.Int },
                                new PropertySpec { Name = "Weight", Type = PropertyType.Double },
                                new PropertySpec { Name = "Code", Type = PropertyType.Long },
                            ],
                        },
                    ],
                },
            ],
        };
        SpecValidator.Validate(spec, assets.Path).ShouldBeEmpty();
        var settings = new NewSettings(spec, assets.Path, Path.Combine(template.Root, "spec-build"), null);

        var app = await template.CreateAsync("spec-build", NewCommand.TemplateArgs(settings)[7..]);
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");
        (await NewCommand.CompleteAsync(settings, Ct)).ShouldBe(0);

        File.Exists(Path.Combine(app, "src/Shop.Web.Client/wwwroot/brand.svg")).ShouldBeTrue();
        Directory.GetFiles(Path.Combine(app, "src/Shop.Infrastructure/Migrations"), "*_Initial.cs").ShouldHaveSingleItem();
        await Dotnet.RunAsync(app, "build", "Shop.slnx");
        await Dotnet.RunAsync(app, "test", "--project", "tests/Shop.Migrations.Tests", "--no-build", "--filter-class", "Shop.Migrations.Tests.ModelTests");

        // the api starts in its tests without a RabbitMQ broker, and the web host serves the scoped CSS bundle App.razor links
        await Dotnet.RunAsync(app, "test", "--project", "tests/Shop.Api.Tests", "--no-build", "--filter-class", "Shop.Api.Tests.SetupFlowTests");
        Read(app, "src/Shop.Web/App.razor").ShouldContain("@Assets[\"Shop.Web.styles.css\"]");
        var endpoints = Directory.GetFiles(Path.Combine(app, "src/Shop.Web/bin"), "Shop.Web.staticwebassets.endpoints.json", SearchOption.AllDirectories).ShouldHaveSingleItem();
        File.ReadAllText(endpoints).ShouldContain("\"Shop.Web.styles.css\"");
    }

    private static string Read(string app, string path) => File.ReadAllText(Path.Combine(app, path));
}
