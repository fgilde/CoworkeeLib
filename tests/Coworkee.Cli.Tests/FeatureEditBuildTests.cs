using System.Diagnostics;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;

namespace Coworkee.Cli.Tests;

/// <summary>The property, entity and module verbs on a generated app: it still builds, and its migrations cover the model.</summary>
public sealed class FeatureEditBuildTests(TemplateFixture template)
{
    private const string Skip = "Set COWORKEE_TEST_FEED to a folder with packed Coworkee packages (build/pack-local.ps1) to build a generated app.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(string App, Solution Solution)> AppAsync(string folder)
    {
        var feed = Environment.GetEnvironmentVariable("COWORKEE_TEST_FEED");
        Assert.SkipWhen(string.IsNullOrEmpty(feed), Skip);
        var app = await template.CreateAsync(folder, "--samples", "false");
        // the local feed goes into the generated app in the temp folder, never into the repository
        await Dotnet.RunAsync(app, "nuget", "add", "source", Path.GetFullPath(feed!), "--name", "local", "--configfile", "nuget.config");
        return (app, Solution.Find(app));
    }

    private static async Task ModuleAsync(Solution solution, string line)
    {
        var result = CliApp.Build().Parse(line);
        (await ModuleCommand.AddAsync(solution, ModuleCommand.Read(result), Ct, FeatureOptions.EnumSpecs(result))).ShouldBe(0);
    }

    private static Task MigrationAsync(string app, Solution solution, string name) => Dotnet.RunAsync(app, MigrationsCommand.AddArgs(solution, name)[1..]);

    private static string Migration(Solution solution, string name) =>
        File.ReadAllText(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(solution.Project("Infrastructure"))!, "Migrations"), $"*_{name}.cs").Single());

    // the exit code and output of a run that may fail
    private static async Task<(int Exit, string Output)> TryRunAsync(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        args.ToList().ForEach(start.ArgumentList.Add);
        using var process = Process.Start(start)!;
        var (output, error) = (process.StandardOutput.ReadToEndAsync(Ct), process.StandardError.ReadToEndAsync(Ct));
        await process.WaitForExitAsync(Ct);
        return (process.ExitCode, await output + await error);
    }

    [Fact]
    public async Task Property_add_builds_and_its_migration_adds_the_column()
    {
        var (app, solution) = await AppAsync("edit-add");
        await ModuleAsync(solution, "module add Orders --property Number:string:required:20");
        await Dotnet.RunAsync(app, "restore", "Shop.slnx");
        await MigrationAsync(app, solution, "AddOrders");

        await EntityPropertyTests.AddAsync(solution, "Orders", "Order", "Note:string:100");
        await MigrationAsync(app, solution, "AddOrderNote");

        await Dotnet.RunAsync(app, "build", "Shop.slnx", "--no-restore");
        var migration = Migration(solution, "AddOrderNote");
        migration.ShouldContain("AddColumn<string>(");
        migration.ShouldContain("name: \"Note\"");
        migration.ShouldContain("maxLength: 100");
    }

    [Fact]
    public async Task Property_change_and_remove_build()
    {
        var (app, solution) = await AppAsync("edit-change");
        await ModuleAsync(solution, "module add Crm --entity Customer --property Name:string:required:100");
        await ModuleAsync(solution, "module add Orders --enum OrderStatus=Open,Paid --property Number:string:required:20 --property Total:decimal --property Note:text "
            + "--property Customer:ref=Crm.Customer --property Status:enum=OrderStatus:default=Paid:facet --property Site:url");
        await Dotnet.RunAsync(app, "restore", "Shop.slnx");
        await MigrationAsync(app, solution, "AddOrders");

        await EntityPropertyChanges(solution);
        await MigrationAsync(app, solution, "ChangeOrders");

        await Dotnet.RunAsync(app, "build", "Shop.slnx", "--no-restore");
        await Dotnet.RunAsync(app, "test", "--project", "tests/Shop.Migrations.Tests", "--no-build");
        Migration(solution, "ChangeOrders").ShouldContain("DropColumn(");
    }

    private static async Task EntityPropertyChanges(Solution solution)
    {
        await EntityPropertyTests.ChangeAsync(solution, "Orders", "Order", "Total:money:required");
        await EntityPropertyTests.ChangeAsync(solution, "Orders", "Order", "Number:email:required:unique");
        await EntityPropertyTests.ChangeAsync(solution, "Orders", "Order", "Note:string:50");
        await EntityPropertyTests.RemoveAsync(solution, "Orders", "Order", "Customer");
        await EntityPropertyTests.RemoveAsync(solution, "Orders", "Order", "Status");
        await EntityPropertyTests.RemoveAsync(solution, "Orders", "Order", "Site");
    }

    [Fact]
    public async Task Entity_and_module_remove_leave_a_building_app()
    {
        var (app, solution) = await AppAsync("edit-remove");
        await ModuleAsync(solution, "module add Orders --property Number:string:required:20");
        (await EntityCommand.AddAsync(solution, "Orders", FeatureOptions.Entity(CliApp.Build().Parse("entity add Orders Coupon -p Code:string:required:10"), "Coupon"), Ct)).ShouldBe(0);
        await ModuleAsync(solution, "module add Crm --entity Customer --property Name:string:required:100");
        await Dotnet.RunAsync(app, "restore", "Shop.slnx");
        await MigrationAsync(app, solution, "AddFeatures");

        await FeatureRemover.Entity(solution, ExistingEntity.Read(solution, "Orders", "Coupon")).WriteAsync(Ct);
        await FeatureRemover.Module(solution, "Crm").WriteAsync(Ct);

        await Dotnet.RunAsync(app, "build", "Shop.slnx");
        var (exit, output) = await TryRunAsync(app, "test", "--project", "tests/Shop.Migrations.Tests", "--no-build");
        exit.ShouldNotBe(0, "the model lost two tables without a migration");
        output.ShouldContain("HasPendingModelChanges");
        await MigrationAsync(app, solution, "RemoveCrm");
        await Dotnet.RunAsync(app, "build", "Shop.slnx", "--no-restore");
        await Dotnet.RunAsync(app, "test", "--project", "tests/Shop.Migrations.Tests", "--no-build");
        Migration(solution, "RemoveCrm").ShouldContain("DropTable(");
    }
}
