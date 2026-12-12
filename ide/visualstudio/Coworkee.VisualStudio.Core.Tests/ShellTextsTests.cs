using System.Text.RegularExpressions;

namespace Coworkee.VisualStudio.Core.Tests;

public sealed class ShellTextsTests
{
    private static readonly string[] Required =
    [
        "CliMissing", "CliTooOld", "NoSdk", "Install", "Update", "DownloadSdk", "Installing", "InstallFailed", "UpdateAvailable", "OpenUpdate",
        "HostStopped", "Restart", "OpenInBrowser", "WebViewMissing", "Starting", "NoSolution", "Ready",
    ];

    [Fact]
    public void Every_shell_text_exists_in_every_language()
    {
        ShellTexts.Languages.ShouldBe(["en", "de", "fr", "es", "it", "nl", "pl", "pt"]);
        ShellTexts.Keys.ShouldBe(Required, ignoreOrder: true);
        foreach (var key in Required)
        {
            var english = ShellTexts.Get("en", key);
            var placeholders = Placeholders(english);
            foreach (var language in ShellTexts.Languages)
            {
                var text = ShellTexts.Get(language, key);
                text.ShouldNotBeNullOrWhiteSpace($"{language} {key}");
                Placeholders(text).ShouldBe(placeholders, $"{language} {key}");
                if (language != "en" && key is not ("Restart" or "Install") && english.Length > 12)
                {
                    text.ShouldNotBe(english, $"{language} {key} is not translated");
                }
            }
        }
    }

    [Fact]
    public void Other_languages_fall_back_to_English_and_German_says_du()
    {
        ShellTexts.Get("ja", "Restart").ShouldBe("Restart");
        ShellTexts.Get("DE", "Restart").ShouldBe("Neu starten");
        ShellTexts.Get("de", "HostStopped").ShouldContain("Starte es neu");
        ShellTexts.Format("de", "CliTooOld", "0.1.56", CliCheck.MinimumVersion).ShouldBe("Coworkee-CLI 0.1.56 ist installiert; die Coworkee-Erweiterung braucht 0.1.57 oder neuer.");
        ShellTexts.Get("en", "Unknown").ShouldBe("Unknown");
    }

    private static string[] Placeholders(string text) => Regex.Matches(text, @"\{\d\}").Select(m => m.Value).OrderBy(v => v).ToArray();
}
