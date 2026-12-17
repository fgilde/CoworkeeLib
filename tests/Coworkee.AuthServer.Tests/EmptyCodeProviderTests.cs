using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

/// <summary>
/// What a deployment leaves when its optional provider parameters stay empty: google with empty values (a Compose .env), apple with its type alone
/// (an unset optional parameter sets no variable).
/// </summary>
public sealed class AuthAppWithEmptyProviders : AuthApp
{
    protected override IReadOnlyDictionary<string, string?> MoreSettings => new Dictionary<string, string?>
    {
        ["Coworkee:Auth:External:Providers:google:Type"] = "Google",
        ["Coworkee:Auth:External:Providers:google:ClientId"] = "",
        ["Coworkee:Auth:External:Providers:google:ClientSecret"] = "",
        ["Coworkee:Auth:External:Providers:apple:Type"] = "Apple",
    };
}

public sealed class EmptyCodeProviderTests(AuthAppWithEmptyProviders app) : IClassFixture<AuthAppWithEmptyProviders>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_auth_server_starts_and_offers_no_provider_without_its_values()
    {
        var page = await app.Browser().GetStringAsync("/Account/Login", TestContext.Current.CancellationToken);

        page.ShouldContain("data-provider=\"keycloak\"");
        page.ShouldNotContain("data-provider=\"google\"");
        page.ShouldNotContain("data-provider=\"apple\"");
        var schemes = app.App.Services.GetRequiredService<IAuthenticationSchemeProvider>();
        (await schemes.GetSchemeAsync("google")).ShouldBeNull();
        (await schemes.GetSchemeAsync("apple")).ShouldBeNull();
    }
}
