using System.Net;
using Coworkee.Account;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Coworkee.Identity.Users.Fields;
using Coworkee.Localization.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>An auth host with CoworkeeTextsModule: the app's language files translate its user fields, the language switch offers the app's languages.</summary>
public sealed class AppTextsTests(AuthAppWithTexts app) : IClassFixture<AuthAppWithTexts>, IAsyncLifetime
{
    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private AuthServerOptions Options => app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await app.SetupAsync();
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");
    }

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        Options.Design = new SignInDesign();
        await app.InDbAsync(db => db.Set<Language>().ExecuteDeleteAsync(Ct));
        var cache = app.App.Services.GetRequiredService<HybridCache>();
        await cache.RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
        await cache.RemoveAsync("coworkee:auth-languages", Ct);
    }

    [Fact]
    public async Task Labels_of_the_apps_fields_come_from_its_language_files()
    {
        new UserFieldsBuilder(Code)
            .Text("company", "Company").Required().OnRegistration(UserFieldStep.Account)
            .Consent("terms", "I agree to the [terms].", link: "/terms").Required().OnRegistration(UserFieldStep.Account);

        var html = WebUtility.HtmlDecode(await GetAsync("/Account/Register", "de"));

        html.ShouldContain("Firma");
        html.ShouldContain("Ich stimme den <a href=\"/terms\" target=\"_blank\" rel=\"noopener\">Bedingungen</a> zu.");
        html.ShouldNotContain(">Company<");
    }

    [Fact]
    public async Task The_language_switch_offers_the_apps_enabled_languages()
    {
        await app.InDbAsync(db =>
        {
            db.AddRange(new Language { Culture = "en", Name = "English", IsEnabled = true, IsDefault = true },
                new Language { Culture = "de", Name = "Deutsch", IsEnabled = true }, new Language { Culture = "fr", Name = "Français", IsEnabled = false });
            return db.SaveChangesAsync(Ct);
        });
        await app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-languages", Ct);
        Options.Design = new SignInDesign { Layout = SignInLayouts.Card, LanguageSwitch = SignInLanguageSwitch.Globe };

        var html = await GetAsync("/Account/Login", "de");

        html.ShouldContain("lang=\"en\">English</a>");
        html.ShouldContain("lang=\"de\" aria-current=\"true\">Deutsch</a>");
        html.ShouldNotContain("culture=fr");
        html.ShouldNotContain("culture=es");
        using var refused = await app.Browser().GetAsync("/Account/Language?culture=fr&returnUrl=%2FAccount%2FLogin", Ct);
        refused.Headers.Contains("Set-Cookie").ShouldBeFalse();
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
