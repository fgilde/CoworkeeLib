using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Coworkee.Cli.Spec;
using Coworkee.Cli.Spec.Localization;

namespace Coworkee.Cli.Tests;

/// <summary>
/// What Visual Studio and Rider show in their New Project dialogs: the texts of the template come from the option catalog (one term per concept,
/// in every language of the tools), and Visual Studio shows only the options an app starts with right away.
/// </summary>
public sealed partial class TemplateHostTests
{
    private static readonly string Config = Path.Combine(Dotnet.RepositoryRoot(), "templates", "Coworkee.Templates", "content", "CoworkeeApp", ".template.config");

    private static readonly JsonObject Template = JsonNode.Parse(File.ReadAllText(Path.Combine(Config, "template.json")))!.AsObject();

    private static IEnumerable<KeyValuePair<string, JsonNode?>> Parameters => Template["symbols"]!.AsObject().Where(s => (string?)s.Value!["type"] == "parameter");

    [Fact]
    public void The_template_names_no_author_and_its_options_speak_like_the_catalog()
    {
        // Visual Studio shows the author of a template behind its name: "Coworkee application (fgilde)"
        Template.ContainsKey("author").ShouldBeFalse();
        foreach (var (id, symbol) in Parameters)
        {
            var option = OptionCatalog.Find(id)!;
            ((string?)symbol!["displayName"]).ShouldBe(option.Title, id);
            ((string?)symbol["description"]).ShouldBe(OptionCatalog.TemplateDescription(option), id);
        }
    }

    [Fact]
    public void Visual_Studio_shows_only_options_that_keep_the_shipped_migration_with_readable_choices()
    {
        var host = JsonNode.Parse(File.ReadAllText(Path.Combine(Config, "ide.host.json")))!;
        var visible = host["symbolInfo"]!.AsArray().Where(s => (bool?)s!["isVisible"] == true).Select(s => (string)s!["id"]!).ToList();
        // the template ships the initial migration of the default model only, and Visual Studio cannot run coworkee migrations add
        var modelOptions = Identifier().Matches((string)Template["symbols"]!["defaultModel"]!["value"]!).Select(m => m.Value).ToHashSet();
        // the shipped migration has a variant with and one without the samples
        modelOptions.Remove("samples");

        ((bool?)host["defaultSymbolVisibility"]).ShouldBe(false);
        File.Exists(Path.Combine(Config, (string)host["icon"]!)).ShouldBeTrue();
        visible.ShouldNotBeEmpty();
        visible.ShouldBeUnique();
        visible.ShouldAllBe(id => Parameters.Any(p => p.Key == id));
        visible.Intersect(modelOptions).ShouldBeEmpty();
        // an empty title would replace the name in the app
        visible.ShouldNotContain("title");
        foreach (var id in visible.Where(id => Template["symbols"]![id]!["choices"] is not null))
        {
            Template["symbols"]![id]!["choices"]!.AsArray().ShouldAllBe(c => !string.IsNullOrEmpty((string?)c!["displayName"]), id);
        }
    }

    [Fact]
    public void F5_in_Visual_Studio_starts_the_app_host()
    {
        // Visual Studio starts the project marked DefaultStartup, else the first one of the solution
        var projects = File.ReadAllLines(Path.Combine(Config, "..", "MyApp.slnx")).Where(l => l.Contains("<Project ", StringComparison.Ordinal)).ToList();

        projects[0].Trim().ShouldBe("<Project Path=\"src/MyApp.AppHost/MyApp.AppHost.csproj\" DefaultStartup=\"true\" />");
        projects.Count(p => p.Contains("DefaultStartup", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public void The_localized_template_texts_are_the_translations_of_the_tools()
    {
        var write = Environment.GetEnvironmentVariable("COWORKEE_WRITE_TEMPLATE_TEXTS") == "1";
        foreach (var (language, _) in Translations.Languages.Where(l => l.Code != "en"))
        {
            var file = Path.Combine(Config, "localize", $"templatestrings.{language}.json");
            var expected = Localized(language).ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
            if (write)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, expected);
            }

            File.Exists(file).ShouldBeTrue($"{file} is missing; run the tests with COWORKEE_WRITE_TEMPLATE_TEXTS=1");
            File.ReadAllText(file).ReplaceLineEndings("\n").ShouldBe(expected, $"{file} differs from the translations; run the tests with COWORKEE_WRITE_TEMPLATE_TEXTS=1");
        }
    }

    [Fact]
    public void German_template_texts_cover_the_options_visual_studio_shows()
    {
        var german = Localized("de");

        ((string?)german["symbols/samples/displayName"]).ShouldBe("Beispielmodule");
        ((string?)german["symbols/colorMode/choices/system/displayName"]).ShouldNotBeNull();
        ((string?)german["description"]).ShouldNotBeNull();
    }

    // the keys of templatestrings.<culture>.json; only texts with a translation, the others stay English
    private static JsonObject Localized(string language)
    {
        var texts = new JsonObject();
        void Add(string key, string? english)
        {
            if (english is not null && Translations.Get(language, english) is var translated && translated != english)
            {
                texts[key] = translated;
            }
        }

        Add("description", (string?)Template["description"]);
        foreach (var (id, symbol) in Parameters)
        {
            Add($"symbols/{id}/displayName", (string?)symbol!["displayName"]);
            // the hint of a dependent option is translated on its own
            if (OptionCatalog.TemplateDescription(OptionCatalog.Find(id)!, text => Translations.Get(language, text)) is var description && description != (string?)symbol["description"])
            {
                texts[$"symbols/{id}/description"] = description;
            }

            foreach (var choice in symbol["choices"]?.AsArray() ?? [])
            {
                Add($"symbols/{id}/choices/{(string)choice!["choice"]!}/displayName", (string?)choice["displayName"]);
            }
        }

        return texts;
    }

    [GeneratedRegex("[A-Za-z]+(?=\\s*(&&|\\|\\||==|\\)|$))")]
    private static partial Regex Identifier();
}
