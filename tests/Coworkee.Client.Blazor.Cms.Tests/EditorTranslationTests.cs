using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Pages.Admin;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Localization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Cms.Tests;

/// <summary>The page editor writes title and content per language switched on; the page's own are the default.</summary>
public sealed class EditorTranslationTests : CmsTestBase
{
    private static readonly Guid PageId = Guid.CreateVersion7();

    private readonly ICoworkeeApi _identity = Substitute.For<ICoworkeeApi>();

    public EditorTranslationTests()
    {
        Services.AddSingleton(_identity);
        Services.AddSingleton(Substitute.For<IODataClient>());
        Services.AddScoped<Security.PermissionStore>();
        Services.AddScoped<Theming.ThemeService>();
        Services.AddScoped<ITableViewStore, TableViews>();
        Services.AddScoped<FileDownloader>();
        Services.AddSingleton<Navigation.CoworkeePages>();
        Services.AddScoped<WidgetsInfoStore>();
        _identity.GetRolesAsync(default).ReturnsForAnyArgs([]);
        _identity.GetGroupsAsync(default!, default).ReturnsForAnyArgs(new PagedResult<GroupDto>([], 0, 1, 200));
        Api.GetVersionsAsync(default, default).ReturnsForAnyArgs([]);
        Api.PreviewAsync(Arg.Any<CmsPreviewRequest>(), Arg.Any<CancellationToken>()).Returns(call => $"<p data-preview>{call.Arg<CmsPreviewRequest>().Content}</p>");
        Render<MudPopoverProvider>();
    }

    private async Task LanguagesAsync(params string[] cultures)
    {
        Services.GetRequiredService<ILocalizationApi>().GetLanguagesAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([.. cultures.Select(c => new LanguageDto(Guid.NewGuid(), c, c == "de" ? "Deutsch" : c == "fr" ? "Français" : "English", true, c == "en"))]);
        await Services.GetRequiredService<CoworkeeLocalizer>().InitializeAsync(null);
    }

    private static CmsPageDto Page(params CmsPageTranslationDto[] translations) =>
        new(PageId, "imprint", "Imprint", CmsFormat.Markdown, "Who we are", "<p>Who we are</p>", null, true, CmsAccess.Anonymous, [], [], false, 0, 2, DateTimeOffset.UtcNow,
            Translations: translations);

    private IRenderedComponent<CmsPageEditor> Edit(CmsPageDto page)
    {
        Api.GetPageAsync(page.Id, Arg.Any<CancellationToken>()).Returns(page);
        var editor = Render<CmsPageEditor>(p => p.Add(e => e.Id, page.Id));
        editor.WaitForElement("[data-testid=cms-editor]");
        return editor;
    }

    private static Task ShowAsync(IRenderedComponent<CmsPageEditor> editor, string culture) =>
        editor.InvokeAsync(() => editor.FindComponent<CmsLanguagePicker>().Instance.CultureChanged.InvokeAsync(culture));

    private static string Title(IRenderedComponent<CmsPageEditor> editor) => editor.Find("input[data-testid=cms-title]").GetAttribute("value") ?? string.Empty;

    [Fact]
    public async Task One_language_and_no_translation_leave_nothing_to_choose()
    {
        await LanguagesAsync("en");

        var editor = Edit(Page());

        editor.FindAll("[data-testid=cms-language]").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_translation_is_written_beside_the_default_and_saved_with_it()
    {
        await LanguagesAsync("en", "de");
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Page([.. call.Arg<SaveCmsPageRequest>().Translations!]) with { Version = 3 });
        var editor = Edit(Page());
        editor.Find("[data-testid=cms-language]").ShouldNotBeNull();
        editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 2");

        await ShowAsync(editor, "de");
        // empty, with the page's title as the hint and no new address from it
        Title(editor).ShouldBe("");
        editor.Find("input[data-testid=cms-title]").GetAttribute("placeholder").ShouldBe("Imprint");
        editor.Find("input[data-testid=cms-title]").Input("Impressum");
        await editor.InvokeAsync(() => editor.FindComponent<CodeEditor>().Instance.ValueChanged.InvokeAsync("Wer wir sind"));
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-preview] [data-preview]").TextContent.ShouldBe("Wer wir sind"));
        editor.Find("input[data-testid=cms-slug]").GetAttribute("value").ShouldBe("imprint");
        editor.Find("[data-testid=cms-unsaved]").ShouldNotBeNull();

