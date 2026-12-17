using System.Net;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

public sealed class LanguageSwitchTests(AuthApp app) : IAsyncLifetime
{
    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await app.SetupAsync();
        await app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-branding", Ct);
    }

    public ValueTask DisposeAsync()
    {
        Options.Design = new SignInDesign();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Globe_lists_the_languages_and_marks_the_current()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, LanguageSwitch = SignInLanguageSwitch.Globe };

        var html = await GetAsync("/Account/Login", "de");

        html.ShouldContain("<details class=\"language-switch globe\" data-testid=\"language-switch\">");
        html.ShouldContain("<summary aria-label=\"Sprache\" title=\"Sprache\">");
        html.ShouldContain("lang=\"en\">English</a>");
        html.ShouldContain("lang=\"de\" aria-current=\"true\">Deutsch</a>");
        html.ShouldContain("href=\"/Account/Language?culture=fr&amp;returnUrl=%2FAccount%2FLogin\"");
    }

    [Fact]
    public async Task List_shows_the_links_in_a_row()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Split, LanguageSwitch = SignInLanguageSwitch.List };

        var html = await GetAsync("/Account/ForgotPassword", "en");

        html.ShouldContain("<nav class=\"language-switch list\" aria-label=\"Language\" data-testid=\"language-switch\">");
        html.ShouldContain("lang=\"en\" aria-current=\"true\">English</a>");
        html.ShouldContain("returnUrl=%2FAccount%2FForgotPassword");
        html.ShouldNotContain("<details class=\"language-switch");
    }

    // a link in the admin's preview would set the admin's own language cookie
    [Fact]
    public async Task The_preview_shows_the_switch_with_inert_links()
    {
        var design = Uri.EscapeDataString("""{"layout":"Card","languageSwitch":"List"}""");
        using var request = new HttpRequestMessage(HttpMethod.Get, SignInPreview.Path + "?design=" + design);
        request.Headers.Add("Sec-Fetch-Dest", "iframe");

        using var response = await app.Browser().SendAsync(request, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        html.ShouldContain("data-testid=\"language-switch\"");
        html.ShouldContain("<a lang=\"de\">Deutsch</a>");
        html.ShouldNotContain("/Account/Language");
    }

    [Fact]
    public async Task Hidden_shows_no_switch()
    {
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, LanguageSwitch = SignInLanguageSwitch.Hidden };

        (await GetAsync("/Account/Login", "en")).ShouldNotContain("language-switch");
    }

    [Fact]
    public async Task Choosing_a_language_keeps_it_for_the_next_pages()
    {
        using var response = await app.Browser().GetAsync("/Account/Language?culture=fr&returnUrl=%2FAccount%2FLogin", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldBe("/Account/Login");
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(".AspNetCore.Culture=", StringComparison.Ordinal));
        cookie.ShouldStartWith(".AspNetCore.Culture=c%3Den%7Cuic%3Dfr;");
        cookie.ShouldContain("samesite=lax", Case.Insensitive);

        using var next = new HttpRequestMessage(HttpMethod.Get, "/Account/Login");
        next.Headers.Add("Cookie", cookie.Split(';')[0]);
        using var page = await app.Browser().SendAsync(next, Ct);
        (await page.Content.ReadAsStringAsync(Ct)).ShouldContain("<html lang=\"fr\"");
    }

    [Theory]
    [InlineData("https://evil.test")]
    [InlineData("//evil.test")]
    [InlineData("/\evil.test")]
    [InlineData("")]
    public async Task The_language_switch_stays_on_this_site_and_ignores_unknown_cultures(string returnUrl)
    {
        using var response = await app.Browser().GetAsync($"/Account/Language?culture=de&returnUrl={Uri.EscapeDataString(returnUrl)}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldBe("/Account/Login");
    }

    [Theory]
    [InlineData("xx-INVALID")]
    [InlineData("tlh")]
    public async Task Unknown_cultures_set_no_cookie(string culture)
    {
        using var response = await app.Browser().GetAsync($"/Account/Language?culture={culture}&returnUrl=%2FAccount%2FLogin", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task Only_get_chooses_a_language()
    {
        using var response = await app.Browser().PostAsync("/Account/Language?culture=de&returnUrl=%2F", null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Without_the_localization_module_the_shipped_languages_are_offered()
    {
        var languages = await app.App.Services.CreateScope().ServiceProvider.GetRequiredService<SignInLanguages>().GetAsync(Ct);

        languages.Count.ShouldBe(23);
        languages.ShouldContain(l => l.Culture == "en" && l.Name == "English");
        languages.ShouldContain(l => l.Culture == "de" && l.Name == "Deutsch");
        languages.ShouldContain(l => l.Culture == "fr" && l.Name == "Français");
    }

    private async Task<string> GetAsync(string path, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept-Language", language);
        using var response = await app.Browser().SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync(Ct);
    }
}
