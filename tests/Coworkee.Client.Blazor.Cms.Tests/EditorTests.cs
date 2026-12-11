using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Pages.Admin;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Widgets;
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
        Services.AddScoped<WidgetsInfoStore>();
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

    private static CmsPageDto Page(int version = 2, string title = "Imprint", string content = "# Imprint", CmsAccess access = CmsAccess.SignedIn, string? icon = null) =>
        new(PageId, "imprint", title, CmsFormat.Markdown, content, $"<h1>{title}</h1>", icon, true, access, [], [], false, 0, version, DateTimeOffset.UtcNow);

    private const string UnsafeIcon = """<image href="x" onerror="alert(1)"/>""";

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

        await Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r => r.Title == "Legal notice" && r.Slug == "imprint" && r.Content == "# Imprint" && r.InFooter && r.ExpectedVersion == 2
            && r.Access == CmsAccess.SignedIn && r.RoleIds!.Count == 0), Arg.Any<CancellationToken>());
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 3"));
        // the versions follow the save
        editor.WaitForAssertion(() => _ = Api.Received(2).GetVersionsAsync(PageId, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task Full_width_is_shown_and_saved()
    {
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).Returns(call => Page(3, call.Arg<SaveCmsPageRequest>().Title));
        var editor = Edit(Page() with { FullWidth = true });
        editor.Find("input[data-testid=cms-full-width]").HasAttribute("checked").ShouldBeTrue();

        await editor.Find("input[data-testid=cms-full-width]").ChangeAsync(new() { Value = false });
        editor.Find("[data-testid=cms-unsaved]").ShouldNotBeNull();
        await editor.Find("[data-testid=cms-save]").ClickAsync(new());

        await Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r => r.FullWidth == false), Arg.Any<CancellationToken>());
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
        Api.RestoreVersionAsync(PageId, 1, 2, Arg.Any<CancellationToken>()).Returns(Page(3, "Imprint v1", "# v"));
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(Page());
        editor.WaitForElement("[data-version='1']");
        editor.FindAll("[data-testid=cms-restore-2]").ShouldBeEmpty();

        await editor.Find("[data-version='1']").ClickAsync(new());
        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version-preview]").TextContent.ShouldContain("first words"));

        Api.GetVersionsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([Version(3), Version(2), Version(1)]);
        var restoring = editor.Find("[data-testid=cms-restore-1]").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Restore version 1"));
        await Api.DidNotReceive().RestoreVersionAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Restore").ClickAsync(new());
        await restoring;

        await Api.Received(1).RestoreVersionAsync(PageId, 1, 2, Arg.Any<CancellationToken>());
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
    public void A_role_the_administrator_cannot_read_shows_as_unknown_not_as_its_id()
    {
        var hidden = Guid.CreateVersion7();

        var editor = Edit(Page(access: CmsAccess.Roles) with { RoleIds = [Editors.Id, hidden] });

        editor.WaitForAssertion(() => editor.Find("input[data-testid=cms-roles]").GetAttribute("value").ShouldBe("Editors, Unknown role"));
        editor.Markup.ShouldNotContain(hidden.ToString());
    }

    [Fact]
    public void Chosen_roles_do_not_show_as_unknown_while_the_roles_load()
    {
        var roles = new TaskCompletionSource<IReadOnlyList<RoleDto>>();
        _identity.GetRolesAsync(default).ReturnsForAnyArgs(roles.Task);

        var editor = Edit(Page(access: CmsAccess.Roles) with { RoleIds = [Editors.Id] });

        editor.WaitForElement("input[data-testid=cms-roles]");
        editor.Markup.ShouldNotContain("Unknown role");
        editor.FindAll("[data-testid=cms-unknown-role]").ShouldBeEmpty();

        roles.SetResult([Editors]);
        editor.WaitForAssertion(() => editor.Find("input[data-testid=cms-roles]").GetAttribute("value").ShouldBe("Editors"));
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

    private static string Topic => Contracts.Realtime.RealtimeTopics.Entity("CmsPage", PageId);

    [Fact]
    public void Versions_mark_the_newest_loaded_version_as_current()
    {
        // another session saved version 3; the editor still shows version 2
        Api.GetVersionsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([Version(3), Version(2), Version(1)]);

        var editor = Edit(Page());

        editor.WaitForElement("[data-version='3']");
        editor.Find("[data-version='3']").TextContent.ShouldContain("current");
        editor.FindAll("[data-testid=cms-restore-3]").ShouldBeEmpty();
        editor.FindAll("[data-testid=cms-restore-2]").ShouldNotBeEmpty();
        editor.Find("[data-version='2']").TextContent.ShouldNotContain("current");
    }

    [Fact]
    public async Task A_save_elsewhere_reloads_the_form_when_nothing_is_unsaved()
    {
        var editor = Edit(Page());
        await SubscribedAsync(Topic);

        Api.GetPageAsync(PageId, Arg.Any<CancellationToken>()).Returns(Page(3, "Legal notice"));
        await editor.InvokeAsync(() => Signal(Topic));

        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 3"));
        Input(editor, "cms-title").ShouldBe("Legal notice");
        editor.FindAll("[data-testid=cms-changed]").ShouldBeEmpty();
        editor.FindAll("[data-testid=cms-unsaved]").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_save_elsewhere_keeps_unsaved_input_and_offers_the_newest_version()
    {
        var editor = Edit(Page());
        await SubscribedAsync(Topic);
        editor.Find("input[data-testid=cms-title]").Input("Mine");
        editor.WaitForElement("[data-testid=cms-unsaved]");

        Api.GetPageAsync(PageId, Arg.Any<CancellationToken>()).Returns(Page(3, "Legal notice"));
        await editor.InvokeAsync(() => Signal(Topic));

        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-changed]").TextContent.ShouldContain("This page was changed by someone else."));
        Input(editor, "cms-title").ShouldBe("Mine");
        editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 2");

        await editor.Find("[data-testid=cms-load-newest]").ClickAsync(new());

        editor.WaitForAssertion(() => Input(editor, "cms-title").ShouldBe("Legal notice"));
        editor.Find("[data-testid=cms-version]").TextContent.ShouldBe("Version 3");
        editor.FindAll("[data-testid=cms-changed]").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_save_over_a_newer_version_shows_the_conflict_and_keeps_the_input()
    {
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ApiException(409, "cms.changed", null, SaveCmsPageRequest.ChangedMeanwhile));
        var editor = Edit(Page());
        editor.Find("input[data-testid=cms-title]").Input("Mine");

        await editor.Find("[data-testid=cms-save]").ClickAsync(new());

        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-changed]").TextContent.ShouldContain(SaveCmsPageRequest.ChangedMeanwhile));
        Input(editor, "cms-title").ShouldBe("Mine");
        editor.FindAll("[data-testid=cms-load-newest]").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_restore_over_a_newer_version_shows_the_conflict()
    {
        Api.RestoreVersionAsync(PageId, 1, 2, Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(409, "cms.changed", null, SaveCmsPageRequest.ChangedMeanwhile));
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(Page());
        editor.WaitForElement("[data-testid=cms-restore-1]");

        var restoring = editor.Find("[data-testid=cms-restore-1]").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Restore version 1"));
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Restore").ClickAsync(new());
        await restoring;

        editor.WaitForAssertion(() => editor.Find("[data-testid=cms-changed]").TextContent.ShouldContain(SaveCmsPageRequest.ChangedMeanwhile));
    }

    [Fact]
    public async Task Leaving_with_unsaved_changes_asks_first()
    {
        var dialogs = Render<MudDialogProvider>();
        var navigation = Services.GetRequiredService<NavigationManager>();
        var editor = Edit(Page());
        editor.Find("input[data-testid=cms-title]").Input("Mine");

        _ = editor.InvokeAsync(() => navigation.NavigateTo("/elsewhere"));
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Leave without saving? Your changes to this page are lost."));
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Stay").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldNotContain("Leave without saving?"));
        navigation.Uri.ShouldNotEndWith("/elsewhere");

        _ = editor.InvokeAsync(() => navigation.NavigateTo("/elsewhere"));
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Leave without saving?"));
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Leave").ClickAsync(new());
        editor.WaitForAssertion(() => navigation.Uri.ShouldEndWith("/elsewhere"));
    }

    [Fact]
    public async Task Leaving_without_changes_asks_nothing()
    {
        var dialogs = Render<MudDialogProvider>();
        var navigation = Services.GetRequiredService<NavigationManager>();
        var editor = Edit(Page());

        await editor.InvokeAsync(() => navigation.NavigateTo("/elsewhere"));

        navigation.Uri.ShouldEndWith("/elsewhere");
        dialogs.Markup.ShouldNotContain("Leave without saving?");
    }

    [Fact]
    public async Task An_unsafe_stored_icon_is_not_rendered_in_the_editor()
    {
        Api.UpdatePageAsync(Arg.Any<Guid>(), Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).Returns(Page(3));
        var editor = Edit(Page(icon: UnsafeIcon));

        editor.Markup.ShouldNotContain("onerror");
        editor.FindComponent<MudBlazor.Extensions.Components.MudExIconPicker>().Instance.Value.ShouldBeNull();
        editor.FindAll("[data-testid=cms-unsaved]").ShouldBeEmpty();

        editor.Find("input[data-testid=cms-title]").Input("Legal notice");
        await editor.Find("[data-testid=cms-save]").ClickAsync(new());
        await Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r => r.Icon == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_safe_stored_icon_stays_in_the_editor()
    {
        var editor = Edit(Page(icon: Icons.Material.Outlined.Info));

        editor.FindComponent<MudBlazor.Extensions.Components.MudExIconPicker>().Instance.Value.ShouldBe(Icons.Material.Outlined.Info);
    }

    [Fact]
    public void A_stored_icon_name_draws_its_icon_in_the_list_and_the_editor()
    {
        // e.g. set through the API or the assistant: as a CSS class "HelpOutline" drew nothing
        _odata.QueryAsync<CmsPageSummaryDto>(Arg.Any<string>(), Arg.Any<ODataQuery>(), Arg.Any<CancellationToken>()).Returns(new ODataPage<CmsPageSummaryDto>(
            [new(PageId, "imprint", "Imprint", CmsFormat.Markdown, "HelpOutline", true, CmsAccess.Anonymous, true, 1, 3, DateTimeOffset.UtcNow)], 1, []));

        var list = Render<CmsPages>();

        list.WaitForAssertion(() => list.FindComponents<MudIcon>().Select(i => i.Instance.Icon).ShouldContain(Icons.Material.Outlined.HelpOutline));
        Edit(Page(icon: "HelpOutline")).FindComponent<MudBlazor.Extensions.Components.MudExIconPicker>().Instance.Value.ShouldBe(Icons.Material.Outlined.HelpOutline);
    }

    [Fact]
    public void The_list_shows_an_unsafe_icon_as_the_fallback()
    {
        _odata.QueryAsync<CmsPageSummaryDto>(Arg.Any<string>(), Arg.Any<ODataQuery>(), Arg.Any<CancellationToken>()).Returns(new ODataPage<CmsPageSummaryDto>(
            [new(PageId, "imprint", "Imprint", CmsFormat.Markdown, UnsafeIcon, true, CmsAccess.Anonymous, true, 1, 3, DateTimeOffset.UtcNow)], 1, []));

        var list = Render<CmsPages>();

        list.WaitForAssertion(() => list.FindAll("[data-cms-page]").Count.ShouldBe(1));
        list.Markup.ShouldNotContain("onerror");
        list.FindComponents<MudIcon>().Select(i => i.Instance.Icon).ShouldContain(Icons.Material.Outlined.Article);
    }

    [Fact]
    public async Task Restoring_with_unsaved_input_says_it_is_lost()
    {
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(Page());
        editor.WaitForElement("[data-testid=cms-restore-1]");

        // nothing typed: the plain question
        var restoring = editor.Find("[data-testid=cms-restore-1]").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Restore version 1"));
        dialogs.Markup.ShouldNotContain("Your unsaved changes to this page are lost.");
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());
        await restoring;

        editor.Find("input[data-testid=cms-title]").Input("Mine");
        restoring = editor.Find("[data-testid=cms-restore-1]").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Your unsaved changes to this page are lost."));
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());
        await restoring;

        await Api.DidNotReceive().RestoreVersionAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
        Input(editor, "cms-title").ShouldBe("Mine");
    }

    private static CmsPageDto HtmlPage(string content = "<p>Hello</p>") => Page() with { Format = CmsFormat.Html, Content = content, Html = content };

    private static readonly WidgetDto TestWidget = new("cw-test", "Test", "Tests", "A widget of the tests.", "Anonymous", "None",
    [
        new("PageSize", "page-size", "number", false, "Rows per page", JsonSerializer.SerializeToElement(10), null),
        new("Dense", "dense", "boolean", false, "Compact rows", JsonSerializer.SerializeToElement(false), null),
    ], [], []);

    private static readonly WidgetDto OtherWidget = new("cw-other", "Other", null, null, "Anonymous", "None", [], [], []);

    private void ServeWidgets() => _identity.GetWidgetsAsync(default).ReturnsForAnyArgs(
        new WidgetsInfoDto("http://localhost/widgets", new WidgetManifestDto([], [], "cw-overlay", [OtherWidget, TestWidget]), new Dictionary<string, string>()));

    [Fact]
    public async Task Html_pages_get_visual_and_source_modes_markdown_pages_only_source()
    {
        var html = Edit(HtmlPage());

        html.WaitForElement("[data-testid=mail-mode-visual]");
        html.FindComponent<MailBodyEditor>().Instance.Placeholders.ShouldBeFalse();
        html.FindComponents<MailVariablesPanel>().ShouldBeEmpty();
        html.FindComponents<RichTextEditor>().ShouldHaveSingleItem();
        await html.Find("[data-testid=mail-mode-source]").ClickAsync(new());
        html.WaitForAssertion(() => html.FindComponent<CodeEditor>().Instance.Language.ShouldBe("html"));
        html.FindComponent<CodeEditor>().Instance.Value.ShouldBe("<p>Hello</p>");

        var markdown = Edit(Page());
        markdown.FindAll("[data-testid=mail-mode-visual]").ShouldBeEmpty();
        markdown.FindComponents<RichTextEditor>().ShouldBeEmpty();
        markdown.FindComponent<CodeEditor>().Instance.Language.ShouldBe("markdown");
    }

    [Fact]
    public async Task Insert_web_component_writes_the_plain_tag()
    {
        ServeWidgets();
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(HtmlPage());
        editor.WaitForElement("[data-testid=cms-insert-widget]");
        // the source mode inserts at the cursor (here: without Monaco, at the end)
        await editor.Find("[data-testid=mail-mode-source]").ClickAsync(new());

        var inserting = editor.Find("[data-testid=cms-insert-widget]").ClickAsync(new());
        dialogs.WaitForElement("[data-testid=widget-insert]");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<WidgetDto>>().Instance.ValueChanged.InvokeAsync(TestWidget));
        dialogs.WaitForElement("[data-testid=widget-insert-tag]");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<WidgetPropertyEditor>().Instance.ValuesChanged.InvokeAsync(
            new Dictionary<string, object?> { ["PageSize"] = 3d, ["Dense"] = true }));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid=widget-insert-tag]").TextContent.ShouldBe("<cw-test page-size=\"3\" dense></cw-test>"));
        await dialogs.Find("[data-testid=widget-insert-ok]").ClickAsync(new());
        await inserting;

        editor.WaitForAssertion(() => editor.FindComponent<MailBodyEditor>().Instance.Value.ShouldBe("<p>Hello</p><cw-test page-size=\"3\" dense></cw-test>"));
        editor.Find("[data-testid=cms-unsaved]").ShouldNotBeNull();
    }

    [Fact]
    public async Task Insert_web_component_in_the_visual_mode_adds_a_protected_chip()
    {
        ServeWidgets();
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(HtmlPage());
        editor.WaitForElement("[data-testid=cms-insert-widget]");

        var inserting = editor.Find("[data-testid=cms-insert-widget]").ClickAsync(new());
        dialogs.WaitForElement("[data-testid=widget-insert]");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<WidgetDto>>().Instance.ValueChanged.InvokeAsync(TestWidget));
        dialogs.WaitForElement("[data-testid=widget-insert-tag]");
        await dialogs.Find("[data-testid=widget-insert-ok]").ClickAsync(new());
        await inserting;

        // the editor gets the tag as a chip labelled with it, so it keeps the element as written
        editor.WaitForAssertion(() => JSInterop.Invocations.ShouldContain(i => i.Arguments.OfType<string>().Any(a => a.Contains("data-value=\"&lt;cw-test&gt;\""))));
    }

    // a click on a web component's chip in the visual editor: the dialog with its attributes, Apply replaces just that tag
    [Fact]
    public async Task Clicking_a_web_component_chip_edits_its_attributes()
    {
        ServeWidgets();
        var dialogs = Render<MudDialogProvider>();
        var editor = Edit(HtmlPage("<p>A</p><cw-test page-size=\"3\"></cw-test><p>B</p><cw-other></cw-other>"));
        editor.WaitForAssertion(() => JSInterop.Invocations.ShouldContain(i => i.Identifier == "chipClicks"));
        var body = editor.FindComponent<MailBodyEditor>();

        var editing = editor.InvokeAsync(() => body.Instance.OnChipClicked(0, "<cw-test page-size=\"3\"></cw-test>"));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid=widget-insert-tag]").TextContent.ShouldBe("<cw-test page-size=\"3\"></cw-test>"));
        dialogs.Markup.ShouldContain("Edit web component");
        dialogs.FindComponents<MudSelect<WidgetDto>>().ShouldBeEmpty(); // editing a tag keeps its kind
        await dialogs.InvokeAsync(() => dialogs.FindComponent<WidgetPropertyEditor>().Instance.ValuesChanged.InvokeAsync(
            new Dictionary<string, object?> { ["PageSize"] = 5d, ["Dense"] = true }));
        dialogs.Find("[data-testid=widget-insert-ok]").TextContent.Trim().ShouldBe("Apply");
        await dialogs.Find("[data-testid=widget-insert-ok]").ClickAsync(new());
        await editing;

        editor.WaitForAssertion(() => body.Instance.Value.ShouldBe("<p>A</p><cw-test page-size=\"5\" dense></cw-test><p>B</p><cw-other></cw-other>"));
        editor.Find("[data-testid=cms-unsaved]").ShouldNotBeNull();

        // cancelled: nothing changes
        editing = editor.InvokeAsync(() => body.Instance.OnChipClicked(1, "<cw-other></cw-other>"));
        dialogs.WaitForElement("[data-testid=widget-insert]");
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());
        await editing;
        body.Instance.Value.ShouldBe("<p>A</p><cw-test page-size=\"5\" dense></cw-test><p>B</p><cw-other></cw-other>");
    }

    // Apply rewrites the manifest's attributes only: group, class, data-* and the children stay
    [Fact]
    public async Task Editing_a_chip_keeps_what_the_dialog_does_not_know()
    {
        ServeWidgets();
        var dialogs = Render<MudDialogProvider>();
        const string element = "<cw-test group=\"a\" class=\"big\" data-x=\"1\" page-size=\"3\"><span>child</span></cw-test>";
        var editor = Edit(HtmlPage("<p>A</p>" + element));
        var body = editor.FindComponent<MailBodyEditor>();
        var raw = Components.Mail.MailMentionHtml.Chips(Components.Mail.MailMentionHtml.ToMentions(body.Instance.Value, [])).Single().Raw;

        var editing = editor.InvokeAsync(() => body.Instance.OnChipClicked(0, raw));
        dialogs.WaitForElement("[data-testid=widget-insert-tag]");
        await dialogs.InvokeAsync(() => dialogs.FindComponent<WidgetPropertyEditor>().Instance.ValuesChanged.InvokeAsync(
            new Dictionary<string, object?> { ["PageSize"] = 5d, ["Dense"] = true }));
        await dialogs.Find("[data-testid=widget-insert-ok]").ClickAsync(new());
        await editing;

        editor.WaitForAssertion(() => body.Instance.Value.ShouldBe("<p>A</p><cw-test group=\"a\" class=\"big\" data-x=\"1\" page-size=\"5\" dense><span>child</span></cw-test>"));
    }

    [Fact]
    public void The_back_button_leads_to_the_page_list()
    {
        var editor = Edit(Page());

        editor.Find("[data-testid=cms-back]").GetAttribute("href").ShouldEndWith("/admin/pages");
        editor.Find("[data-testid=cms-back]").TextContent.ShouldContain("Pages");
    }

    [Fact]
    public void The_insert_button_is_hidden_for_markdown_and_without_web_components()
    {
        var withoutWidgets = Edit(HtmlPage());
        withoutWidgets.WaitForElement("[data-testid=mail-mode-visual]");
        withoutWidgets.FindAll("[data-testid=cms-insert-widget]").ShouldBeEmpty();

        ServeWidgets();
        var markdown = Edit(Page());
        markdown.FindAll("[data-testid=cms-insert-widget]").ShouldBeEmpty();
    }

    [Fact]
    public async Task Allowed_ip_ranges_and_domains_are_saved_one_per_line_and_their_errors_show_at_the_fields()
    {
        Api.UpdatePageAsync(PageId, Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).Returns(Page(3));
        var editor = Edit(Page() with { AllowedIpRanges = ["203.0.113.0/24"], AllowedDomains = [] });
        editor.Find("textarea[data-testid=cms-allowed-ips]").GetAttribute("value").ShouldBe("203.0.113.0/24");

        editor.Find("textarea[data-testid=cms-allowed-ips]").Change("203.0.113.0/24\n 2001:db8::/32 \n\n");
        editor.Find("textarea[data-testid=cms-allowed-domains]").Change("tracking.example.com");
        await editor.Find("[data-testid=cms-save]").ClickAsync(new());

        await Api.Received(1).UpdatePageAsync(PageId, Arg.Is<SaveCmsPageRequest>(r =>
            r.AllowedIpRanges!.SequenceEqual(new[] { "203.0.113.0/24", "2001:db8::/32" }) && r.AllowedDomains!.SequenceEqual(new[] { "tracking.example.com" })), Arg.Any<CancellationToken>());

        Api.UpdatePageAsync(PageId, Arg.Any<SaveCmsPageRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(400, "validation",
            new Dictionary<string, string[]> { ["Page.AllowedDomains[0]"] = ["Enter host names such as tracking.example.com, without https:// or a path, one per line."] }));
        editor.Find("textarea[data-testid=cms-allowed-domains]").Change("https://x.example/");
        await editor.Find("[data-testid=cms-save]").ClickAsync(new());
        editor.WaitForAssertion(() => editor.Find("textarea[data-testid=cms-allowed-domains]").Closest(".mud-input-control")!.TextContent
            .ShouldContain("Enter host names such as tracking.example.com, without https:// or a path, one per line."));
    }

    private static Task Choose(IRenderedComponent<CmsPageEditor> editor, CmsAccess access) =>
        editor.InvokeAsync(() => editor.FindComponent<MudRadioGroup<CmsAccess>>().Instance.ValueChanged.InvokeAsync(access));
}
