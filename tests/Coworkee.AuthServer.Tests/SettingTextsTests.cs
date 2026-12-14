using System.Text.Json;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

/// <summary>
/// The settings page shows each setting's name and the label of each choice through the client's texts (SettingsModel.ChoiceLabel); no L["..."] names them,
/// so the literal-keys guard cannot see them. Every definition of this host (the auth server with the account, settings and OAuth modules) has German texts.
/// </summary>
public sealed class SettingTextsTests(AuthApp app)
{
    // texts without a German entry before this guard came (hidden user settings, brand names, mail provider ids and regions, settings of other pages);
    // the list must not grow, and an entry goes once its text exists
    private static readonly string[] KnownGaps =
    [
        "Saved table views", "Search on the client or the server", "Report views", "OneDrive", "Dropbox", "Cache duration (minutes)", "Refresh after (minutes)",
        "Refresh in the background", "Captcha providers", "smtp", "sendGrid", "mailgun", "mailchimp", "us", "eu", "EndOldest", "Refuse", "light", "dark",
    ];

    [Fact]
    public void Every_setting_name_and_choice_has_a_German_text()
    {
        var german = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(GermanTexts()))!;
        var definitions = app.App.Services.GetRequiredService<ISettingDefinitionManager>().All;

        var texts = definitions.Select(d => d.DisplayName)
            .Concat(definitions.Where(d => d.Type is SettingType.Choice or SettingType.MultiChoice)
                .SelectMany(d => (d.Choices ?? []).Select(c => d.ChoiceLabels?.GetValueOrDefault(c) ?? c)))
            .Distinct(StringComparer.Ordinal).ToList();

        var missing = texts.Where(t => !german.ContainsKey(t)).ToList();
        definitions.Count.ShouldBeGreaterThan(20);
        texts.ShouldContain("Sign-in methods");
        texts.ShouldContain("Both");
        missing.Except(KnownGaps, StringComparer.Ordinal).ShouldBeEmpty("add the text to Coworkee.Localization's de.json and every language file");
        KnownGaps.Except(missing, StringComparer.Ordinal).ShouldBeEmpty("these texts exist now: remove them from KnownGaps");
    }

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