        await editor.InvokeAsync(() => editor.Find("[data-testid=cms-save]").ClickAsync(new()));

        await Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r => r.Title == "Imprint" && r.Content == "Who we are"
            && r.Translations!.Count == 1 && r.Translations[0] == new CmsPageTranslationDto("de", "Impressum", "Wer wir sind", null)), Arg.Any<CancellationToken>());
        // the translation stays in view after the save
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 3"));
        Title(editor).ShouldBe("Impressum");
        editor.FindAll("[data-testid=cms-unsaved]").ShouldBeEmpty();
    }

    [Fact]
    public async Task Switching_languages_shows_each_text_and_its_preview()
    {
        await LanguagesAsync("en", "de", "fr");
        var editor = Edit(Page(new CmsPageTranslationDto("de", "Impressum", "Wer wir sind", "<p data-stored>Wer wir sind</p>")));

        await ShowAsync(editor, "de");
        Title(editor).ShouldBe("Impressum");
        editor.FindComponent<CodeEditor>().Instance.Value.ShouldBe("Wer wir sind");
        editor.Find("[data-testid=cms-preview] [data-stored]").ShouldNotBeNull();
        editor.FindComponent<CmsLanguagePicker>().Instance.Translated.ShouldBe(["de"]);

        await ShowAsync(editor, "");
        Title(editor).ShouldBe("Imprint");
        editor.FindComponent<CodeEditor>().Instance.Value.ShouldBe("Who we are");
        // nothing was changed by looking
        editor.FindAll("[data-testid=cms-unsaved]").ShouldBeEmpty();
    }

    [Fact]
    public async Task Removing_a_translation_saves_the_page_without_it()
    {
        await LanguagesAsync("en", "de");
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).Returns(Page());
        var editor = Edit(Page(new CmsPageTranslationDto("de", "Impressum", "Wer wir sind", "<p>Wer wir sind</p>")));
        await ShowAsync(editor, "de");

        // find and click in one turn of the renderer, never on a tree that changed in between
        await editor.InvokeAsync(() => editor.Find("[data-testid=cms-remove-translation]").Click());
        await editor.InvokeAsync(() => editor.Find("[data-testid=cms-save]").Click());

        editor.WaitForAssertion(() => Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r => r.Translations!.Count == 0 && r.Title == "Imprint"), Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task A_translation_of_a_language_switched_off_can_still_be_edited()
    {
        await LanguagesAsync("en");

        var editor = Edit(Page(new CmsPageTranslationDto("it", "Colophon", "Chi siamo", "<p>Chi siamo</p>")));

        editor.FindComponent<CmsLanguagePicker>().Instance.Languages.Select(l => l.Culture).ShouldBe(["en", "it"]);
    }

    [Fact]
    public async Task An_error_about_the_pages_own_title_brings_the_default_back_into_view()
    {
        await LanguagesAsync("en", "de");
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ApiException(400, "validation", new Dictionary<string, string[]> { ["Page.Title"] = ["Enter a title."] }));
        var editor = Edit(Page());
        await ShowAsync(editor, "de");
        editor.Find("input[data-testid=cms-title]").Input("Impressum");

        await editor.InvokeAsync(() => editor.Find("[data-testid=cms-save]").ClickAsync(new()));

        editor.WaitForAssertion(() => Title(editor).ShouldBe("Imprint"));
        editor.FindComponent<CmsLanguagePicker>().Instance.Culture.ShouldBe("");
    }
}
