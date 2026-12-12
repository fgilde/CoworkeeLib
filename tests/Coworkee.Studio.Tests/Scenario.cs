using Coworkee.Cli.Spec;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Model;
using Coworkee.Studio.ViewModels;

namespace Coworkee.Studio.Tests;

/// <summary>The shop the screenshots and UI tests show: a business app with a Sales module.</summary>
internal static class Scenario
{
    /// <summary>Two Visual Studios and two Riders: one to update, one without the extension, one up to date, one waiting for Rider to close.</summary>
    public static void Extensions(ExtensionsViewModel page)
    {
        const string vs = @"C:\Program Files\Microsoft Visual Studio";
        const string jetbrains = @"C:\Users\ada\AppData\Roaming\JetBrains";
        page.Show(
        [
            new(IdeKind.VisualStudio, "a1b2c3d4", "Visual Studio Enterprise 2026", "Enterprise", "18.0.11205.157", $@"{vs}\18\Enterprise", null, "", "0.1.0"),
            new(IdeKind.VisualStudio, "e5f6a7b8", "Visual Studio Community 2022", "Community", "17.14.36301.6", $@"{vs}\2022\Community", null, "", null),
            new(IdeKind.Rider, "Rider2025.3", "Rider 2025.3", "", "2025.3", $@"{jetbrains}\Rider2025.3", null, "", "0.2.0"),
            new(IdeKind.Rider, "Rider2025.1", "Rider 2025.1", "", "2025.1", $@"{jetbrains}\Rider2025.1", null, "", null),
        ],
            new IdeRelease("0.2.0", "https://example.com/Coworkee.VisualStudio-0.2.0.vsix", "https://example.com/coworkee-ide-0.2.0.zip"));
        page.Cards[3].BlockedText = Localization.L.Get("Close Rider first");
    }

    public static MainViewModel Shop(TempFolder folder, string? location = null)
    {
        var main = Studio.Create(folder);
        main.NewApp();
        main.Basics.Name = "Shop";
        main.Basics.Location = location ?? folder.Path;
        main.Option("title").Value = "Acme Shop";
        main.Option("theme").Value = "Forest";
        main.Branding.UseBrandColors = true;
        main.Option("primaryColor").Value = "#0a7d5a";
        main.Option("secondaryColor").Value = "#ff8f00";
        main.Architecture.ApplyPreset(main.Architecture.Presets.Single(p => p.Preset.Name == "Business app"));
        main.Entities.AddExample();
        main.Users.AddRole();
        var role = main.Users.Roles[0];
        role.Name = "Sales";
        role.Description = "Takes orders";
        foreach (var permission in role.Permissions.Where(p => p.Name.StartsWith("Sales.", StringComparison.Ordinal) && !p.Name.EndsWith(".Delete", StringComparison.Ordinal)))
        {
            permission.IsChecked = true;
        }

        main.Users.AddUser();
        main.Users.Users[0].Email = "ada@shop.test";
        main.Users.Users[0].DisplayName = "Ada Lovelace";
        foreach (var choice in main.Users.Users[0].Roles)
        {
            choice.IsChecked = choice.Name == "Sales";
        }
        main.Users.AddUser();
        main.Users.Users[1].Email = "grace@shop.test";
        main.Users.Users[1].Admin = true;
        foreach (var step in main.Steps)
        {
            step.IsReachable = true;
        }

        main.UpdateStates();
        return main;
    }

    public static void Generated(GenerateStep generate, string output)
    {
        generate.Output = output;
        generate.RunState = RunState.Running;
        foreach (var line in new[]
        {
            "> coworkee spec validate shop.json", "ok", "> coworkee new --spec shop.json -o " + output,
            "==> Installing the template", "> dotnet new install Coworkee.Templates@0.1.0 --force", "Success: Coworkee.Templates::0.1.0 installed the following templates:",
            "==> Creating the solution", "> dotnet new coworkee -n Shop -o " + output, "The template \"Coworkee application\" was created successfully.",
            "==> Generating module Sales", "==> Restoring packages", "> dotnet restore", "  Restore complete (12.4s)",
            "==> Adding the migration AddSales", "> dotnet ef migrations add AddSales", "Done. To undo this action, use 'ef migrations remove'",
            string.Empty, "Next steps:", "  cd " + output, "  coworkee run",
        })
        {
            generate.Add(CliLine.Parse(line));
        }

        generate.Elapsed = "1:42";
        generate.ShowLog = true;
        generate.Finish(GenerationOutcome.Succeeded);
        generate.SignIn = new SignInInfo("Shop",
        [
            new SignInUser("admin@shop.local", "Cw1!3f9c2a7e41b84d0c9e6a15b2d8f7c403", true, []),
            new SignInUser("ada@shop.test", "Cw1!8b1e5d0c27f94a6e9d3c4b7a1f2e6d58", false, ["Sales"]),
            new SignInUser("grace@shop.test", "Cw1!c47a9e2b6d1f4038a5e9b7c2d6f1a3e0", true, []),
        ], Keycloak: true) { Tools = ["Grafana", "WebDataStudio"] };
    }
}
