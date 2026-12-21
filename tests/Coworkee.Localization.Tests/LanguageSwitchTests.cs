using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Settings;

namespace Coworkee.Localization.Tests;

public sealed class LanguageSwitchTests(LocalizationApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Cultures_are_switched_on_and_off_and_the_default_stays_on()
    {
        var on = await SwitchAsync("fr-CH", true);

        (on.Language.IsEnabled, on.Translated, on.TranslatorAvailable).ShouldBe((true, 0, false));
        var languages = (await Admin.GetFromJsonAsync<LanguageDto[]>("/api/v1/localization/languages/all", Ct))!;
        languages.Select(l => l.Culture).ShouldBe(["de", "en", "fr-CH"], ignoreOrder: true);

        (await SwitchAsync("fr-CH", false)).Language.IsEnabled.ShouldBeFalse();
        (await app.Anonymous().GetFromJsonAsync<LanguageDto[]>("/api/v1/localization/languages", Ct))!.Select(l => l.Culture).ShouldNotContain("fr-CH");
        (await Admin.PutAsJsonAsync("/api/v1/localization/languages/en/enabled", new SetLanguageEnabledRequest(false), Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task With_a_translator_key_switching_on_translates_what_the_language_lacks()
    {
        (await Admin.PutAsJsonAsync("/api/v1/settings/global",
            new SetSettingsRequest(new Dictionary<string, string?> { [LocalizationSettings.TranslatorKey] = "test-key" }), Ct)).EnsureSuccessStatusCode();

        var on = await SwitchAsync("fr", true);

        on.Translated.ShouldBeGreaterThan(0);
        var texts = (await app.Anonymous().GetFromJsonAsync<TextsDto>("/api/v1/localization/texts/fr", Ct))!.Texts;
        texts["Brands"].ShouldBe("fr:Brands");
        texts.Where(t => t.Key.Contains("{0}", StringComparison.Ordinal)).ShouldAllBe(t => t.Value.Contains("{0}", StringComparison.Ordinal));
        var again = await (await Admin.PostAsync("/api/v1/localization/translations/fr/translate", null, Ct)).Content.ReadFromJsonAsync<TranslateMissingDto>(Ct);
        again!.Translated.ShouldBe(0);
    }

    [Fact]
    public async Task With_another_source_language_texts_start_from_its_wording_and_the_rest_from_english()
    {
        await SetAsync(new()
        {
            [LocalizationSettings.TranslationProvider] = TranslationProviders.LibreTranslate,
            [LocalizationSettings.TranslationEndpoint] = "http://libretranslate.test",
            [LocalizationSettings.TranslationSource] = "de",
        });
        (await Admin.PostAsJsonAsync("/api/v1/localization/missing", new MissingTextsRequest(["Only in English"]), Ct)).EnsureSuccessStatusCode();

        var on = await SwitchAsync("fr", true);

        (on.Translated > 0, on.TranslatorAvailable).ShouldBe((true, true));
        var texts = (await app.Anonymous().GetFromJsonAsync<TextsDto>("/api/v1/localization/texts/fr", Ct))!.Texts;
        texts["Brands"].ShouldBe("fr:de:Marken");
        texts["Only in English"].ShouldBe("fr:en:Only in English");
        texts["Shop::Brands.Title"].ShouldBe("fr:en:Brand names", "not in German: from the English text, not the key");
    }

    [Fact]
    public async Task Keys_that_are_no_english_text_are_translated_from_their_english_text()
    {
        await SetAsync(new()
        {
            [LocalizationSettings.TranslationProvider] = TranslationProviders.LibreTranslate,
            [LocalizationSettings.TranslationEndpoint] = "http://libretranslate.test",
        });
        (await Admin.PostAsJsonAsync("/api/v1/localization/missing", new MissingTextsRequest(["Only in English"]), Ct)).EnsureSuccessStatusCode();

        (await SwitchAsync("fr", true)).Translated.ShouldBeGreaterThan(0);

        var texts = (await app.Anonymous().GetFromJsonAsync<TextsDto>("/api/v1/localization/texts/fr", Ct))!.Texts;
        texts["Shop::Brands.Title"].ShouldBe("fr:en:Brand names");
        texts["Only in English"].ShouldBe("fr:en:Only in English");
    }

    [Fact]
    public async Task Without_automatic_translation_switching_on_translates_nothing_until_asked()
    {
        await SetAsync(new()
        {
            [LocalizationSettings.TranslationProvider] = TranslationProviders.LibreTranslate,
            [LocalizationSettings.TranslationEndpoint] = "http://libretranslate.test",
            [LocalizationSettings.AutoTranslate] = "false",
        });

        (await SwitchAsync("it", true)).Translated.ShouldBe(0);

        var asked = await (await Admin.PostAsync("/api/v1/localization/translations/it/translate", null, Ct)).Content.ReadFromJsonAsync<TranslateMissingDto>(Ct);
        asked!.Translated.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_typed_text_is_translated_into_the_languages_of_the_app_only_with_a_service_and_only_with_the_translate_permission()
    {
        var request = new TranslateTextRequest("Moving customer", "en", ["de", "fr", "en"]);
        await SwitchAsync("fr", true);
        (await app.Anonymous().PostAsJsonAsync("/api/v1/localization/translate", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        // a signed-in user without Localization.Translate: no free translation (or AI) proxy, and no button
        var plain = app.As(Guid.CreateVersion7(), _setup.TenantId);
        (await plain.PostAsJsonAsync("/api/v1/localization/translate", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Admin.GetFromJsonAsync<TranslationAvailableDto>("/api/v1/localization/translate", Ct))!.Available.ShouldBeFalse();
        var none = await (await Admin.PostAsJsonAsync("/api/v1/localization/translate", request, Ct)).Content.ReadFromJsonAsync<TranslatedTextDto>(Ct);
        none!.Texts.ShouldBeEmpty();

        await SetAsync(new()
        {
            [LocalizationSettings.TranslationProvider] = TranslationProviders.LibreTranslate,
            [LocalizationSettings.TranslationEndpoint] = "http://libretranslate.test",
        });

        (await Admin.GetFromJsonAsync<TranslationAvailableDto>("/api/v1/localization/translate", Ct))!.Available.ShouldBeTrue();
        var user = Admin;
        var translated = await (await user.PostAsJsonAsync("/api/v1/localization/translate", request, Ct)).Content.ReadFromJsonAsync<TranslatedTextDto>(Ct);
        // the language of the text itself is not asked again
        translated!.Texts.OrderBy(t => t.Key).Select(t => $"{t.Key}={t.Value}").ShouldBe(["de=de:en:Moving customer", "fr=fr:en:Moving customer"]);
        (await user.PostAsJsonAsync("/api/v1/localization/translate", request with { Text = new string('x', 2001) }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await user.PostAsJsonAsync("/api/v1/localization/translate", request with { To = [.. Enumerable.Range(0, 31).Select(i => $"x{i}")] }, Ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await plain.GetFromJsonAsync<TranslationAvailableDto>("/api/v1/localization/translate", Ct))!.Available.ShouldBeFalse();
        // only languages of the app reach the service: an unknown or broken code is refused, never a 500
        (await user.PostAsJsonAsync("/api/v1/localization/translate", request with { To = ["a b"] }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await user.PostAsJsonAsync("/api/v1/localization/translate", request with { From = "xx-nope" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // at most 10000 characters per request: the text times its languages
        (await user.PostAsJsonAsync("/api/v1/localization/translate", new TranslateTextRequest(new string('x', 2000), "en", ["de", "fr", "it", "es", "nl", "pl"]), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private async Task SetAsync(Dictionary<string, string?> values) =>
        (await Admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(values), Ct)).EnsureSuccessStatusCode();

    private async Task<LanguageSwitchDto> SwitchAsync(string culture, bool enabled)
    {
        var response = await Admin.PutAsJsonAsync($"/api/v1/localization/languages/{culture}/enabled", new SetLanguageEnabledRequest(enabled), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LanguageSwitchDto>(Ct))!;
    }
}
