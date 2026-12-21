using Coworkee.Contracts;

namespace Coworkee.Reporting.Tests;

public sealed class WebAddressTests
{
    [Theory]
    [InlineData("https://example.com/a.png", true, true)]
    [InlineData("http://example.com", true, true)]
    [InlineData("/media/a.png", false, true)]
    [InlineData("/", false, true)]
    [InlineData("//evil.test/a.png", false, false)]
    [InlineData("/\\evil.test", false, false)]
    [InlineData("javascript:alert(1)", false, false)]
    [InlineData("data:text/html,x", false, false)]
    [InlineData("file:///etc/passwd", false, false)]
    [InlineData("media/a.png", false, false)]
    [InlineData(null, false, false)]
    public void Paths_are_never_web_addresses_also_on_linux(string? value, bool web, bool webOrLocal)
    {
        WebAddress.IsWeb(value).ShouldBe(web);
        WebAddress.IsWebOrLocalPath(value).ShouldBe(webOrLocal);
    }

    [Theory]
    [InlineData("https://api.test/openapi.yaml", "https://api.test/openapi.yaml")]
    [InlineData("file:///etc/passwd", "file:///etc/passwd")]
    [InlineData("/API/swagger.yaml", null)]
    [InlineData("/", null)]
    [InlineData("\\share\\a.yaml", null)]
    [InlineData("API/swagger.yaml", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_path_is_never_absolute_also_where_uri_reads_it_as_a_file(string? value, string? absolute)
    {
        WebAddress.TryAbsolute(value, out var uri).ShouldBe(absolute is not null);
        uri?.AbsoluteUri.ShouldBe(absolute);
    }

    [Fact]
    public void A_path_read_with_the_rules_of_linux_and_the_browser_is_still_a_path()
    {
        // what Uri does on Linux and in WebAssembly, here on every system: "/x" becomes file:///x; TryAbsolute must not follow it
        Uri.TryCreate("file:///API/swagger.yaml", UriKind.Absolute, out var file).ShouldBeTrue();
        file!.IsFile.ShouldBeTrue();
        WebAddress.TryAbsolute(file.AbsolutePath, out _).ShouldBeFalse();
    }
}
