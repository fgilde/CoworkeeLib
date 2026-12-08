using Coworkee.Cli.Spec;
using Coworkee.Studio.Model;
using Coworkee.Studio.Views;

namespace Coworkee.Studio.Tests;

/// <summary>The architecture page: the AI assistant on top, the filter, cards or rows, the brand logos; git and the GitHub repository on Basics.</summary>
public sealed class ArchitecturePageTests
{
    [Fact]
    public void The_filter_keeps_the_options_whose_texts_contain_it_and_marks_it_in_them()
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        var page = main.Architecture;

        page.Filter = "redis";

        var shown = page.Groups.SelectMany(g => g.Shown).Select(o => o.Id).ToList();
        shown.ShouldContain("redis");
        shown.ShouldContain("redisCommander");
        shown.ShouldContain("redisInsight");
        shown.ShouldNotContain("files");
        page.Groups.Single(g => g.Name == OptionCatalog.Code).IsShown.ShouldBeFalse();
        main.Option("redis").Query.ShouldBe("redis");
        page.AiShown.ShouldBeFalse();
        page.NothingFound.ShouldBeFalse();

        // the switch of the CLI, a choice of an option and a provider of the assistant are found too
        page.Filter = " --chat ";
        page.Groups.SelectMany(g => g.Shown).Select(o => o.Id).ShouldContain("chat");
        page.Filter = "SQLite";
        page.Groups.SelectMany(g => g.Shown).Select(o => o.Id).ShouldContain("database");
        page.Filter = "OpenRouter";
        page.AiShown.ShouldBeTrue();

        page.Filter = "no such thing";
        page.NothingFound.ShouldBeTrue();
        page.NothingFoundText.ShouldBe("No option matches “no such thing”.");

        page.ClearFilter();
        page.Groups.All(g => g.Shown.Count == g.Options.Count).ShouldBeTrue();
        page.AiShown.ShouldBeTrue();
        main.Option("redis").Query.ShouldBeNull();
    }

    [Fact]
    public void The_marked_parts_of_a_text_ignore_case_and_keep_the_spelling_of_the_text()
    {
        Highlight.Parts("Redis Commander next to Redis", "redis").ShouldBe([("Redis", true), (" Commander next to ", false), ("Redis", true)]);
        Highlight.Parts("Grafana", null).ShouldBe([("Grafana", false)]);
        Highlight.Parts("Grafana", "x").ShouldBe([("Grafana", false)]);
    }

    [Fact]
    public void The_ai_assistant_is_switched_on_in_its_own_section_and_is_no_card_of_the_modules()
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        var page = main.Architecture;

        page.Groups.SelectMany(g => g.Options).Select(o => o.Id).ShouldNotContain("ai");
        page.Groups[0].Name.ShouldBe(OptionCatalog.Infrastructure);
        page.AiModule.ShouldBeSameAs(main.Option("ai"));

        page.AiModule.IsOn = true;
        page.Ai.IsAvailable.ShouldBeTrue();
        page.AiModule.IsOn = false;
        page.Ai.IsAvailable.ShouldBeFalse();
        page.Owns("ai: something").ShouldBeTrue();
    }

    [Fact]
    public void Cards_or_rows_is_remembered_in_the_settings()
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);

        main.Architecture.IsList.ShouldBeFalse();
        main.Architecture.ViewIndex = 1;

        main.Architecture.IsList.ShouldBeTrue();
        main.Settings.ArchitectureList.ShouldBeTrue();
        StudioSettings.Load(folder.File("settings.json")).ArchitectureList.ShouldBeTrue();
        Studio.Create(folder, settings: main.Settings).Architecture.IsList.ShouldBeTrue();
    }

    [Fact]
    public void Products_show_their_logo_and_a_choice_shows_the_logo_of_the_chosen_product()
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);

        foreach (var id in new[] { "grafana", "signoz", "webDataStudio", "redis", "keycloak", "n8n", "midway", "uptimeKuma", "kibana", "elasticsearch", "calls", "elsa", "githubActions", "git", "repository" })
        {
            main.Option(id).HasBrand.ShouldBeTrue(id);
        }

        main.Option("auditing").HasBrand.ShouldBeFalse();

        // the own products show their app icon in color
        foreach (var id in new[] { "webDataStudio", "aspireUI", "airworks", "midway" })
        {
            main.Option(id).HasBrandImage.ShouldBeTrue(id);
            main.Option(id).HasBrandLogo.ShouldBeFalse(id);
        }

        main.Option("grafana").HasBrandLogo.ShouldBeTrue();
        var database = main.Option("database");
        database.Value = "postgres";
        database.Brand.ShouldBe(Brand.For("postgres"));
        database.Value = "sqlite";
        database.Brand.ShouldBe(Brand.For("sqlite"));
        main.Option("eventBus").Value = "none";
        main.Option("eventBus").HasBrand.ShouldBeFalse();
        main.Option("eventBus").Value = "rabbitMq";
        main.Option("eventBus").HasBrand.ShouldBeTrue();
    }

    [Fact]
    public Task Every_brand_belongs_to_an_option_or_a_choice_and_its_logo_is_valid_path_data() => TestApp.Ui(() =>
    {
        var keys = OptionCatalog.All.Select(o => o.Id).Concat(OptionCatalog.All.SelectMany(o => o.Choices ?? []).Select(c => c.Value)).ToHashSet();

        foreach (var key in Brand.Keys)
        {
            keys.ShouldContain(key, key);
            var brand = Brand.For(key)!;
            if (brand.HasImage)
            {
                var icon = (Avalonia.Media.Imaging.Bitmap)Converters.Image.Convert(brand.Image, typeof(Avalonia.Media.Imaging.Bitmap), null, System.Globalization.CultureInfo.InvariantCulture)!;
                icon.PixelSize.Width.ShouldBeGreaterThanOrEqualTo(68, key); // sharp at 34 pixels on a 2x screen
                continue;
            }

            Avalonia.Media.Geometry.Parse(brand.Logo!).Bounds.Width.ShouldBeGreaterThan(0, key);
            Converters.HexBrush.Convert(brand.Color, typeof(Avalonia.Media.IBrush), null, System.Globalization.CultureInfo.InvariantCulture).ShouldNotBeNull(key);
        }
    });

    [Fact]
    public void Git_and_the_github_repository_are_set_on_basics_and_its_problems_shown_there()
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        main.Basics.Name = "Shop";

        main.Architecture.Groups.SelectMany(g => g.Options).Select(o => o.Id).ShouldNotContain("git");
        main.Architecture.Groups.SelectMany(g => g.Options).Select(o => o.Id).ShouldNotContain("repository");

        main.Basics.GitOption.IsOn = true;
        main.Basics.RepositoryOption.Text = "not a repository";

        main.ToSpec().Options["git"]!.GetValue<bool>().ShouldBeTrue();
        main.Basics.Errors.ShouldContain(e => e.StartsWith("repository:", StringComparison.Ordinal));
        main.Basics.RepositoryError.ShouldNotBeNull();
        main.Architecture.Errors.ShouldBeEmpty();

        main.Basics.RepositoryOption.Text = "acme/shop";
        main.Basics.RepositoryError.ShouldBeNull();
        main.ToSpec().Options["repository"]!.GetValue<string>().ShouldBe("acme/shop");
    }
}
