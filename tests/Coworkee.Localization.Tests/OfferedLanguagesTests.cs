using System.Net.Http.Json;
using Coworkee.Application.Localization;
using Coworkee.Contracts.Localization;
using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Localization.Tests;

public sealed class OfferedLanguagesTests(LocalizationApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_enabled_languages_are_offered_with_native_names()
    {
        var options = app.App.Services.GetRequiredService<IOptions<LocalizationOptions>>().Value;
        options.Languages = ["en", "de", "fr"];
        try
        {
            var setup = await app.SetupAsync();
            (await app.As(setup.AdminUserId, setup.TenantId).PutAsJsonAsync("/api/v1/localization/languages/fr/enabled", new SetLanguageEnabledRequest(false), Ct))
                .EnsureSuccessStatusCode();

            // as the account pages ask: no signed-in user
            using var anonymous = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = app.App.Services.CreateAsyncScope();
            var offered = await scope.ServiceProvider.GetRequiredService<IOfferedLanguages>().GetAsync(Ct);

            offered.ShouldBe([new OfferedLanguage("de", "Deutsch"), new OfferedLanguage("en", "English")]);
        }
        finally
        {
            options.Languages = [];
        }
    }

    [Fact]
    public void Names_are_native_capitalised_and_unknown_cultures_left_out() =>
        OfferedLanguage.For(["fr", "xx-INVALID", "", "de", "FR"]).ShouldBe([new OfferedLanguage("de", "Deutsch"), new OfferedLanguage("fr", "Français")]);
}
