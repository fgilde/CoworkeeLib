using System.Diagnostics;
using System.Text.Json.Nodes;
using Coworkee.Cli.Spec;
using Coworkee.Studio.Cli;
using Coworkee.Studio.ViewModels;

namespace Coworkee.Studio.Tests;

public sealed class ExistingAppTests
{
    private static string App(TempFolder folder, AppSpec? stored)
    {
        var root = Directory.CreateDirectory(Path.Combine(folder.Path, "Shop")).FullName;
        File.WriteAllText(Path.Combine(root, "Shop.slnx"), "<Solution />");
        Directory.CreateDirectory(Path.Combine(root, "src", "Shop.AppHost"));
        File.WriteAllText(Path.Combine(root, "src", "Shop.AppHost", "AppHost.cs"), "builder.AddCoworkeeApp(\"shop\", options =>\n{\n    options.UseSqlite();\n});\n");
        if (stored is not null)
        {
            Directory.CreateDirectory(Path.Combine(root, ".coworkee"));
            File.WriteAllText(ExistingApp.StatePath(root), SpecJson.Write(stored));
        }

        return root;
    }

    [Fact]
    public void Opening_an_app_prefills_the_wizard_with_its_stored_options_and_entities()
    {
        using var folder = new TempFolder();
        var spec = SpecJson.Example();
        spec.Options["reports"] = false;
        var root = App(folder, spec);
        var main = Studio.Create(folder);

        main.OpenApp(Path.Combine(root, "src"));

        main.ExistingApp.ShouldBe(root);
        main.IsExistingApp.ShouldBeTrue();
        main.Basics.Name.ShouldBe("Shop");
        main.Option("reports").IsOn.ShouldBeFalse();
        main.Option("chat").IsOn.ShouldBeFalse();
        main.Option("theme").Value.ShouldBe("Forest");
        main.Entities.Modules.Select(m => m.Name).ShouldBe(["Sales"]);
        main.Current.ShouldBe(main.Review);
        main.NextText.ShouldBe("Show the changes");

        main.NewApp();
        main.IsExistingApp.ShouldBeFalse();
    }

