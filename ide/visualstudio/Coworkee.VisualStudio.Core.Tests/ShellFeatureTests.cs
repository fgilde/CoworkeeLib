namespace Coworkee.VisualStudio.Core.Tests;

public sealed class ShellFeatureTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5000/?token=abc", "/texts", "http://127.0.0.1:5000/texts?token=abc")]
    [InlineData("http://127.0.0.1:5000/?token=abc", "/entities/new?module=Sales", "http://127.0.0.1:5000/entities/new?module=Sales&token=abc")]
    [InlineData("http://127.0.0.1:5000/", "modules/new", "http://127.0.0.1:5000/modules/new")]
    public void A_page_opens_with_the_token_of_the_first_url(string url, string path, string expected) =>
        Protocol.PageUrl(url, path).ShouldBe(expected);

    [Fact]
    public void A_newer_version_is_told_by_numbers_not_text()
    {
        CliCheck.IsNewer("0.1.10", "0.1.9").ShouldBeTrue();
        CliCheck.IsNewer("0.1.57", null).ShouldBeTrue();
        CliCheck.IsNewer("0.1.56", "0.1.56").ShouldBeFalse();
        CliCheck.IsNewer(null, "0.1.56").ShouldBeFalse();
        CliCheck.IsNewer("0.1.55", "0.1.56-preview.1").ShouldBeFalse();
    }
}
