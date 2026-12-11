using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Cms.Domain;
using Coworkee.Cms.Features.Pages;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Cms.Tests;

public sealed class PageAdminTests(CmsApp app) : IAsyncLifetime
{
    private const string Pages = "/api/v1/cms/pages";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static SaveCmsPageRequest Page(string slug = "about", string content = "# Hi", CmsFormat format = CmsFormat.Markdown, string title = "About") =>
        new(slug, title, format, content, Access: CmsAccess.SignedIn);

    private static async Task<CmsPageDto> CreateAsync(HttpClient client, SaveCmsPageRequest request)
    {
        var response = await client.PostAsJsonAsync(Pages, request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
    }

    private async Task<CmsPageDto> UpdateAsync(Guid id, SaveCmsPageRequest request)
    {
        var response = await Admin.PutAsJsonAsync($"{Pages}/{id}", request, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
    }

    private async Task<List<CmsPageVersionDto>> VersionsAsync(Guid id) =>
        (await Admin.GetFromJsonAsync<List<CmsPageVersionDto>>($"{Pages}/{id}/versions", Ct))!;

    private async Task<Guid> CreateUserAsync(string email, params string[] permissions)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct);
        response.EnsureSuccessStatusCode();
        var user = (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!;
        if (permissions.Length > 0)
        {
            var role = await CreateRoleAsync($"Role {email}", permissions);
            (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        }

        return user.Id;
    }

    private async Task<Guid> CreateRoleAsync(string name, params string[] permissions)
    {
        var role = await (await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest(name, null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        return role;
    }

    [Fact]
    public async Task Creating_a_page_stores_version_1_and_renders_markdown()
    {
        var page = await CreateAsync(Admin, Page());

        (page.Version, page.Slug, page.Title, page.Access, page.WithLayout).ShouldBe((1, "about", "About", CmsAccess.SignedIn, true));
        page.Html.ShouldContain("<h1");
        page.Content.ShouldBe("# Hi");
        var versions = await VersionsAsync(page.Id);
        versions.Select(v => v.Number).ShouldBe([1]);
        (versions[0].CreatedByName, versions[0].Content).ShouldBe(("Ada Admin", null));
        (await Admin.GetFromJsonAsync<CmsPageDto>($"{Pages}/{page.Id}", Ct))!.Html.ShouldBe(page.Html);
        (await Admin.GetFromJsonAsync<List<CmsPageSummaryDto>>(Pages, Ct))!.Select(p => p.Slug).ShouldBe(["about"]);
    }

    [Fact]
    public async Task Full_width_is_saved_shown_to_visitors_and_kept_by_a_restore()
    {
        var page = await CreateAsync(Admin, Page() with { FullWidth = true });
        page.FullWidth.ShouldBeTrue();
        (await Admin.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/about", Ct))!.FullWidth.ShouldBeTrue();

        // left out it stays, as from an older client or the assistant
        (await UpdateAsync(page.Id, Page(content: "kept"))).FullWidth.ShouldBeTrue();
        (await UpdateAsync(page.Id, Page(content: "two") with { FullWidth = false })).FullWidth.ShouldBeFalse();
        (await Admin.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/about", Ct))!.FullWidth.ShouldBeFalse();
        // placement is not part of a version: a restore keeps the page's
        (await UpdateAsync(page.Id, Page(content: "three") with { FullWidth = true })).FullWidth.ShouldBeTrue();
        var response = await Admin.PostAsync($"{Pages}/{page.Id}/versions/3/restore", null, Ct);
        (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!.FullWidth.ShouldBeTrue();
    }

    [Fact]
    public async Task Each_update_adds_a_version_and_restore_copies_an_old_one()
    {
        var page = await CreateAsync(Admin, Page(content: "one"));
        (await UpdateAsync(page.Id, Page(content: "two", title: "Two"))).Version.ShouldBe(2);
        (await UpdateAsync(page.Id, Page(content: "<p>three</p>", format: CmsFormat.Html))).Version.ShouldBe(3);

        var response = await Admin.PostAsync($"{Pages}/{page.Id}/versions/1/restore", null, Ct);
        response.EnsureSuccessStatusCode();
        var restored = (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;

        (restored.Version, restored.Content, restored.Format, restored.Title).ShouldBe((4, "one", CmsFormat.Markdown, "About"));
        restored.Html.ShouldContain("<p>one</p>");
        (await VersionsAsync(page.Id)).Select(v => v.Number).ShouldBe([4, 3, 2, 1]);
        var two = (await Admin.GetFromJsonAsync<CmsPageVersionDto>($"{Pages}/{page.Id}/versions/2", Ct))!;
        (two.Title, two.Content, two.Html).ShouldBe(("Two", "two", "<p>two</p>\n"));
        (await Admin.GetAsync($"{Pages}/{page.Id}/versions/9", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.PostAsync($"{Pages}/{page.Id}/versions/9/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_save_or_restore_over_a_newer_version_is_a_conflict_and_changes_nothing()
    {
        var page = await CreateAsync(Admin, Page(content: "one"));
        // another admin saved version 2 meanwhile
        await UpdateAsync(page.Id, Page(content: "two") with { ExpectedVersion = 1 });

        var save = await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page(content: "mine") with { ExpectedVersion = 1 }, Ct);
        var restore = await Admin.PostAsync($"{Pages}/{page.Id}/versions/1/restore?expectedVersion=1", null, Ct);

        save.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await save.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("title").GetString().ShouldBe(SaveCmsPageRequest.ChangedMeanwhile);
        restore.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await VersionsAsync(page.Id)).Select(v => v.Number).ShouldBe([2, 1]);
        (await Admin.GetFromJsonAsync<CmsPageDto>($"{Pages}/{page.Id}", Ct))!.Content.ShouldBe("two");

        // with the newest version, or without a check (assistant, scripts), both go through
        (await UpdateAsync(page.Id, Page(content: "three") with { ExpectedVersion = 2 })).Version.ShouldBe(3);
        (await Admin.PostAsync($"{Pages}/{page.Id}/versions/1/restore?expectedVersion=3", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UpdateAsync(page.Id, Page(content: "five"))).Version.ShouldBe(5);
    }

    [Theory]
    [InlineData(CmsFormat.Html)]
    [InlineData(CmsFormat.Markdown)]
    public async Task Rendering_strips_scripts_handlers_and_javascript_links(CmsFormat format)
    {
        const string content = "<script>x</script><img src=x onerror=alert(1)><a href=\"javascript:alert(1)\">a</a><a href=\"https://x.test\">b</a>"
            + "<iframe src=\"https://x.test\"></iframe><form action=\"https://x.test\"><input name=\"q\"></form><a href=\"data:text/html,x\">c</a>"
            + "<img src=\"data:image/png;base64,iVBORw0KGgo=\"><a href=\"/pages/help\">d</a>";

        var page = await CreateAsync(Admin, Page(content: content, format: format));

        page.Content.ShouldBe(content);
        page.Html.ShouldNotContain("<script", Case.Insensitive);
        page.Html.ShouldNotContain("onerror", Case.Insensitive);
        page.Html.ShouldNotContain("javascript:", Case.Insensitive);
        page.Html.ShouldNotContain("<iframe", Case.Insensitive);
        page.Html.ShouldNotContain("<form", Case.Insensitive);
        page.Html.ShouldNotContain("<input", Case.Insensitive);
        page.Html.ShouldNotContain("data:text", Case.Insensitive);
        page.Html.ShouldContain("<a href=\"https://x.test\" rel=\"noopener noreferrer\">b</a>");
        page.Html.ShouldContain("<a href=\"/pages/help\">d</a>");
        page.Html.ShouldContain("src=\"data:image/png;base64,iVBORw0KGgo=\"");
    }

    [Fact]
    public async Task Slug_must_be_valid_and_unique_per_tenant()
    {
        (await Admin.PostAsJsonAsync(Pages, Page("Bad Slug"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Pages, Page("help/"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await CreateAsync(Admin, Page("help/getting-started"));
        var about = await CreateAsync(Admin, Page("about"));

        var duplicate = await Admin.PostAsJsonAsync(Pages, Page("about"), Ct);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await duplicate.Content.ReadAsStringAsync(Ct)).ShouldContain("Another page already uses this address.");
        (await Admin.PutAsJsonAsync($"{Pages}/{about.Id}", Page("help/getting-started"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await UpdateAsync(about.Id, Page("about", "changed"))).Version.ShouldBe(2);

        var other = await app.CreateTenantAdminAsync();
        var theirs = await CreateAsync(app.As(other.UserId, other.TenantId), Page("about"));
        theirs.Version.ShouldBe(1);
        (await Admin.GetAsync($"{Pages}/{theirs.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.GetFromJsonAsync<List<CmsPageSummaryDto>>(Pages, Ct))!.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Access_by_roles_or_groups_needs_them()
    {
        (await Admin.PostAsJsonAsync(Pages, Page() with { Access = CmsAccess.Roles }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Pages, Page() with { Access = CmsAccess.Groups }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var role = Guid.NewGuid();

        var page = await CreateAsync(Admin, Page() with { Access = CmsAccess.Roles, RoleIds = [role, role], GroupIds = [Guid.NewGuid()] });

        page.RoleIds.ShouldBe([role]);
        page.GroupIds.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""<script>alert(1)</script>""")]
    [InlineData("""<path d="M0 0h24v24H0z" onclick="alert(1)"/>""")]
    [InlineData("""<image href="x" onerror="alert(1)"/>""")]
    public async Task An_icon_with_more_than_plain_shapes_is_refused(string icon)
    {
        var create = await Admin.PostAsJsonAsync(Pages, Page() with { Icon = icon }, Ct);
        create.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await create.Content.ReadAsStringAsync(Ct)).ShouldContain("Page.Icon");
        var page = await CreateAsync(Admin, Page() with { Icon = """<path d="M0 0h24v24H0z"/>""" });

        (await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page() with { Icon = icon }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await UpdateAsync(page.Id, Page() with { Icon = "fas fa-home" })).Icon.ShouldBe("fas fa-home");
    }

    [Fact]
    public async Task The_svg_of_any_picked_icon_fits()
    {
        // the icon picker writes the SVG: most Material icons are longer than the 200 characters the column had, the longest about 2,900
        var icon = $"""<path d="M0 0{string.Concat(Enumerable.Repeat("h1v1", 730))}z"/>""";
        icon.Length.ShouldBeGreaterThan(2900);

        (await CreateAsync(Admin, Page() with { Icon = icon })).Icon.ShouldBe(icon);
        // longer inside the path data, so trimming the icon cannot shorten it
        var tooLong = await Admin.PostAsJsonAsync(Pages, Page("too-long") with { Icon = icon.Replace("z", string.Concat(Enumerable.Repeat("h1v1", 1000)) + "z") }, Ct);
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await tooLong.Content.ReadAsStringAsync(Ct)).ShouldContain("The icon is too long.");
    }

    [Fact]
    public async Task Every_message_of_a_refused_page_is_a_text_the_client_translates()
    {
        // FluentValidation's own messages came translated by the server but named the property in English ("'Title' darf nicht leer sein.")
        using var request = new HttpRequestMessage(HttpMethod.Post, Pages)
        {
            Content = JsonContent.Create(Page(slug: "", title: "") with { Format = (CmsFormat)9, Access = CmsAccess.Roles, RoleIds = [.. Enumerable.Range(0, 101).Select(_ => Guid.NewGuid())] }),
        };
        request.Headers.AcceptLanguage.ParseAdd("de");

        var response = await Admin.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var messages = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(m => m.GetString()!)).ToList();
        messages.ShouldBe(["Enter the address of the page.", "Enter a title.", "Choose Markdown or HTML.", "At most 100 roles."], ignoreOrder: true);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx")))
        {
            root = root.Parent!;
        }

        foreach (var file in Directory.GetFiles(Path.Combine(root.FullName, "src", "Coworkee.Localization", "Localization"), "*.json"))
        {
            var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            messages.Where(m => !texts.ContainsKey(m)).ShouldBeEmpty(Path.GetFileName(file));
        }
    }

    [Fact]
    public async Task A_save_in_the_same_instant_as_another_answers_409_not_500()
    {
        var page = await CreateAsync(Admin, Page());
        // the other save came first and numbered version 2; this one read the page before it
        await app.InDbAsync(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId), async services =>
        {
            var db = services.GetRequiredService<CmsTestDbContext>();
            db.Add(new CmsPageVersion { TenantId = _setup.TenantId, PageId = page.Id, Number = 2, Title = "About", Content = "other" });
            return await db.SaveChangesAsync(Ct);
        });

        var response = await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page(content: "mine"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(SaveCmsPageRequest.ChangedMeanwhile);

        // saves at once: each is saved or answers 409, none fails
        var saves = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page(content: $"at once {i}"), Ct)));
        saves.Select(r => r.StatusCode).Where(s => s is not (HttpStatusCode.OK or HttpStatusCode.Conflict)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_save_leaves_nothing_for_the_next_command_of_the_scope()
    {
        var page = await CreateAsync(Admin, Page());
        await app.InDbAsync(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId), async services =>
        {
            var db = services.GetRequiredService<CmsTestDbContext>();
            db.Add(new CmsPageVersion { TenantId = _setup.TenantId, PageId = page.Id, Number = 2, Title = "About", Content = "other" });
            return await db.SaveChangesAsync(Ct);
        });

        var (refused, next) = await app.InDbAsync(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId), async services =>
        {
            var dispatcher = services.GetRequiredService<IDispatcher>();
            var refused = await dispatcher.SendAsync(new UpdateCmsPageCommand(page.Id, Page(content: "mine")), Ct);
            return (refused, await dispatcher.SendAsync(new CreateCmsPageCommand(Page("next")), Ct));
        });

        refused.Error!.Code.ShouldBe("cms.changed");
        next.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Access_is_required_on_create_and_update()
    {
        var create = await Admin.PostAsJsonAsync(Pages, new { slug = "about", title = "About", format = "Markdown", content = "# Hi" }, Ct);
        create.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await create.Content.ReadAsStringAsync(Ct)).ShouldContain("Page.Access");
        var role = Guid.NewGuid();
        var page = await CreateAsync(Admin, Page() with { Access = CmsAccess.Roles, RoleIds = [role] });

        // a partial update (e.g. by the assistant) must not widen a restricted page
        var update = await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", new { slug = "about", title = "About", format = "Markdown", content = "typo fixed" }, Ct);
        update.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await update.Content.ReadAsStringAsync(Ct)).ShouldContain("Page.Access");

        var stored = await Admin.GetFromJsonAsync<CmsPageDto>($"{Pages}/{page.Id}", Ct);
        stored!.Access.ShouldBe(CmsAccess.Roles);
        stored.RoleIds.ShouldBe([role]);
    }

    [Fact]
    public async Task Without_Cms_Manage_the_admin_api_is_forbidden()
    {
        var page = await CreateAsync(Admin, Page());
        var bob = app.As(await CreateUserAsync("bob@acme.test"), _setup.TenantId);

        (await bob.GetAsync(Pages, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.PostAsJsonAsync(Pages, Page("mine"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.PostAsJsonAsync($"{Pages}/preview", new CmsPreviewRequest(CmsFormat.Markdown, "# Hi"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.GetAsync($"{Pages}/{page.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.PutAsJsonAsync($"{Pages}/{page.Id}", Page(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.DeleteAsync($"{Pages}/{page.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.GetAsync($"{Pages}/{page.Id}/versions", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.PostAsync($"{Pages}/{page.Id}/versions/1/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.App.GetTestClient().GetAsync(Pages, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var editor = app.As(await CreateUserAsync("eve@acme.test", CmsPermissions.Manage), _setup.TenantId);
        (await editor.GetAsync(Pages, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deleting_a_page_removes_its_versions()
    {
        var page = await CreateAsync(Admin, Page());
        await UpdateAsync(page.Id, Page(content: "two"));
        var kept = await CreateAsync(Admin, Page("kept"));

        (await Admin.DeleteAsync($"{Pages}/{page.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Admin.GetAsync($"{Pages}/{page.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.GetAsync($"{Pages}/{page.Id}/versions", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.DeleteAsync($"{Pages}/{page.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var versions = await app.InDbAsync(new ImpersonatedUser(null, null), services =>
            services.GetRequiredService<CmsTestDbContext>().Set<CmsPageVersion>().IgnoreQueryFilters().Select(v => v.PageId).ToListAsync(Ct));
        versions.ShouldBe([kept.Id]);
    }

    [Fact]
    public async Task Pages_are_an_odata_set_for_managers_of_the_tenant_without_source_and_access_lists()
    {
        await CreateAsync(Admin, Page("about", "# Secret source") with { Access = CmsAccess.Groups, GroupIds = [Guid.NewGuid()] });
        var other = await app.CreateTenantAdminAsync();
        await CreateAsync(app.As(other.UserId, other.TenantId), Page("theirs"));
        var bob = app.As(await CreateUserAsync("bob@acme.test"), _setup.TenantId);

        var rows = (await Admin.GetFromJsonAsync<JsonElement>("/odata/CmsPages?$filter=contains(Title,'About')", Ct)).GetProperty("value");

        rows.GetArrayLength().ShouldBe(1);
        var row = rows[0];
        row.GetProperty("Slug").GetString().ShouldBe("about");
        row.GetProperty("Access").GetString().ShouldBe("Groups");
        row.GetProperty("Version").GetInt32().ShouldBe(1);
        row.TryGetProperty("Content", out _).ShouldBeFalse();
        row.TryGetProperty("RenderedHtml", out _).ShouldBeFalse();
        row.TryGetProperty("GroupIds", out _).ShouldBeFalse();
        (await Admin.GetFromJsonAsync<JsonElement>("/odata/CmsPages", Ct)).GetProperty("value").GetArrayLength().ShouldBe(1);
        (await bob.GetAsync("/odata/CmsPages", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_page_saved_once_lists_its_save_as_the_last_change_in_the_odata_set()
    {
        await CreateAsync(Admin, Page("first"));
        await CreateAsync(Admin, Page("second"));

        // the admin list shows, sorts and filters "Modified" on the OData set: a page saved once must have it too
        var rows = (await Admin.GetFromJsonAsync<JsonElement>("/odata/CmsPages?$orderby=ModifiedAt desc", Ct)).GetProperty("value");

        rows.EnumerateArray().Select(r => r.GetProperty("Slug").GetString()).ShouldBe(["second", "first"]);
        rows.EnumerateArray().ShouldAllBe(r => r.GetProperty("ModifiedAt").ValueKind == JsonValueKind.String);
    }

    [Fact]
    public async Task Preview_renders_without_storing()
    {
        var response = await Admin.PostAsJsonAsync($"{Pages}/preview", new CmsPreviewRequest(CmsFormat.Markdown, "**bold**<script>x</script>"), Ct);

        response.EnsureSuccessStatusCode();
        (await response.Content.ReadFromJsonAsync<string>(Ct)).ShouldBe("<p><strong>bold</strong></p>\n");
        (await Admin.GetFromJsonAsync<List<CmsPageSummaryDto>>(Pages, Ct))!.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_page_change_signals_every_signed_in_user_of_the_tenant_without_its_content()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var (connection, events) = await app.ConnectAsync(bob, _setup.TenantId, CmsTopics.Changed);
        await using var _ = connection;
        await Should.ThrowAsync<HubException>(() => connection.InvokeAsync(RealtimeHubMethods.Subscribe, RealtimeTopics.Type(nameof(CmsPage)), Ct));

        var page = await CreateAsync(Admin, Page(content: "secret words"));
        await WaitForAsync(() => events.Count(e => e.Topic == CmsTopics.Changed) == 1);
        (await Admin.DeleteAsync($"{Pages}/{page.Id}", Ct)).EnsureSuccessStatusCode();
        await WaitForAsync(() => events.Count(e => e.Topic == CmsTopics.Changed) == 2);

        events.ShouldAllBe(e => e.Type == RealtimeEventTypes.Signal && e.Actor == null);
        events.ShouldAllBe(e => !e.Payload.ToString().Contains("secret") && !e.Payload.ToString().Contains(page.Id.ToString()));
    }

    [Fact]
    public async Task Visible_pages_follow_their_access()
    {
        var reader = await CreateRoleAsync("Readers");
        var bob = await CreateUserAsync("bob@acme.test");
        var carl = await CreateUserAsync("carl@acme.test");
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{carl}/roles", new IdListRequest([reader]), Ct)).EnsureSuccessStatusCode();
        await CreateAsync(Admin, Page("public") with { Access = CmsAccess.Anonymous });
        await CreateAsync(Admin, Page("members"));
        await CreateAsync(Admin, Page("readers") with { Access = CmsAccess.Roles, RoleIds = [reader] });
        await CreateAsync(Admin, Page("team") with { Access = CmsAccess.Groups, GroupIds = [Guid.NewGuid()] });

        Task<List<string>> VisibleAsync(ICurrentUser user) => app.InDbAsync(user, async services =>
        {
            var pages = services.GetRequiredService<CmsTestDbContext>().Set<CmsPage>().IgnoreQueryFilters().Where(p => p.TenantId == _setup.TenantId);
            return (await services.GetRequiredService<CmsAccessService>().VisibleAsync(pages, p => p.Slug, Ct)).Order(StringComparer.Ordinal).ToList();
        });

        (await VisibleAsync(new ImpersonatedUser(null, null))).ShouldBe(["public"]);
        (await VisibleAsync(new ImpersonatedUser(bob, _setup.TenantId))).ShouldBe(["members", "public"]);
        (await VisibleAsync(new ImpersonatedUser(carl, _setup.TenantId))).ShouldBe(["members", "public", "readers"]);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50, Ct);
        }

        condition().ShouldBeTrue();
    }
}
