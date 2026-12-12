using System.Text.Json;

namespace Coworkee.Ide.Tests;

public sealed class ProtocolTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Host_messages_are_single_json_lines()
    {
        IdeMessages.Open("C:/a/b.cs", 12).ShouldBe("""{"open":"C:/a/b.cs","line":12}""");
        IdeMessages.Open("C:/a/b.cs", null).ShouldBe("""{"open":"C:/a/b.cs"}""");
        IdeMessages.Version("0.1.56", null).ShouldBe("""{"version":"0.1.56"}""");
        IdeMessages.Version("0.1.56", "0.1.57").ShouldBe("""{"version":"0.1.56","latest":"0.1.57"}""");
        IdeMessages.ReloadSolution(["x"]).ShouldBe("""{"reloadSolution":true,"files":["x"]}""");
        IdeMessages.Notify("Größe \"neu\"", "info").ShouldBe("""{"notify":"Größe \"neu\"","level":"info"}""");
        IdeMessages.Url("http://127.0.0.1:5/?token=a-b_c").ShouldBe("""{"url":"http://127.0.0.1:5/?token=a-b_c"}""");

        foreach (var message in new[] { IdeMessages.Notify("two\nlines", "error"), IdeMessages.Open("C:/a\r\nb.cs", 1) })
        {
            message.ShouldNotContain('\n');
            JsonDocument.Parse(message).RootElement.ValueKind.ShouldBe(JsonValueKind.Object);
        }
    }

    [Fact]
    public void Theme_and_navigate_lines_parse()
    {
        IdeMessages.Parse("""{"theme":"light","accent":"#112233"}""")!.Theme.ShouldBe(new IdeTheme(false, "#112233"));
        IdeMessages.Parse("""{"theme":"dark","background":"#1e1e1e","foreground":"#dddddd","font":"Segoe UI","fontSize":9}""")!.Theme
            .ShouldBe(new IdeTheme(true, null, "#1e1e1e", "#dddddd", "Segoe UI", 9));
        IdeMessages.Parse("""{"navigate":"/texts"}""")!.Navigate.ShouldBe("/texts");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"navigate":"https://evil"}""")]
    [InlineData("""{"navigate":"//evil.example/x"}""")]
    [InlineData("""{"theme":1}""")]
    [InlineData("[1]")]
    public void Broken_or_foreign_lines_are_ignored(string line)
    {
        var input = IdeMessages.Parse(line);

        (input is null || input is { Theme: null, Navigate: null }).ShouldBeTrue();
    }

    [Fact]
    public async Task The_channel_raises_theme_and_navigate_and_keeps_the_theme()
    {
        var channel = new IdeChannel(TextWriter.Null, new IdeTheme(true, "#0078d4", Font: "Segoe UI"));
        var themes = new List<IdeTheme>();
        var pages = new List<string>();
        channel.ThemeChanged += themes.Add;
        channel.NavigateRequested += pages.Add;

        await channel.ReadAsync(new StringReader("""
            {"theme":"light","background":"#ffffff"}
            garbage
            {"navigate":"/entities/new?module=Sales"}
            """), Ct);

        themes.Count.ShouldBe(1);
        pages.ShouldBe(["/entities/new?module=Sales"]);
        channel.Theme.ShouldBe(new IdeTheme(false, "#0078d4", "#ffffff", null, "Segoe UI"));
    }

    [Fact]
    public async Task Concurrent_sends_never_interleave()
    {
        var output = new StringWriter();
        var channel = new IdeChannel(output, new IdeTheme(true));
        var text = new string('x', 1024);

        await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() => channel.Send(IdeMessages.Notify($"{i}{text}", "info")), Ct)));

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        lines.Count.ShouldBe(50);
        lines.ShouldAllBe(l => JsonDocument.Parse(l, default).RootElement.GetProperty("notify").GetString()!.EndsWith(text, StringComparison.Ordinal));
    }

    [Fact]
    public void The_theme_overlays_only_what_the_ide_sent()
    {
        var theme = new IdeTheme(true, "#0078d4", "#1e1e1e", "#dddddd", "Segoe UI", 9).ToMudTheme();

        theme.PaletteDark.Primary.Value.ShouldBe("#0078d4ff");
        theme.PaletteDark.Background.Value.ShouldBe("#1e1e1eff");
        theme.PaletteDark.TextPrimary.Value.ShouldBe("#ddddddff");
        theme.Typography.Default.FontFamily![0].ShouldBe("Segoe UI");
        theme.Typography.Default.FontSize.ShouldBe("12px");
        new IdeTheme(false).ToMudTheme().PaletteLight.Primary.ShouldBe(new MudBlazor.MudTheme().PaletteLight.Primary);
    }
}
