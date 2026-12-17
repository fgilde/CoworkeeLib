using System.Net;
using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Coworkee.Theming;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>An app that sets none of the sign-in blocks shows the account pages and sends the policy exactly as before them (Pins/).</summary>
public sealed class UnsetBlocksPinTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Pages => [.. SignInLayouts.All.SelectMany(layout => new[] { "Login", "Register", "ForgotPassword" }.Select(page => (layout, page)))];

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await app.SetSettingAsync("Account.AllowRegistration", "true");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:settings", Ct);
        await ForgetBrandingAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Options.Design = new SignInDesign();
        await ForgetBrandingAsync();
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Unset_blocks_render_todays_markup_byte_for_byte(string layout, string page)
    {
        Options.Design = new SignInDesign { Layout = layout };

        Pins.ShouldMatch(Pins.Normalize(await GetAsync($"/Account/{page}")), $"{layout.ToLowerInvariant()}-{page.ToLowerInvariant()}.html");
    }

    // the head carries the theme's colors and, with a font block, its faces: without blocks it is the head of before
    [Theory]
    [InlineData("Card")]
    [InlineData("Split")]
    public async Task Unset_blocks_keep_todays_head(string layout)
    {
        Options.Design = new SignInDesign { Layout = layout };

        Pins.ShouldMatch(Pins.Head(await GetAsync("/Account/Login")), $"{layout.ToLowerInvariant()}-login-head.html");
    }

    [Fact]
    public async Task A_named_design_chosen_by_the_default_theme_renders_todays_markup()
    {
        Options.Design = new SignInDesign
        {
            Layout = SignInLayouts.Split,
            Designs = [new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Stack, BackgroundUrl = "https://media.test/sky.jpg", BackgroundDim = 30 }],
        };
        var palette = JsonSerializer.SerializeToElement(new { Primary = "#123456" });
        var created = await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateTheme(new ThemeRequest("Night", palette, palette, null, null, null, null,
            Options: JsonSerializer.SerializeToElement(new Dictionary<string, string> { [SignInDesign.ThemeOption] = "night" }))));
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetDefaultTheme(created.Value.Id))).IsSuccess.ShouldBeTrue();
        await ForgetBrandingAsync();

        Pins.ShouldMatch(Pins.Normalize(await GetAsync("/Account/Login")), "named-login.html");
    }

    [Fact]
    public async Task The_policy_is_unchanged_without_font_addresses()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, MediaUrl = "https://media.test/hero.jpg", BackgroundUrl = "https://media.test/sky.mp4" };

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);

        // form-action lists the registered clients, which other tests of the run add
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        Pins.ShouldMatch(policy[..policy.IndexOf("; form-action", StringComparison.Ordinal)], "csp.txt");
    }

    private async Task<string> GetAsync(string path)
    {
        using var response = await app.Browser().GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private ValueTask ForgetBrandingAsync() => app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-branding", Ct);
}
