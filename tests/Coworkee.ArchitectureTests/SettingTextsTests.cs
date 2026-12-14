using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.ArchitectureTests;

/// <summary>
/// The settings page shows each setting's name and the label of each choice (SettingsModel.ChoiceLabel: the definition's label, else the value) through the
/// client's texts; no L["..."] names them, so the literal-keys guard cannot see them. Covers the definitions of every library module.
/// </summary>
public sealed partial class SettingTextsTests
{
    // product names keep their own spelling
    private static readonly HashSet<string> Brands = new(StringComparer.Ordinal) { "TipTap", "OpenAI", "Azure OpenAI", "OpenRouter", "DeepSeek", "xAI Grok", "LibreTranslate", "MyMemory", "DeepL", "SendGrid" };

    [Fact]
    public void Every_setting_name_and_choice_has_a_German_text()
    {
        var german = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(GermanTexts()))!;
        var definitions = Definitions();

        var texts = definitions.Select(d => d.DisplayName).Concat(definitions.SelectMany(Labels)).Distinct(StringComparer.Ordinal).ToList();

        texts.ShouldContain("Sign-in methods");
        texts.ShouldContain("Both");
        texts.ShouldContain("Signed in");
        texts.Where(t => !german.ContainsKey(t)).ShouldBeEmpty("add the text to Coworkee.Localization's de.json and every language file");
    }

    [Fact]
    public void Choices_show_readable_english_not_their_ids()
    {
        var raw = Definitions().SelectMany(d => Labels(d).Select(label => $"{d.Name}: {label}"))
            .Where(l => l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..] is var label && !Brands.Contains(label) && Id().IsMatch(label))
            .ToList();

        raw.ShouldBeEmpty("give the setting ChoiceLabels with readable English");
    }

    // what a choice shows in English
    private static IEnumerable<string> Labels(SettingDefinition d) =>
        d.Type is SettingType.Choice or SettingType.MultiChoice ? (d.Choices ?? []).Select(c => d.ChoiceLabels?.GetValueOrDefault(c) ?? c) : [];

    // lower case first, or two words run together (endOldest, EndOldest, sendGrid)
    [GeneratedRegex("^[a-z]|[a-z][A-Z]")]
    private static partial Regex Id();

    private static IReadOnlyList<SettingDefinition> Definitions()
    {
        // with an external provider and the API documentation on, so the settings that show only then are defined too
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:Auth:External:Providers:keycloak:Authority"] = "https://id.test",
        }).Build();
        var contributors = AppDomain.CurrentDomain.GetAssemblies()
            .Concat(Directory.EnumerateFiles(AppContext.BaseDirectory, "Coworkee.*.dll").Select(Assembly.LoadFrom))
            .Distinct()
            .Where(a => a.GetName().Name is { } name && name.StartsWith("Coworkee.", StringComparison.Ordinal) && !name.EndsWith("Tests", StringComparison.Ordinal))
            .SelectMany(a => a.GetTypes())
            .Where(t => typeof(ISettingDefinitionContributor).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false, ContainsGenericParameters: false })
            .Select(t => (ISettingDefinitionContributor)Create(t, configuration))
            .ToList();
        contributors.Count.ShouldBeGreaterThan(15);
        // internal to Coworkee.Settings
        var manager = Activator.CreateInstance(typeof(ISettingDefinitionManager).Assembly.GetType("Coworkee.Settings.SettingDefinitionManager", throwOnError: true)!,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, [contributors, configuration], null);
        return ((ISettingDefinitionManager)manager!).All;
    }

    private static object Create(Type type, IConfiguration configuration)
    {
        var constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).OrderByDescending(c => c.GetParameters().Length).First();
        return constructor.Invoke([.. constructor.GetParameters().Select(p => Argument(p, configuration))]);
    }

    private static object? Argument(ParameterInfo parameter, IConfiguration configuration) => parameter.ParameterType switch
    {
        var t when t == typeof(bool) => true,
        var t when t == typeof(IConfiguration) => configuration,
        var t when t == typeof(ApiDocsOptions) => new ApiDocsOptions(true, [], ""),
        // contributors that read registrations (retention targets) see none: their names come from the modules' own texts
        var t when t == typeof(IServiceScopeFactory) => new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        var t when t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IOptions<>) =>
            typeof(Options).GetMethod(nameof(Options.Create))!.MakeGenericMethod(t.GetGenericArguments()[0]).Invoke(null, [Activator.CreateInstance(t.GetGenericArguments()[0])]),
        _ when parameter.HasDefaultValue => parameter.DefaultValue,
        var t => throw new InvalidOperationException($"{parameter.Member.DeclaringType}: no test value for {t}; add one here."),
    };

    private static string GermanTexts()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx")))
        {
            root = root.Parent!;
        }

        return Path.Combine(root.FullName, "src", "Coworkee.Localization", "Localization", "de.json");
    }
}