    [Fact]
    public void An_app_without_app_json_shows_the_options_its_files_show()
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);

        main.OpenApp(App(folder, null));

        main.Option("database").Value.ShouldBe("sqlite");
        main.Status.ShouldBe("Read the options of Shop from its files");
        main.OpenApp(folder.Path);
        main.Status.ShouldStartWith("No Coworkee app in");
    }

    [Fact]
    public async Task The_plan_comes_first_then_apply_runs_coworkee_add_and_lists_the_conflicts()
    {
        using var folder = new TempFolder();
        var root = App(folder, new AppSpec { Name = "Shop", Options = { ["reports"] = false } });
        var calls = new List<ProcessStartInfo>();
        string? written = null;
        var main = Studio.Create(folder, (start, output, _) =>
        {
            calls.Add(start);
            written = File.ReadAllText(start.ArgumentList[3]);
            output(start.ArgumentList.Contains("--dry-run") ? "option   reports: false -> true" : "conflict src/Shop.AppHost/AppHost.cs.rej", false);
            return Task.FromResult(0);
        }, new Model.StudioSettings { Location = folder.Path, CliPath = "C:/tools/Coworkee.Cli.dll" });
        main.OpenApp(root);
        main.Option("reports").Value = "true";

        await main.Generate.StartAsync();

        main.Generate.RunState.ShouldBe(RunState.PlanReady);
        main.Generate.ShowLog.ShouldBeTrue();
        calls.ShouldHaveSingleItem().WorkingDirectory.ShouldBe(root);
        calls[0].ArgumentList.Skip(1).ShouldBe(["add", "--spec", calls[0].ArgumentList[3], "--dry-run"]);
        SpecJson.Read(written!).Options["reports"]!.GetValue<bool>().ShouldBeTrue();

        await main.Generate.ApplyAsync();

        calls.Count.ShouldBe(2);
        calls[1].ArgumentList.ShouldNotContain("--dry-run");
        main.Generate.RunState.ShouldBe(RunState.Succeeded);
        main.Generate.Headline.ShouldBe("Your app is updated");
        main.Generate.Conflicts.ShouldBe(["src/Shop.AppHost/AppHost.cs.rej"]);
        main.Generate.HasConflicts.ShouldBeTrue();
        // what did not merge stays among the changes to the app
        main.Changes().ShouldHaveSingleItem().ShouldContain("Reports");
    }

    [Fact]
    public async Task After_creating_the_app_the_wizard_changes_it_with_coworkee_add_instead_of_creating_it_again()
    {
        using var folder = new TempFolder();
        var calls = new List<ProcessStartInfo>();
        var main = Studio.Create(folder, (start, output, _) =>
        {
            calls.Add(start);
            if (start.ArgumentList[1] == "new")
            {
                App(folder, new AppSpec { Name = "Shop" });
            }

            return Task.FromResult(0);
        }, new Model.StudioSettings { Location = folder.Path, CliPath = "C:/tools/Coworkee.Cli.dll" });
        main.NewApp();
        main.Basics.Name = "Shop";

        await main.Generate.StartAsync();

        main.Generate.Headline.ShouldBe("Your app is ready");
        main.ExistingApp.ShouldBe(Path.Combine(folder.Path, "Shop"));
        main.Generate.StartText.ShouldBe("Show the changes");

        main.GoTo(main.Architecture);
        main.Option("reports").Value = "false";
        main.GoTo(main.Review);
        main.NextText.ShouldBe("Show the changes");
        main.Next();
        // Next starts the run without waiting for it
        await main.Generate.StartCommand.ExecutionTask!;

        calls.Count.ShouldBe(3);
        calls[2].WorkingDirectory.ShouldBe(main.ExistingApp);
        calls[2].ArgumentList.Skip(1).ShouldBe(["add", "--spec", calls[2].ArgumentList[3], "--dry-run"]);
        main.Generate.RunState.ShouldBe(RunState.PlanReady);
    }

    [Fact]
    public void Logo_and_sign_in_media_of_an_opened_app_are_its_files_in_the_web_client()
    {
        using var folder = new TempFolder();
        var root = App(folder, new AppSpec { Name = "Shop", Branding = new BrandingSpec { Logo = "brand.svg", SignInLayout = "Split", SignInMedia = "/media/welcome.mp4" } });
        var wwwroot = Directory.CreateDirectory(Path.Combine(root, "src", "Shop.Web.Client", "wwwroot", "media")).Parent!.FullName;
        File.WriteAllText(Path.Combine(wwwroot, "brand.svg"), "<svg/>");
        File.WriteAllText(Path.Combine(wwwroot, "media", "welcome.mp4"), "video");
        var main = Studio.Create(folder);

        main.OpenApp(root);

        main.Option("logo").Value.ShouldBe(Path.Combine(wwwroot, "brand.svg"));
        main.Option("signInMedia").Value.ShouldBe(Path.Combine(wwwroot, "media", "welcome.mp4"));
        main.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Review_lists_what_coworkee_add_changes_and_the_options_a_stale_app_json_had_wrong()
    {
        using var folder = new TempFolder();
        var root = App(folder, new AppSpec { Name = "Shop", Options = { ["pdf"] = false } });
        File.WriteAllText(Path.Combine(root, "src", "Shop.AppHost", "Shop.AppHost.csproj"), "<Project><ItemGroup><PackageReference Include=\"Coworkee.Pdf\" /></ItemGroup></Project>");
        var main = Studio.Create(folder);

        main.OpenApp(root);
        main.Review.Refresh();

        main.Option("pdf").IsOn.ShouldBeTrue();
        main.Corrected.ShouldContain(OptionCatalog.Find("pdf")!.Title);
        main.Review.HasCorrected.ShouldBeTrue();
        main.Review.HasNoChanges.ShouldBeTrue();
        main.Review.SpecCommand.ShouldStartWith("coworkee add --spec Shop.json");

        main.Option("social").Value = "true";
        main.Review.Refresh();

        main.Review.Changes.ShouldBe([$"{OptionCatalog.Find("social")!.Title}: Off → On"]);
    }

    [Fact]
    public void A_new_app_cannot_go_into_a_folder_with_files_and_an_app_there_is_offered_to_open()
    {
        using var folder = new TempFolder();
        var root = App(folder, new AppSpec { Name = "Shop" });
        var main = Studio.Create(folder);
        main.NewApp();

        main.Basics.Name = "Shop";

        main.Errors.ShouldContain(e => e.StartsWith("name: the folder", StringComparison.Ordinal));
        main.Basics.ShowOutputExists.ShouldBeTrue();
        main.Basics.OutputHoldsApp.ShouldBeTrue();

        main.Basics.OpenExisting();

        main.ExistingApp.ShouldBe(root);
        main.Basics.ShowOutputExists.ShouldBeFalse();
        main.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Show_the_changes_puts_a_new_logo_next_to_the_spec_coworkee_add_reads()
    {
        using var folder = new TempFolder();
        var root = App(folder, new AppSpec { Name = "Shop" });
        var logo = folder.File("brand.svg");
        File.WriteAllText(logo, "<svg/>");
        string? written = null;
        var main = Studio.Create(folder, (start, _, _) =>
        {
            written = File.ReadAllText(start.ArgumentList[3]);
            File.Exists(Path.Combine(Path.GetDirectoryName(start.ArgumentList[3])!, "brand.svg")).ShouldBeTrue();
            return Task.FromResult(0);
        }, new Model.StudioSettings { Location = folder.Path, CliPath = "C:/tools/Coworkee.Cli.dll" });
        main.OpenApp(root);
        main.Option("logo").Value = logo;

        await main.Generate.StartAsync();

        SpecJson.Read(written!).Branding!.Logo.ShouldBe("brand.svg");
    }

    [Fact]
    public void The_add_command_line_carries_dry_run_and_the_template_source() =>
        CommandLine.Add("spec.json", dryRun: true, "t.nupkg").ShouldBe(["add", "--spec", "spec.json", "--dry-run", "--template-source", "t.nupkg"]);
}
