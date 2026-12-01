using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Pages.Admin;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed class EditorTests : CmsTestBase
{
    private static readonly Guid PageId = Guid.CreateVersion7();
    private static readonly RoleDto Editors = new(Guid.CreateVersion7(), "Editors", null, false);

    private readonly ICoworkeeApi _identity = Substitute.For<ICoworkeeApi>();
    private readonly IODataClient _odata = Substitute.For<IODataClient>();

    public EditorTests()
    {
        Services.AddSingleton(_identity);
        Services.AddSingleton(_odata);
        Services.AddScoped<Security.PermissionStore>();
        Services.AddScoped<Theming.ThemeService>();
        Services.AddScoped<Data.ITableViewStore, Data.TableViews>();
        Services.AddScoped<Data.FileDownloader>();
        Services.AddSingleton<Navigation.CoworkeePages>();
        // as AddCoworkeeCms registers them: admin pages move under the page prefix (/cw)
        Services.AddSingleton(new Navigation.CoworkeePage("cms-pages", typeof(CmsPages), "admin/pages"));
        Services.AddSingleton(new Navigation.CoworkeePage("cms-page-new", typeof(CmsPageEditor), "admin/pages/new"));
        Services.AddSingleton(new Navigation.CoworkeePage("cms-page-edit", typeof(CmsPageEditor), "admin/pages/{Id:guid}"));
        _identity.GetRolesAsync(default).ReturnsForAnyArgs([Editors]);
        _identity.GetGroupsAsync(default!, default).ReturnsForAnyArgs(new PagedResult<GroupDto>([], 0, 1, 200));
        _identity.GetMyPermissionsAsync(default).ReturnsForAnyArgs([CmsPermissions.Manage]);
        Api.GetVersionsAsync(default, default).ReturnsForAnyArgs([Version(2), Version(1)]);
        Render<MudPopoverProvider>();
    }

    private static CmsPageDto Page(int version = 2, string title = "Imprint", string content = "# Imprint", CmsAccess access = CmsAccess.SignedIn) =>
        new(PageId, "imprint", title, CmsFormat.Markdown, content, $"<h1>{title}</h1>", null, true, access, [], [], false, 0, version, DateTimeOffset.UtcNow);

    private static CmsPageVersionDto Version(int number, string? html = null) =>
        new(number, $"Imprint v{number}", CmsFormat.Markdown, DateTimeOffset.UtcNow.AddDays(-number), "Ada", html is null ? null : "# v", html);

    private IRenderedComponent<CmsPageEditor> Edit(CmsPageDto page)
    {
        Api.GetPageAsync(page.Id, Arg.Any<CancellationToken>()).Returns(page);
        var editor = Render<CmsPageEditor>(p => p.Add(e => e.Id, page.Id));
        editor.WaitForElement("[data-testid=cms-editor]");
        return editor;
    }

    private static string Input(IRenderedComponent<CmsPageEditor> editor, string testId) => editor.Find($"input[data-testid={testId}]").GetAttribute("value") ?? string.Empty;

    // the field around an input, with its label and error text
    private static AngleSharp.Dom.IElement Field(IRenderedComponent<CmsPageEditor> editor, string testId) => editor.Find($"[data-testid={testId}]").Closest(".mud-input-control")!;

    [Fact]
    public void List_shows_pages_with_access_and_version()
    {
        _odata.QueryAsync<CmsPageSummaryDto>(Arg.Any<string>(), Arg.Any<ODataQuery>(), Arg.Any<CancellationToken>()).Returns(new ODataPage<CmsPageSummaryDto>(
        [
            new(PageId, "imprint", "Imprint", CmsFormat.Markdown, null, true, CmsAccess.Anonymous, true, 1, 3, DateTimeOffset.UtcNow),
            new(Guid.CreateVersion7(), "help/start", "Getting started", CmsFormat.Html, null, true, CmsAccess.Groups, false, 0, 1, null),
        ], 2, []));

        var list = Render<CmsPages>();

        list.WaitForAssertion(() => list.FindAll("[data-cms-page]").Count.ShouldBe(2));
        _ = _odata.Received().QueryAsync<CmsPageSummaryDto>("CmsPages", Arg.Any<ODataQuery>(), Arg.Any<CancellationToken>());
        list.FindAll("[data-testid=cms-page-access]").Select(a => a.TextContent).ShouldBe(["Everyone, also signed out", "Selected groups"]);
        list.FindAll("[data-testid=cms-page-version]").Select(v => v.TextContent).ShouldBe(["3", "1"]);
        list.Find("[data-cms-page='imprint'] a").GetAttribute("href").ShouldBe($"/cw/admin/pages/{PageId}");
        list.Markup.ShouldContain("/pages/help/start");
    }

    [Fact]
    public void An_empty_list_says_how_to_start()
    {
        _odata.QueryAsync<CmsPageSummaryDto>(Arg.Any<string>(), Arg.Any<ODataQuery>(), Arg.Any<CancellationToken>()).Returns(new ODataPage<CmsPageSummaryDto>([], 0, []));

        var list = Render<CmsPages>();

        list.WaitForAssertion(() => list.Markup.ShouldContain("No pages yet. Create the first one, e.g. an imprint, with New page."));
    }

    [Fact]
    public void Slug_is_suggested_from_title_until_edited()
    {
        var editor = Render<CmsPageEditor>();

        editor.Find("input[data-testid=cms-title]").Input("Über uns & Kontakt");
        Input(editor, "cms-slug").ShouldBe("ueber-uns-kontakt");

        editor.Find("input[data-testid=cms-slug]").Input("about");
        editor.Find("input[data-testid=cms-title]").Input("About us");
        Input(editor, "cms-slug").ShouldBe("about");

        // an emptied address follows the title again
        editor.Find("input[data-testid=cms-slug]").Input("");
        editor.Find("input[data-testid=cms-title]").Input("Café Privacy");
        Input(editor, "cms-slug").ShouldBe("cafe-privacy");
    }

    [Fact]
    public void An_edited_page_keeps_its_address_when_the_title_changes()
    {
        var editor = Edit(Page());

        editor.Find("input[data-testid=cms-title]").Input("Legal notice");

        Input(editor, "cms-slug").ShouldBe("imprint");
    }

    [Fact]
    public async Task Saving_sends_the_request_and_shows_the_new_version()
    {
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).Returns(call => Page(3, call.Arg<SaveCmsPageRequest>().Title));
        var editor = Edit(Page());
        editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 2");

        editor.Find("input[data-testid=cms-title]").Input("Legal notice");
        await editor.Find("input[data-testid=cms-in-footer]").ChangeAsync(new() { Value = true });
        await editor.Find("[data-testid=cms-save]").ClickAsync(new());

        await Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r => r.Title == "Legal notice" && r.Slug == "imprint" && r.Content == "# Imprint" && r.InFooter
            && r.Access == CmsAccess.SignedIn && r.RoleIds!.Count == 0), Arg.Any<CancellationToken>());
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 3"));
        // the versions follow the save
        editor.WaitForAssertion(() => _ = Api.Received(2).GetVersionsAsync(PageId, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task A_new_page_is_created_and_opens_in_the_editor()
    {
        Api.CreatePageAsync(Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).Returns(Page(1, "About"));
        var editor = Render<CmsPageEditor>();
        editor.Find("input[data-testid=cms-title]").Input("About");

        await editor.Find("[data-testid=cms-save]").ClickAsync(new());

        await Api.Received(1).CreatePageAsync(Arg.Is<SaveCmsPageRequest>(r => r.Title == "About" && r.Slug == "about" && r.Format == CmsFormat.Markdown), Arg.Any<CancellationToken>());
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"/cw/admin/pages/{PageId}");
    }

    [Fact]
    public void A_missing_page_shows_a_warning_instead_of_an_empty_form()
    {
        Api.GetPageAsync(PageId, Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(404, "cms.not_found", null, "The page does not exist."));

        var editor = Render<CmsPageEditor>(p => p.Add(e => e.Id, PageId));

        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-unavailable]").TextContent.ShouldBe("The page does not exist."));
        editor.FindAll("[data-testid=cms-editor]").ShouldBeEmpty();
        editor.Find("[data-testid=cms-save]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task Preview_follows_the_content()
    {
        Api.PreviewAsync(Arg.Any<CmsPreviewRequest>(), Arg.Any<CancellationToken>()).Returns(call => $"<p data-preview>{call.Arg<CmsPreviewRequest>().Format}: {call.Arg<CmsPreviewRequest>().Content}</p>");
        var editor = Edit(Page());
        editor.Find("[data-testid=cms-preview] h1").TextContent.ShouldBe("Imprint");
        var source = editor.FindComponent<CodeEditor>();

        await editor.InvokeAsync(() => source.Instance.ValueChanged.InvokeAsync("one"));
        await editor.InvokeAsync(() => source.Instance.ValueChanged.InvokeAsync("one two"));
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-preview] [data-preview]").TextContent.ShouldBe("Markdown: one two"));

        // typing quickly asks once, for the last text
        await Api.DidNotReceive().PreviewAsync(Arg.Is<CmsPreviewRequest>(r => r.Content == "one"), Arg.Any<CancellationToken>());

        await editor.FindAll("[data-testid=cms-format] button").Single(b => b.TextContent.Contains("HTML")).ClickAsync(new());
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-preview] [data-preview]").TextContent.ShouldBe("Html: one two"));
    }

    [Fact]
    public async Task Restoring_a_version_asks_and_reloads()
    {
        Api.GetVersionAsync(PageId, 1, Arg.Any<CancellationToken>()).Returns(Version(1, "<p>first words</p>"));
        Api.RestoreVersionAsync(PageId, 1, Arg.Any<CancellationToken>()).Returns(Page(3, "Imprint v1", "# v"));
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(Page());
        editor.WaitForElement("[data-version='1']");
        editor.FindAll("[data-testid=cms-restore-2]").ShouldBeEmpty();

        await editor.Find("[data-version='1']").ClickAsync(new());
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version-preview]").TextContent.ShouldContain("first words"));

        Api.GetVersionsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([Version(3), Version(2), Version(1)]);
        var restoring = editor.Find("[data-testid=cms-restore-1]").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Restore version 1"));
        await Api.DidNotReceive().RestoreVersionAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Restore").ClickAsync(new());
        await restoring;

        await Api.Received(1).RestoreVersionAsync(PageId, 1, Arg.Any<CancellationToken>());
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 3"));
        Input(editor, "cms-title").ShouldBe("Imprint v1");
        editor.FindComponent<CodeEditor>().Instance.Value.ShouldBe("# v");
        editor.WaitForAssertion(() => editor.FindAll("[data-version]").Count.ShouldBe(3));
    }

    [Fact]
    public async Task Role_and_group_pickers_show_for_their_access_kinds_only()
    {
        var editor = Edit(Page());
        editor.FindAll("[data-testid=cms-roles]").ShouldBeEmpty();
        editor.FindAll("[data-testid=cms-groups]").ShouldBeEmpty();

        await Choose(editor, CmsAccess.Roles);
        editor.WaitForElement("[data-testid=cms-roles]");
        editor.FindAll("[data-testid=cms-groups]").ShouldBeEmpty();

        await Choose(editor, CmsAccess.Groups);
        editor.WaitForElement("[data-testid=cms-groups]");
        editor.FindAll("[data-testid=cms-roles]").ShouldBeEmpty();

        await Choose(editor, CmsAccess.Anonymous);
        editor.WaitForAssertion(() => editor.FindAll("[data-testid=cms-groups]").ShouldBeEmpty());
        editor.FindAll("[data-testid=cms-roles]").ShouldBeEmpty();
    }

    [Fact]
    public async Task Validation_errors_from_the_api_show_at_the_fields()
    {
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(400, "validation", new Dictionary<string, string[]>
        {
            ["Page.Slug"] = ["Another page already uses this address."],
            ["Page.Title"] = ["'Title' must not be empty."],
            ["Page.Format"] = ["Unknown format."],
        }));
        var editor = Edit(Page());

        await editor.Find("[data-testid=cms-save]").ClickAsync(new());

        editor.WaitForAssertion(() => Field(editor, "cms-slug").TextContent.ShouldContain("Another page already uses this address."));
        Field(editor, "cms-title").TextContent.ShouldContain("'Title' must not be empty.");
        editor.Find("[data-testid=cms-problems]").TextContent.ShouldBe("Unknown format.");
        Field(editor, "cms-slug").TextContent.ShouldNotContain("must not be empty");
    }

    private static Task Choose(IRenderedComponent<CmsPageEditor> editor, CmsAccess access) =>
        editor.InvokeAsync(() => editor.FindComponent<MudRadioGroup<CmsAccess>>().Instance.ValueChanged.InvokeAsync(access));
}
