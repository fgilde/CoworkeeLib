using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class FeatureRemoveTests
{
    private const string Orders = "module add Orders --property Number:string:required:20 --property Total:decimal";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Read(TempFolder app, string path) => EntityPropertyTests.Read(app, path);

    private static async Task<Solution> WithCouponAsync(TempFolder app, string module = Orders)
    {
        var solution = await ExistingEntityTests.WithModuleAsync(app, module);
        (await EntityCommand.AddAsync(solution, "Orders", FeatureOptions.Entity(CliApp.Build().Parse("entity add Orders Coupon -p Code:string:required:10"), "Coupon"), Ct)).ShouldBe(0);
        return solution;
    }

    private static async Task<EditPlan> RemoveEntityAsync(Solution solution, string module, string entity, bool write = true)
    {
        var plan = FeatureRemover.Entity(solution, ExistingEntity.Read(solution, module, entity));
        if (write)
        {
            await plan.WriteAsync(Ct);
        }

        return plan;
    }

    private static async Task<EditPlan> RemoveModuleAsync(Solution solution, string module, bool write = true)
    {
        var plan = FeatureRemover.Module(solution, module);
        if (write)
        {
            await plan.WriteAsync(Ct);
        }

        return plan;
    }

    // the files of two apps, line endings aside
    private static void ShouldBeTheSameApp(TempFolder app, TempFolder expected)
    {
        static Dictionary<string, string> Files(TempFolder folder) => Directory.EnumerateFiles(folder.Path, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(folder.Path, f).Replace('\\', '/'), f => File.ReadAllText(f).ReplaceLineEndings("\n"));
        var (actual, wanted) = (Files(app), Files(expected));
        actual.Keys.Order().ShouldBe(wanted.Keys.Order());
        foreach (var (path, text) in wanted)
        {
            actual[path].ShouldBe(text, path);
        }
    }

    [Fact]
    public async Task Entity_remove_deletes_its_files_and_wiring()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithCouponAsync(app);
        var files = ExistingEntity.Read(solution, "Orders", "Coupon").Files;

        var plan = await RemoveEntityAsync(solution, "Orders", "Coupon");

        files.All.ShouldAllBe(p => !File.Exists(Path.Combine(app.Path, p)));
        Directory.Exists(Path.Combine(app.Path, files.FeaturesFolder)).ShouldBeFalse();
        Read(app, files.ModuleClass).ShouldNotContain("Coupon");
        Read(app, "src/Shop.Web.Client/Program.cs").ShouldNotContain("Coupons");
        plan.Lines(false).ShouldNotContain(l => l.StartsWith("not changed", StringComparison.Ordinal));
        using var fresh = GenerationTests.MinimalApp();
        await ExistingEntityTests.WithModuleAsync(fresh, Orders);
        ShouldBeTheSameApp(app, fresh);
    }

    [Fact]
    public async Task Entity_remove_refuses_when_another_entity_references_it()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithCouponAsync(app);
        await EntityPropertyTests.AddAsync(solution, "Orders", "Order", "Coupon:ref=Coupon");
        var before = EntityPropertyTests.Hashes(app.Path);

        (await Should.ThrowAsync<CliException>(() => RemoveEntityAsync(solution, "Orders", "Coupon"))).Message.ShouldContain("Orders.Order references Coupon");

        EntityPropertyTests.Hashes(app.Path).ShouldBe(before);
    }

    [Fact]
    public async Task Entity_remove_lists_leftover_references()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithCouponAsync(app);
        File.WriteAllText(app.File("src/Shop.Orders/CouponReport.cs"), "namespace Shop.Orders;\n\npublic static class CouponReport\n{\n    public static string Of(Shop.Contracts.Orders.CouponDto coupon) => coupon.Code;\n}\n");

        var plan = await RemoveEntityAsync(solution, "Orders", "Coupon");

        plan.Lines(false).ShouldContain("not changed src/Shop.Orders/CouponReport.cs: reference: still uses Coupon");
        File.Exists(Path.Combine(app.Path, "src/Shop.Orders/CouponReport.cs")).ShouldBeTrue();
    }

    [Fact]
    public async Task Entity_remove_strips_its_permissions_from_the_demo_roles()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithCouponAsync(app);
        File.WriteAllText(app.File("src/Shop.Migrations/DemoUsers.cs"),
            "internal static class DemoUsers\n{\n    public static readonly string[] Clerk = [\"Orders.Coupons.View\", \"Orders.Orders.View\", \"Orders.Coupons.Edit\"];\n}\n");

        var plan = await RemoveEntityAsync(solution, "Orders", "Coupon");

        Read(app, "src/Shop.Migrations/DemoUsers.cs").ShouldContain("Clerk = [\"Orders.Orders.View\"];");
        plan.Lines(false).ShouldContain("changed src/Shop.Migrations/DemoUsers.cs: role permissions");
    }

    [Fact]
    public async Task Entity_remove_takes_it_out_of_the_app_state()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithCouponAsync(app);
        var spec = new AppSpec { Name = "Shop", Modules = [new ModuleSpec { Name = "Orders", Entities = [new EntitySpec { Name = "Order" }, new EntitySpec { Name = "Coupon" }] }] };
        File.WriteAllText(app.File(".coworkee/app.json"), SpecJson.Write(spec));

        var plan = await RemoveEntityAsync(solution, "Orders", "Coupon");

        plan.Lines(false).ShouldContain("changed .coworkee/app.json: modules");
        SpecJson.Read(File.ReadAllText(Path.Combine(app.Path, ".coworkee/app.json"))).Modules.Single().Entities.Select(e => e.Name).ShouldBe(["Order"]);
    }

    [Fact]
    public async Task Entity_remove_dry_run_changes_nothing()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithCouponAsync(app);
        var before = EntityPropertyTests.Hashes(app.Path);

        var plan = await RemoveEntityAsync(solution, "Orders", "Coupon", write: false);

        EntityPropertyTests.Hashes(app.Path).ShouldBe(before);
        plan.Lines(true).ShouldContain("would delete src/Shop.Orders/Domain/Coupon.cs");
        plan.Lines(true).ShouldContain("would change src/Shop.Orders/ShopOrdersModule.cs: endpoints");
        plan.Lines(true).ShouldContain("would change src/Shop.Web.Client/Program.cs: navigation");
    }

    [Theory]
    [InlineData("entity remove Orders Coupon", true)]
    [InlineData("entity remove Orders Coupon --dry-run", true)]
    [InlineData("entity remove Orders", false)]
    [InlineData("module remove Orders --dry-run", true)]
    [InlineData("module remove", false)]
    public void The_remove_verbs_parse_their_arguments(string line, bool valid) =>
        CliApp.Build().Parse(line).Errors.Count.ShouldBe(valid ? 0 : 1);

    [Fact]
    public async Task Module_remove_deletes_project_contracts_client_files_and_wiring()
    {
        using var app = GenerationTests.MinimalApp();
        using var fresh = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, "module add Crm --entity Customer --property Name:string:required:100");
        await ExistingEntityTests.WithModuleAsync(fresh, "module add Crm --entity Customer --property Name:string:required:100");
        await WithCouponAsync(app);

        var plan = await RemoveModuleAsync(solution, "Orders");

        foreach (var path in new[] { "Shop.slnx", "src/Shop.Infrastructure/Shop.Infrastructure.csproj", "src/Shop.Infrastructure/ShopDatabaseModule.cs", "src/Shop.Web.Client/Program.cs" })
        {
            Read(app, path).ShouldNotContain("Orders", customMessage: path);
        }

        plan.Lines(false).ShouldNotContain(l => l.StartsWith("not changed", StringComparison.Ordinal));
        ShouldBeTheSameApp(app, fresh);
    }

    [Fact]
    public async Task Module_remove_refuses_when_another_module_references_it()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, "module add Crm --entity Customer --property Name:string:required:100");
        await ExistingEntityTests.WithModuleAsync(app, Orders + " --property Customer:ref=Crm.Customer");
        var before = EntityPropertyTests.Hashes(app.Path);

        (await Should.ThrowAsync<CliException>(() => RemoveModuleAsync(solution, "Crm"))).Message.ShouldContain("src/Shop.Orders/Shop.Orders.csproj references Crm");

        EntityPropertyTests.Hashes(app.Path).ShouldBe(before);
    }

    [Fact]
    public async Task Module_remove_refuses_a_module_not_made_by_module_add()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        File.WriteAllText(app.File("src/Shop.Orders/ShopOrdersModule.cs"), "namespace Shop.Orders;\n\npublic sealed class ShopOrdersModule : CoworkeeModule\n{\n}\n");
        var before = EntityPropertyTests.Hashes(app.Path);

        (await Should.ThrowAsync<CliException>(() => RemoveModuleAsync(solution, "Orders"))).Message.ShouldContain("was not created with coworkee module add; remove it by hand");
        await Should.ThrowAsync<CliException>(() => RemoveModuleAsync(solution, "Missing"));

        EntityPropertyTests.Hashes(app.Path).ShouldBe(before);
    }

    [Fact]
    public async Task Module_remove_refuses_a_name_in_other_case()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var before = EntityPropertyTests.Hashes(app.Path);

        (await Should.ThrowAsync<CliException>(() => RemoveModuleAsync(solution, "orders"))).Message.ShouldContain("did you mean Orders?");

        EntityPropertyTests.Hashes(app.Path).ShouldBe(before);
    }

    [Fact]
    public async Task Module_remove_looks_at_the_tests_too()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        File.WriteAllText(app.File("tests/Shop.Orders.Tests/OrderTests.cs"), "namespace Shop.Orders.Tests;\n\npublic sealed class OrderTests\n{\n    private readonly Shop.Orders.Domain.Order _order = new();\n}\n");

        var plan = await RemoveModuleAsync(solution, "Orders", write: false);
        plan.Lines(true).ShouldContain(l => l.Contains("tests/Shop.Orders.Tests/OrderTests.cs: reference: still uses Shop.Orders", StringComparison.Ordinal));

        File.WriteAllText(app.File("tests/Shop.Orders.Tests/Shop.Orders.Tests.csproj"), "<Project><ItemGroup><ProjectReference Include=\"..\\..\\src\\Shop.Orders\\Shop.Orders.csproj\" /></ItemGroup></Project>\n");
        (await Should.ThrowAsync<CliException>(() => RemoveModuleAsync(solution, "Orders"))).Message.ShouldContain("tests/Shop.Orders.Tests/Shop.Orders.Tests.csproj references Orders");
    }

    [Fact]
    public async Task Module_remove_reports_leftover_references()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        File.WriteAllText(app.File("src/Shop.Migrations/DemoSeed.cs"), "internal static class DemoSeed\n{\n    public static readonly string Clerk = OrdersPermissions.Orders.View;\n}\n");
        File.WriteAllText(app.File("src/Shop.Migrations/DemoUsers.cs"),
            "internal static class DemoUsers\n{\n    public static readonly string[] Clerk = [\"Orders.Orders.View\", \"Crm.Customers.View\"];\n}\n");

        var plan = await RemoveModuleAsync(solution, "Orders");

        plan.Lines(false).ShouldContain("not changed src/Shop.Migrations/DemoSeed.cs: reference: still uses OrdersPermissions");
        Read(app, "src/Shop.Migrations/DemoUsers.cs").ShouldContain("Clerk = [\"Crm.Customers.View\"];");
    }

    [Fact]
    public async Task Module_remove_dry_run_changes_nothing()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var before = EntityPropertyTests.Hashes(app.Path);

        var plan = await RemoveModuleAsync(solution, "Orders", write: false);

        EntityPropertyTests.Hashes(app.Path).ShouldBe(before);
        plan.Lines(true).ShouldContain("would delete src/Shop.Orders");
        plan.Lines(true).ShouldContain("would change Shop.slnx: project");
        plan.Lines(true).ShouldContain("would change src/Shop.Infrastructure/ShopDatabaseModule.cs: module registration");
    }
}
