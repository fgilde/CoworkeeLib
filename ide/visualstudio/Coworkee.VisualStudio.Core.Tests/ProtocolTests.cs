namespace Coworkee.VisualStudio.Core.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public void Every_host_message_parses()
    {
        Protocol.Parse("""{"url":"http://127.0.0.1:5000/?token=abc"}""").ShouldBeOfType<UrlMessage>().Url.ShouldBe("http://127.0.0.1:5000/?token=abc");

        var open = Protocol.Parse("""{"open":"C:/a/b.cs","line":12}""").ShouldBeOfType<OpenMessage>();
        open.Path.ShouldBe("C:/a/b.cs");
        open.Line.ShouldBe(12);
        Protocol.Parse("""{"open":"C:/a/b.cs"}""").ShouldBeOfType<OpenMessage>().Line.ShouldBeNull();

        var notify = Protocol.Parse("""{"notify":"Größe","level":"warning"}""").ShouldBeOfType<NotifyMessage>();
        notify.Text.ShouldBe("Größe");
        notify.Level.ShouldBe("warning");

        Protocol.Parse("""{"reloadSolution":true,"files":["x","y"]}""").ShouldBeOfType<ReloadSolutionMessage>().Files.ShouldBe(["x", "y"]);

        var version = Protocol.Parse("""{"version":"0.1.56","latest":"0.1.57"}""").ShouldBeOfType<VersionMessage>();
        version.Version.ShouldBe("0.1.56");
        version.Latest.ShouldBe("0.1.57");
        Protocol.Parse("""{"version":"0.1.56"}""").ShouldBeOfType<VersionMessage>().Latest.ShouldBeNull();
    }

    [Theory]
    [InlineData("x")]
    [InlineData("{}")]
    [InlineData("""{"open":1}""")]
    [InlineData("[1]")]
    [InlineData("""{"somethingNew":true}""")]
    public void Broken_lines_are_unknown(string line) => Protocol.Parse(line).ShouldBeOfType<UnknownMessage>().Line.ShouldBe(line);

    [Fact]
    public void Theme_and_navigate_are_single_lines()
    {
        Protocol.Theme(new ThemeInfo { Dark = true, Accent = "#0078d4", Background = "#1e1e1e", Foreground = "#f1f1f1", Font = "Segoe UI", FontSize = 12 })
            .ShouldBe("""{"theme":"dark","accent":"#0078d4","background":"#1e1e1e","foreground":"#f1f1f1","font":"Segoe UI","fontSize":12}""");
        Protocol.Theme(new ThemeInfo { Dark = false, FontSize = 9.5 }).ShouldContain("\"theme\":\"light\"");
        Protocol.Theme(new ThemeInfo { FontSize = 9.5 }).ShouldContain("\"fontSize\":9.5");
        Protocol.Navigate("/entities/new?module=Sales").ShouldBe("""{"navigate":"/entities/new?module=Sales"}""");
    }

    [Theory]
    [InlineData("http://127.0.0.1:5123/texts?x=1", true)]
    [InlineData("HTTP://127.0.0.1:5123/", true)]
    [InlineData("http://127.0.0.1:51234/", false)]
    [InlineData("http://127.0.0.1:5123@evil.example/", false)]
    [InlineData("https://127.0.0.1:5123/", false)]
    [InlineData("http://localhost:5123/", false)]
    [InlineData("about:blank", false)]
    public void Only_the_host_itself_is_the_same_origin(string target, bool same) =>
        Protocol.SameOrigin(target, "http://127.0.0.1:5123/?token=t").ShouldBe(same);

    [Fact]
    public void Without_a_host_nothing_is_the_same_origin() => Protocol.SameOrigin("http://127.0.0.1:5123/", null).ShouldBeFalse();

    [Fact]
    public void Dark_backgrounds_are_told_apart_from_light_ones()
    {
        ThemeInfo.IsDark(0x1e, 0x1e, 0x1e).ShouldBeTrue();
        ThemeInfo.IsDark(0xf5, 0xf5, 0xf5).ShouldBeFalse();
        ThemeInfo.IsDark(0xee, 0xee, 0xf2).ShouldBeFalse();
        ThemeInfo.Hex(0, 0x78, 0xd4).ShouldBe("#0078d4");
    }
}
