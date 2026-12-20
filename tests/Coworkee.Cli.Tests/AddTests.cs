using System.Text.Json.Nodes;
using Coworkee.Cli.Apps;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class AddTests
{
    private static AppSpec Shop(params (string Id, JsonNode Value)[] options)
    {
        var spec = new AppSpec { Name = "Shop" };
        foreach (var (id, value) in options)
        {
            spec.Options[id] = value;
        }

        return spec;
    }

    [Fact]
    public void Add_turns_bools_on_sets_choices_and_extends_lists()
    {
        var current = Shop(("reports", false), ("languages", new JsonArray("en", "de")));

        var target = SpecOptions.Resolve(OptionChanges.Apply(current, ["reports", "eventBus", "rabbitMq", "languages=fr,it", "storage=AzureBlob"], remove: false));

        target["reports"].ShouldBe("true");
        target["eventBus"].ShouldBe("rabbitMq");
        target["languages"].ShouldBe("en,de,fr,it");
        target["storage"].ShouldBe("azureBlob");
        OptionChanges.MigrationName(["reports", "eventBus", "rabbitMq"], remove: false).ShouldBe("AddReportsEventBusRabbitMq");
    }

    [Fact]
    public void A_bool_followed_by_a_choice_of_its_dependent_option_sets_both()
    {
        var target = SpecOptions.Resolve(OptionChanges.Apply(Shop(("ai", false)), ["ai", "openAI"], remove: false));

        target["ai"].ShouldBe("true");
        target["aiProvider"].ShouldBe("openAI");
    }

    [Fact]
    public void Alerts_are_an_optional_module_with_their_package_permissions_and_migration_and_bring_the_notifications()
    {
        var option = OptionCatalog.Find("alerts")!;
        option.Default.ShouldBe("false");
        option.Package.ShouldBe("Coworkee.Alerts");

        var target = OptionChanges.Apply(Shop(), ["alerts"], remove: false);

        SpecOptions.Resolve(target)["alerts"].ShouldBe("true");
        SpecOptions.Resolve(target)["notifications"].ShouldBe("true");
        OptionChanges.MigrationName(["alerts"], remove: false).ShouldBe("AddAlerts");
        PermissionCatalog.For(target).ShouldContain("Alerts.Manage");
        PermissionCatalog.For(target).ShouldContain("Alerts.View");
        PermissionCatalog.For(Shop()).ShouldNotContain("Alerts.Manage");
    }

    [Fact]
    public void Pdf_is_an_optional_module_with_its_package_permission_and_migration()
    {
        var option = OptionCatalog.Find("pdf")!;
        option.Default.ShouldBe("false");
        option.Package.ShouldBe("Coworkee.Pdf");
        option.Group.ShouldBe(OptionCatalog.Modules);

        var target = OptionChanges.Apply(Shop(), ["pdf"], remove: false);

        SpecOptions.Resolve(target)["pdf"].ShouldBe("true");
        OptionChanges.MigrationName(["pdf"], remove: false).ShouldBe("AddPdf");
        PermissionCatalog.For(target).ShouldContain("Pdf.Templates.Manage");
        PermissionCatalog.For(Shop()).ShouldNotContain("Pdf.Templates.Manage");
    }

    [Fact]
    public void Cms_is_an_optional_module_with_its_package_permission_and_migration()
    {
        var option = OptionCatalog.Find("cms")!;
        option.Default.ShouldBe("false");
        option.Package.ShouldBe("Coworkee.Cms");

        var target = OptionChanges.Apply(Shop(), ["cms"], remove: false);

        SpecOptions.Resolve(target)["cms"].ShouldBe("true");
        OptionChanges.MigrationName(["cms"], remove: false).ShouldBe("AddCms");
        PermissionCatalog.For(target).ShouldContain("Cms.Manage");
        PermissionCatalog.For(Shop()).ShouldNotContain("Cms.Manage");
    }

    [Fact]
    public void Dynamic_entities_is_an_optional_module_with_its_package_permission_and_migration_that_needs_the_files()
    {
        var option = OptionCatalog.Find("dynamicEntities")!;
        option.Default.ShouldBe("false");
        option.Package.ShouldBe("Coworkee.DynamicEntities");
        option.Flag.ShouldBe("--dynamic-entities");

        // its module builds on the files and attachments: without the files option it is left out of the app, and said so
        option.DependsOn!.Option.ShouldBe("files");
        SpecValidator.Warnings(OptionChanges.Apply(Shop(), ["dynamicEntities"], remove: false)).ShouldBe(["dynamicEntities: ignored, it only matters with files (coworkee options)."]);

        var target = OptionChanges.Apply(Shop(), ["files", "dynamicEntities"], remove: false);

        SpecValidator.Warnings(target).ShouldBeEmpty();
        SpecOptions.Resolve(target)["dynamicEntities"].ShouldBe("true");
        OptionChanges.MigrationName(["dynamicEntities"], remove: false).ShouldBe("AddDynamicEntities");
        PermissionCatalog.For(target).ShouldContain("DynamicEntities.Schemas.Manage");
        PermissionCatalog.For(Shop()).ShouldNotContain("DynamicEntities.Schemas.Manage");
        OptionCatalog.Everything["dynamicEntities"].ShouldBe("true");
    }

    [Fact]
    public void External_apis_is_an_optional_module_with_its_package_permissions_and_migration_on_its_own()
    {
        var option = OptionCatalog.Find("externalApis")!;
        option.Default.ShouldBe("false");
        option.Package.ShouldBe("Coworkee.ExternalApis");
        option.Flag.ShouldBe("--external-apis");
        option.DependsOn.ShouldBeNull();

        var target = OptionChanges.Apply(Shop(), ["externalApis"], remove: false);

        SpecValidator.Warnings(target).ShouldBeEmpty();
        SpecOptions.Resolve(target)["externalApis"].ShouldBe("true");
        OptionChanges.MigrationName(["externalApis"], remove: false).ShouldBe("AddExternalApis");
        PermissionCatalog.For(target).ShouldContain("ExternalApis.Manage");
        PermissionCatalog.For(target).ShouldContain("ExternalApis.Send");
        PermissionCatalog.For(Shop()).ShouldNotContain("ExternalApis.Send");
        OptionCatalog.Everything["externalApis"].ShouldBe("true");
    }

    [Fact]
    public void Developer_portal_is_an_optional_module_with_its_package()
    {
        var option = OptionCatalog.Find("developerPortal")!;
        option.Default.ShouldBe("false");
        option.Package.ShouldBe("Coworkee.Developer");

        SpecOptions.Resolve(OptionChanges.Apply(Shop(), ["developerPortal"], remove: false))["developerPortal"].ShouldBe("true");
    }

    [Fact]
    public void Api_reference_uis_start_from_swagger_and_the_default_must_be_one_of_them()
    {
        // nothing listed offers Swagger UI: adding Scalar keeps it
        var both = OptionChanges.Apply(Shop(), ["apiDocs", "scalar"], remove: false);
        SpecOptions.Resolve(both)["apiDocs"].ShouldBe("swagger,scalar");
        SpecValidator.Validate(both).ShouldBeEmpty();

        // without a default the first of the UIs is the default, so any set of UIs is valid
        var scalarOnly = OptionChanges.Apply(both, ["apiDocs", "swagger"], remove: true);
        SpecOptions.Resolve(scalarOnly)["apiDocs"].ShouldBe("scalar");
        SpecOptions.Resolve(scalarOnly)["apiDocsDefault"].ShouldBeNull();
        SpecValidator.Validate(scalarOnly).ShouldBeEmpty();
        // an explicit default must be one of them
        SpecValidator.Validate(OptionChanges.Apply(scalarOnly, ["apiDocsDefault", "redoc"], remove: false))
            .ShouldContain(e => e.StartsWith("apiDocsDefault: 'redoc' is not one of the API reference UIs scalar", StringComparison.Ordinal));
        SpecValidator.Validate(Shop(("apiDocsDefault", "redoc"))).ShouldNotBeEmpty();
        SpecValidator.Validate(Shop(("apiDocsDefault", "swagger"))).ShouldBeEmpty();
    }

    [Fact]
    public void Remove_switches_off_resets_choices_and_shrinks_lists()
    {
        var current = Shop(("eventBus", "rabbitMq"), ("languages", new JsonArray("en", "de", "fr")));

        var target = OptionChanges.Apply(current, ["chat", "eventBus", "languages=fr"], remove: true);

        var values = SpecOptions.Resolve(target);
        values["chat"].ShouldBe("false");
        values["eventBus"].ShouldBe("none");
        values["languages"].ShouldBe("en,de");
        target.Options.ShouldNotContainKey("eventBus");
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("eventBus=kafka")]
    [InlineData("eventBus")]
    [InlineData("languages=xx")]
    public void Unknown_options_and_values_are_refused(string word) =>
        Should.Throw<CliException>(() => OptionChanges.Apply(Shop(), [word], remove: false));

    [Fact]
    public void The_stored_spec_folds_branding_into_options_and_keeps_no_passwords()
    {
        var spec = SpecJson.Example();
        spec.Users.Add(new UserSpec { Email = "ada@shop.local", Password = "Secret1!x" });
        spec.Branding!.Logo = "assets/logo.svg";

        var stored = AppState.Stored(spec);

        stored.Branding.ShouldBeNull();
        stored.Users.ShouldAllBe(u => u.Password == null);
        stored.Options["theme"]!.GetValue<string>().ShouldBe("Forest");
        stored.Options["logo"]!.GetValue<string>().ShouldBe("logo.svg");
        stored.Options["chat"]!.GetValue<bool>().ShouldBeFalse();
        stored.Options.ShouldNotContainKey("reports");
        var original = SpecOptions.Resolve(spec);
        SpecOptions.Resolve(stored).Where(v => v.Key != "logo").ShouldAllBe(v => original[v.Key] == v.Value);
    }

    [Fact]
    public void A_stale_app_json_is_corrected_by_the_packages_the_app_references()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Shop.slnx"), "<Solution />");
        File.WriteAllText(folder.File("src/Shop.Catalog/Shop.Catalog.csproj"), "<Project />");
        File.WriteAllText(folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj"),
            "<Project><ItemGroup><PackageReference Include=\"Coworkee.Pdf\" /><PackageReference Include=\"Coworkee.EventBus.RabbitMq\" /><PackageReference Include=\"Coworkee.ExtendedAttributes\" /></ItemGroup></Project>");
        AppState.Write(folder.Path, Shop(("chat", true), ("theme", "Forest"), ("keycloak", true)));

        var (spec, inferred) = ExistingApp.Read(folder.Path, out var corrected);

        inferred.ShouldBeFalse();
        corrected.ShouldBe(["auditing", "notifications", "chat", "reports", "ai", "retention", "pdf", "eventBus"], ignoreOrder: true);
        var values = SpecOptions.Resolve(spec);
        values["pdf"].ShouldBe("true");
        values["chat"].ShouldBe("false");
        values["eventBus"].ShouldBe("rabbitMq");
        // what the packages cannot tell stays as stored; the samples bring the extended attributes anyway
        values["theme"].ShouldBe("Forest");
        values["keycloak"].ShouldBe("true");
        values["extendedAttributes"].ShouldBe("false");
    }

    [Fact]
    public void A_corrected_app_json_is_written_back_unless_on_a_dry_run()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Shop.slnx"), "<Solution />");
        File.WriteAllText(folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj"), "<Project><ItemGroup><PackageReference Include=\"Coworkee.Pdf\" /></ItemGroup></Project>");
        AppState.Write(folder.Path, Shop(("pdf", false)));
        var stale = File.ReadAllText(AppState.PathOf(folder.Path));
        var solution = Solution.Find(folder.Path);

        SpecOptions.Resolve(Commands.AddCommand.Current(solution, dryRun: true))["pdf"].ShouldBe("true");
        File.ReadAllText(AppState.PathOf(folder.Path)).ShouldBe(stale);

        Commands.AddCommand.Current(solution, dryRun: false);
        ExistingApp.Read(folder.Path, out var corrected);
        corrected.ShouldBeEmpty();
    }

    [Fact]
    public void A_package_of_a_directory_build_file_counts_like_one_of_a_project()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("Shop.slnx"), "<Solution />");
        File.WriteAllText(folder.File("src/Shop.Infrastructure/Shop.Infrastructure.csproj"), "<Project />");
        File.WriteAllText(folder.File("Directory.Build.props"), "<Project><ItemGroup><PackageReference Include=\"Coworkee.Pdf\" /></ItemGroup></Project>");
        File.WriteAllText(folder.File("src/Directory.Build.targets"), "<Project><ItemGroup><PackageReference Include=\"Coworkee.Chat\" /></ItemGroup></Project>");
        AppState.Write(folder.Path, Shop(("pdf", true), ("chat", true)));

        ExistingApp.Read(folder.Path, out var corrected);

        corrected.ShouldNotContain("pdf");
        corrected.ShouldNotContain("chat");
    }

    [Fact]
    public void Merge_adds_updates_merges_deletes_and_reports_conflicts_without_touching_changed_files()
    {
        using var folder = new TempFolder();
        string Root(string name) => Path.Combine(folder.Path, name);
        void Put(string root, string path, string text)
        {
            var file = Path.Combine(Root(root), path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        const string Program = "a\nb\nc\nd\ne\nf\n";
        Put("before", "Program.cs", Program);
        Put("after", "Program.cs", "a\nb\nc\nd\ne\nf\nreports\n");
        Put("app", "Program.cs", "mine\r\na\r\nb\r\nc\r\nd\r\ne\r\nf\r\n");
        Put("before", "Same.cs", "x\n");
        Put("after", "Same.cs", "y\n");
        Put("app", "Same.cs", "x\r\n");
        Put("before", "Clash.cs", "1\n2\n3\n");
        Put("after", "Clash.cs", "1\ntemplate\n3\n");
        Put("app", "Clash.cs", "1\nmine\n3\n");
        Put("after", "New.cs", "new\n");
        Put("before", "Old.cs", "old\n");
        Put("app", "Old.cs", "old\n");
        Put("before", "Kept.cs", "old\n");
        Put("app", "Kept.cs", "changed\n");
        Put("before", "Migrations/1.cs", "m\n");
        Put("after", "Migrations/1.cs", "n\n");
        Put("app", "Migrations/1.cs", "m\n");

        var plan = TemplateMerge.Plan(Root("before"), Root("after"), Root("app"), p => p.StartsWith("Migrations/", StringComparison.Ordinal));
        var rejects = TemplateMerge.Apply(Root("app"), plan);

        plan.Select(s => (s.Path, s.Action)).ShouldBe(
        [
            ("Clash.cs", MergeAction.Conflict), ("Kept.cs", MergeAction.Conflict), ("New.cs", MergeAction.Add),
            ("Old.cs", MergeAction.Delete), ("Program.cs", MergeAction.Merge), ("Same.cs", MergeAction.Update),
        ]);
        File.ReadAllText(Path.Combine(Root("app"), "Program.cs")).ShouldBe("mine\r\na\r\nb\r\nc\r\nd\r\ne\r\nf\r\nreports\r\n");
        File.ReadAllText(Path.Combine(Root("app"), "Same.cs")).ShouldBe("y\r\n");
        File.ReadAllText(Path.Combine(Root("app"), "Clash.cs")).ShouldBe("1\nmine\n3\n");
        File.ReadAllText(Path.Combine(Root("app"), "Clash.cs.rej")).ShouldContain("<<<<<<< app");
        File.Exists(Path.Combine(Root("app"), "Old.cs")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(Root("app"), "Kept.cs")).ShouldBe("changed\n");
        File.ReadAllText(Path.Combine(Root("app"), "Migrations/1.cs")).ShouldBe("m\n");
        rejects.ShouldBe(["Clash.cs.rej"]);
    }
}
