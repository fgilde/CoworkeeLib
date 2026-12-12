using Coworkee.Client.Blazor.Monitoring;

namespace Coworkee.Client.Blazor.Tests;

public sealed class DotEnvTests
{
    [Fact]
    public void Quotes_and_escapes_what_a_dotenv_parser_would_split()
    {
        var text = DotEnv.Format(
        [
            ("A", "plain", null),
            ("B", "a b", null),
            ("C", "x#y", null),
            ("D", "say \"hi\"", null),
            ("E", "l1\nl2", null),
            ("F", @"c:\dir", null),
            ("G", "", null),
            ("H", null, "https://fake.vault.azure.net/secrets/x"),
            ("I", "Server=fake;Password=p", null),
            ("J", "it's", null),
            ("K", "l1\r\nl2", null),
            ("L", "pa$$word", null),
            ("M", "it's $HOME", null),
        ]);

        text.Split('\n').ShouldBe(
        [
            "A=plain",
            "B=\"a b\"",
            "C=\"x#y\"",
            "D=\"say \\\"hi\\\"\"",
            "E=\"l1\\nl2\"",
            @"F=""c:\\dir""",
            "G=",
            "# H: Key Vault https://fake.vault.azure.net/secrets/x",
            "I=Server=fake;Password=p",
            "J=\"it's\"",
            "K=\"l1\\r\\nl2\"",
            "L='pa$$word'",
            @"M='it\'s $HOME'",
            "",
        ]);
    }
}
