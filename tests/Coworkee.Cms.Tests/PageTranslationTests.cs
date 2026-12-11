using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Cms.Tests;

/// <summary>Pages in other languages: the visitor gets the translation of his language, else of its neutral culture, else the page's own content.</summary>
public sealed class PageTranslationTests(CmsApp app) : IAsyncLifetime
{
    private const string Pages = "/api/v1/cms/pages";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient SignedOut(string language)
    {
        var client = app.App.GetTestClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        return client;
    }

    private static SaveCmsPageRequest Page(params CmsPageTranslationDto[] translations) =>
        new("imprint", "Imprint", CmsFormat.Markdown, "Who we are", Access: CmsAccess.Anonymous, InFooter: true, Translations: translations);

    private async Task<CmsPageDto> CreateAsync(SaveCmsPageRequest request)
    {
        var response = await Admin.PostAsJsonAsync(Pages, request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
    }

    private async Task<CmsPageDto> UpdateAsync(Guid id, SaveCmsPageRequest request)
    {
        var response = await Admin.PutAsJsonAsync($"{Pages}/{id}", request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
    }

    private static async Task<CmsPageViewDto> OpenAsync(HttpClient client) => (await client.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/imprint", Ct))!;

    [Fact]
    public async Task A_signed_out_visitor_gets_the_page_in_his_language_and_the_default_content_in_others()
    {
        await CreateAsync(Page(new CmsPageTranslationDto("de", "Impressum", "Wer wir sind"), new CmsPageTranslationDto("fr-CA", "Mentions", "Qui nous sommes")));

        var english = await OpenAsync(SignedOut("en"));
        var german = await OpenAsync(SignedOut("de"));
        var austrian = await OpenAsync(SignedOut("de-AT"));
        var canadian = await OpenAsync(SignedOut("fr-CA"));
        var french = await OpenAsync(SignedOut("fr"));

        (english.Title, english.Html, english.Culture).ShouldBe(("Imprint", "<p>Who we are</p>\n", null));
        (german.Title, german.Html, german.Culture).ShouldBe(("Impressum", "<p>Wer wir sind</p>\n", "de"));
        // de-AT has none of its own: the neutral culture's
        (austrian.Title, austrian.Culture).ShouldBe(("Impressum", "de"));
        (canadian.Title, canadian.Culture).ShouldBe(("Mentions", "fr-CA"));
        // a more specific translation is no fallback for the neutral culture
        (french.Title, french.Culture).ShouldBe(("Imprint", null));
    }

    [Fact]
    public async Task The_navigation_and_footer_list_the_title_in_the_callers_language()
    {
        await CreateAsync(Page(new CmsPageTranslationDto("de", "Impressum", "Wer wir sind"), new CmsPageTranslationDto("es", "", "Quiénes somos")));

        (await SignedOut("de-DE").GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single().Title.ShouldBe("Impressum");
        (await SignedOut("en").GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single().Title.ShouldBe("Imprint");
        // a translation without a title keeps the page's title, with its own content
        (await SignedOut("es").GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single().Title.ShouldBe("Imprint");
        var spanish = await OpenAsync(SignedOut("es"));
        (spanish.Title, spanish.Html).ShouldBe(("Imprint", "<p>Quiénes somos</p>\n"));
        // the list follows a renamed translation and one removed
        var page = (await Admin.GetFromJsonAsync<List<CmsPageSummaryDto>>(Pages, Ct))!.Single();
        await UpdateAsync(page.Id, Page(new CmsPageTranslationDto("de", "Rechtliches", "Wer wir sind")));
        (await SignedOut("de").GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single().Title.ShouldBe("Rechtliches");
        await UpdateAsync(page.Id, Page());
        (await SignedOut("de").GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single().Title.ShouldBe("Imprint");
    }

    [Fact]
    public async Task A_translation_without_content_shows_its_title_over_the_pages_own_content()
    {
        await CreateAsync(Page(new CmsPageTranslationDto("de", "Impressum", ""), new CmsPageTranslationDto("fr", "Mentions", "  ")));

        var german = await OpenAsync(SignedOut("de"));
        (german.Title, german.Html, german.Culture).ShouldBe(("Impressum", "<p>Who we are</p>\n", "de"));
        (await OpenAsync(SignedOut("fr"))).Html.ShouldBe("<p>Who we are</p>\n");
    }

    [Fact]
    public async Task Versions_keep_the_translations_and_restore_brings_them_back()
    {
        var page = await CreateAsync(Page(new CmsPageTranslationDto("de", "Impressum", "Version eins")));
        page.Translations!.Single().ShouldBe(new CmsPageTranslationDto("de", "Impressum", "Version eins", "<p>Version eins</p>\n"));
        await UpdateAsync(page.Id, Page(new CmsPageTranslationDto("de", "Impressum", "Version zwei"), new CmsPageTranslationDto("it", "Colophon", "Chi siamo")));
        // left out, the translations stay; an empty list removes them
        var kept = await UpdateAsync(page.Id, Page() with { Translations = null, Content = "Changed" });
        kept.Translations!.Select(t => t.Culture).ShouldBe(["de", "it"]);
        (await UpdateAsync(page.Id, Page())).Translations.ShouldBeEmpty();

        var one = (await Admin.GetFromJsonAsync<CmsPageVersionDto>($"{Pages}/{page.Id}/versions/1", Ct))!;
        one.Translations!.Single().ShouldBe(new CmsPageTranslationDto("de", "Impressum", "Version eins", "<p>Version eins</p>\n"));
        (await Admin.GetFromJsonAsync<CmsPageVersionDto>($"{Pages}/{page.Id}/versions/3", Ct))!.Translations!.Select(t => t.Content).ShouldBe(["Version zwei", "Chi siamo"]);

        var response = await Admin.PostAsync($"{Pages}/{page.Id}/versions/2/restore", null, Ct);
        response.EnsureSuccessStatusCode();
        var restored = (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
        restored.Version.ShouldBe(5);
        restored.Translations!.Select(t => (t.Culture, t.Content, t.Html)).ShouldBe([("de", "Version zwei", "<p>Version zwei</p>\n"), ("it", "Chi siamo", "<p>Chi siamo</p>\n")]);
        (await OpenAsync(SignedOut("it"))).Title.ShouldBe("Colophon");
    }

    [Fact]
    public async Task Translations_are_sanitized_and_follow_a_change_of_format()
    {
        var page = await CreateAsync(Page(new CmsPageTranslationDto("de", "Impressum", "<p onclick=\"x()\">Hallo</p><script>x()</script>")) with { Format = CmsFormat.Html });
        page.Translations!.Single().Html.ShouldBe("<p>Hallo</p>");
        (await OpenAsync(SignedOut("de"))).Html.ShouldBe("<p>Hallo</p>");

        // the kept translation renders as Markdown now
        var markdown = await UpdateAsync(page.Id, Page(new CmsPageTranslationDto("de", "Impressum", "# Hallo")) with { Format = CmsFormat.Markdown });
        markdown.Translations!.Single().Html.ShouldStartWith("<h1");
    }

    // rows from before the translations: the migration adds the columns empty (NULL)
    [Fact]
    public async Task Pages_and_versions_saved_before_translations_read_as_without_any()
    {
        var page = await CreateAsync(Page());
        await app.InDbAsync(new ImpersonatedUser(null, null), async services =>
        {
            var db = services.GetRequiredService<CmsTestDbContext>();
            var schema = db.Database.IsSqlite() ? "" : "cw.";
            await db.Database.ExecuteSqlRawAsync($"""update {schema}"CmsPages" set "Translations" = NULL, "TranslatedTitles" = NULL""", Ct);
            return await db.Database.ExecuteSqlRawAsync($"""update {schema}"CmsPageVersions" set "Translations" = NULL""", Ct);
        });

        (await OpenAsync(SignedOut("de"))).Title.ShouldBe("Imprint");
        (await SignedOut("de").GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single().Title.ShouldBe("Imprint");
        (await Admin.GetFromJsonAsync<CmsPageDto>($"{Pages}/{page.Id}", Ct))!.Translations.ShouldBeEmpty();
        (await Admin.GetFromJsonAsync<CmsPageVersionDto>($"{Pages}/{page.Id}/versions/1", Ct))!.Translations.ShouldBeEmpty();
        // a save keeping them (null) and a restore of the old version work
        (await UpdateAsync(page.Id, Page() with { Translations = null })).Translations.ShouldBeEmpty();
        (await Admin.PostAsync($"{Pages}/{page.Id}/versions/1/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UpdateAsync(page.Id, Page(new CmsPageTranslationDto("de", "Impressum", "Wer wir sind")))).Translations!.Single().Culture.ShouldBe("de");
    }

    [Theory]
    [InlineData("xx-unknown", "Choose a known language for each translation.")]
    [InlineData("", "Choose a known language for each translation.")]
    [InlineData("de,DE", "Each language can have one translation only.")]
    public async Task Unknown_or_repeated_languages_are_refused(string cultures, string message)
    {
        var translations = cultures.Split(',').Select(c => new CmsPageTranslationDto(c, "T", "C")).ToArray();

        var response = await Admin.PostAsJsonAsync(Pages, Page(translations), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(message);
    }

    [Fact]
    public async Task Too_many_translations_or_too_long_content_are_refused()
    {
        var many = Enumerable.Range(0, SaveCmsPageRequest.MaxTranslations + 1).Select(i => new CmsPageTranslationDto(i % 2 == 0 ? "de" : "en", "T", "C")).ToArray();
        var tooMany = await Admin.PostAsJsonAsync(Pages, Page(many), Ct);
        (await tooMany.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText().ShouldContain($"At most {SaveCmsPageRequest.MaxTranslations} translations.");

        var tooLong = await Admin.PostAsJsonAsync(Pages, Page(new CmsPageTranslationDto("de", "T", new string('x', SaveCmsPageRequest.ContentLength + 1))), Ct);
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await tooLong.Content.ReadAsStringAsync(Ct)).ShouldContain("The content is too long.");
    }
}
