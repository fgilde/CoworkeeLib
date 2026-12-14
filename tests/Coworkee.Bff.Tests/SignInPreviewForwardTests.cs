namespace Coworkee.Bff.Tests;

/// <summary>The preview frame of the Sign-in page reaches the auth server's preview of the chosen page, with a light or dark mode and nothing else.</summary>
public sealed class SignInPreviewForwardTests
{
    private const string Design = "%7B%22layout%22%3A%22Card%22%7D";

    [Theory]
    [InlineData(null, "/Account/Preview?design=" + Design)]
    [InlineData("login", "/Account/Preview?design=" + Design)]
    [InlineData("register", "/Account/Preview/Register?design=" + Design)]
    [InlineData("forgot", "/Account/Preview/ForgotPassword?design=" + Design)]
    [InlineData("external", "/Account/Preview?design=" + Design + "&state=external")]
    [InlineData("../x", "/Account/Preview?design=" + Design)]
    public void Preview_pages_and_modes_reach_the_auth_server(string? page, string target)
    {
        BffExtensions.SignInPreviewTarget("{\"layout\":\"Card\"}", page, null).ShouldBe(target);
        BffExtensions.SignInPreviewTarget("{\"layout\":\"Card\"}", page, "dark").ShouldBe(target + "&mode=dark");
        BffExtensions.SignInPreviewTarget("{\"layout\":\"Card\"}", page, "light").ShouldBe(target + "&mode=light");
        BffExtensions.SignInPreviewTarget("{\"layout\":\"Card\"}", page, "evil").ShouldBe(target);
    }
}
