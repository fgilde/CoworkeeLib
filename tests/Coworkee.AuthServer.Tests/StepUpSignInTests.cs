using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Coworkee.AuthServer.Tests;

/// <summary>The environment view asks for a sign-in no older than 5 minutes: the tokens say when the user signed in, and a client can ask for a new one.</summary>
public sealed class StepUpSignInTests(AuthApp app) : IAsyncLifetime
{
    private const string Email = "admin@acme.test";
    private const string Password = "Admin#12345";

    public async ValueTask InitializeAsync() => await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tokens_carry_the_time_of_the_interactive_sign_in()
    {
        var before = app.Clock.GetUtcNow().ToUnixTimeSeconds();

        var tokens = await new OidcFlow(app).SignInAsync(Email, Password);

        AuthTime(tokens, "access_token").ShouldBeInRange(before, before + 5);
        AuthTime(tokens, "id_token").ShouldBe(AuthTime(tokens, "access_token"));
    }

    // the api lets only the app's own web client into the environment view (Coworkee:EnvironmentView:Clients) and reads it from the access token's
    // client_id: without the claim the owner would be locked out of the page
    [Fact]
    public async Task The_access_token_of_the_code_flow_names_the_web_client()
    {
        var tokens = await new OidcFlow(app).SignInAsync(Email, Password);

        var access = new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString());
        access.Claims.Single(c => c.Type == "client_id").Value.ShouldBe(AuthApp.ClientId);
        access.Claims.Single(c => c.Type == "sub").Value.ShouldNotBe(AuthApp.ClientId);
    }

    [Fact]
    public async Task A_refresh_keeps_the_time_of_the_sign_in()
    {
        var flow = new OidcFlow(app);
        var tokens = await flow.SignInAsync(Email, Password);
        app.Clock.Shift = TimeSpan.FromMinutes(10);

        var response = await flow.RefreshAsync(tokens);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var refreshed = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;

        AuthTime(refreshed, "access_token").ShouldBe(AuthTime(tokens, "access_token"));
    }

    [Fact]
    public async Task A_new_authorization_without_a_new_sign_in_keeps_the_time_too()
    {
        var flow = new OidcFlow(app);
        var tokens = await flow.SignInAsync(Email, Password);
        app.Clock.Shift = TimeSpan.FromMinutes(10);

        var again = await flow.RedeemAsync(await flow.FollowAsync(await flow.AuthorizeAsync()));

        AuthTime(again, "access_token").ShouldBe(AuthTime(tokens, "access_token"));
    }

    [Fact]
    public async Task Prompt_login_and_max_age_zero_sign_in_once_more_and_end_with_a_code()
    {
        var flow = new OidcFlow(app);
        await flow.SignInAsync(Email, Password);
        app.Clock.Shift = TimeSpan.FromMinutes(10);
        flow.Extra["prompt"] = "login";
        flow.Extra["max_age"] = "0";

        var login = await flow.AuthorizeAsync();

        login.Headers.Location!.AbsolutePath.ShouldBe("/Account/Login");
        var returnUrl = QueryHelpers.ParseQuery(login.Headers.Location.Query)["ReturnUrl"].ToString();
        returnUrl.ShouldNotContain("prompt=");
        returnUrl.ShouldNotContain("max_age=");
        returnUrl.ShouldContain("coworkee_reauth=1");
        var tokens = await flow.RedeemAsync(await flow.FollowAsync(await flow.LoginAsync(Email, Password, returnUrl)));
        var now = app.Clock.GetUtcNow().ToUnixTimeSeconds();
        AuthTime(tokens, "id_token").ShouldBeInRange(now - 5, now);
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(3600, false)]
    public async Task A_sign_in_older_than_max_age_asks_for_the_password_again(int maxAge, bool asked)
    {
        var flow = new OidcFlow(app);
        await flow.SignInAsync(Email, Password);
        app.Clock.Shift = TimeSpan.FromMinutes(10);
        flow.Extra["max_age"] = maxAge.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var response = await flow.AuthorizeAsync();

        if (asked)
        {
            response.Headers.Location!.AbsolutePath.ShouldBe("/Account/Login");
        }
        else
        {
            response.Headers.Location!.ToString().ShouldStartWith(AuthApp.RedirectUri);
            response.Headers.Location.Query.ShouldContain("code=");
        }
    }

    [Theory]
    [InlineData("/connect/authorize?client_id=web&coworkee_reauth=1", true)]
    [InlineData("/connect/authorize?client_id=web", false)]
    [InlineData(null, false)]
    public void A_fresh_sign_in_is_asked_of_the_external_provider_too(string? returnUrl, bool fresh) =>
        AuthSessions.AsksForFreshSignIn(returnUrl).ShouldBe(fresh);

    [Fact]
    public void External_providers_are_asked_with_max_age_zero_not_prompt_login()
    {
        var properties = new Microsoft.AspNetCore.Authentication.AuthenticationProperties();

        Coworkee.AuthServer.Pages.Account.LoginModel.AskForFreshSignIn(properties);

        properties.GetParameter<TimeSpan?>("max_age").ShouldBe(TimeSpan.Zero);
        properties.Parameters.ShouldNotContainKey("prompt");
    }

    private static long AuthTime(JsonElement tokens, string token) =>
        long.Parse(new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty(token).GetString()).Claims.Single(c => c.Type == "auth_time").Value,
            System.Globalization.CultureInfo.InvariantCulture);
}
