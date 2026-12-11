using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Cms.Tests;

public sealed class PageAccessTests(CmsApp app) : IAsyncLifetime
{
    private const string Pages = "/api/v1/cms/pages";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient SignedOut => app.App.GetTestClient();

    private static SaveCmsPageRequest Page(string slug, CmsAccess access = CmsAccess.SignedIn) => new(slug, slug, CmsFormat.Html, $"<p>{slug}</p>", Access: access);

    private static async Task<CmsPageDto> CreateAsync(HttpClient client, SaveCmsPageRequest request)
    {
        var response = await client.PostAsJsonAsync(Pages, request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
    }

    private static async Task<HttpStatusCode> OpenAsync(HttpClient client, string slug) => (await client.GetAsync($"{Pages}/by-slug/{slug}", Ct)).StatusCode;

    private static async Task<List<string>> VisibleAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Select(p => p.Slug).Order().ToList();

    private async Task<Guid> CreateUserAsync(string email)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id;
    }

    private async Task<Guid> CreateRoleAsync(string name, params Guid[] holders)
    {
        var role = await (await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest(name, null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        foreach (var holder in holders)
        {
            (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{holder}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        }

        return role;
    }

    private async Task<Guid> GroupAsync(string name, Guid? parent = null, params Guid[] members)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null, parent), Ct);
        response.EnsureSuccessStatusCode();
        var group = await response.Content.ReadFromJsonAsync<Guid>(Ct);
        if (members.Length > 0)
        {
            (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest(members), Ct)).EnsureSuccessStatusCode();
        }

        return group;
    }

    [Fact]
    public async Task Anonymous_pages_are_readable_signed_out_and_others_are_not_found()
    {
        var role = await CreateRoleAsync("Readers");
        var group = await GroupAsync("Team");
        await CreateAsync(Admin, Page("public", CmsAccess.Anonymous));
        await CreateAsync(Admin, Page("members"));
        await CreateAsync(Admin, Page("readers", CmsAccess.Roles) with { RoleIds = [role] });
        await CreateAsync(Admin, Page("team", CmsAccess.Groups) with { GroupIds = [group] });

        var view = (await SignedOut.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/public", Ct))!;
        (view.Slug, view.Title, view.Html, view.WithLayout, view.Version).ShouldBe(("public", "public", "<p>public</p>", true, 1));
        foreach (var slug in new[] { "members", "readers", "team", "missing" })
        {
            (await OpenAsync(SignedOut, slug)).ShouldBe(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task SignedIn_pages_reach_every_user_of_the_tenant_only()
    {
        await CreateAsync(Admin, Page("members"));
        await CreateAsync(Admin, Page("public", CmsAccess.Anonymous));
        var bob = app.As(await CreateUserAsync("bob@acme.test"), _setup.TenantId);
        var other = await app.CreateTenantAdminAsync();
        var outsider = app.As(other.UserId, other.TenantId);

        (await OpenAsync(bob, "members")).ShouldBe(HttpStatusCode.OK);
        (await OpenAsync(outsider, "members")).ShouldBe(HttpStatusCode.NotFound);
        // signed in, an anonymous page of another tenant is not visible either
        (await OpenAsync(bob, "public")).ShouldBe(HttpStatusCode.OK);
        (await OpenAsync(outsider, "public")).ShouldBe(HttpStatusCode.NotFound);
        (await VisibleAsync(outsider)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Role_pages_reach_role_holders_and_group_pages_reach_members_and_sub_group_members()
    {
        var erin = await CreateUserAsync("erin@acme.test");
        var frank = await CreateUserAsync("frank@acme.test");
        var gina = await CreateUserAsync("gina@acme.test");
        var role = await CreateRoleAsync("Readers", erin);
        var parent = await GroupAsync("Parent", null, erin);
        var child = await GroupAsync("Child", parent, frank);
        await CreateAsync(Admin, Page("readers", CmsAccess.Roles) with { RoleIds = [role] });
        await CreateAsync(Admin, Page("child-team", CmsAccess.Groups) with { GroupIds = [child] });

        var asErin = app.As(erin, _setup.TenantId);
        var asFrank = app.As(frank, _setup.TenantId);
        var asGina = app.As(gina, _setup.TenantId);
        (await OpenAsync(asErin, "readers")).ShouldBe(HttpStatusCode.OK);
        (await OpenAsync(asFrank, "readers")).ShouldBe(HttpStatusCode.NotFound);
        (await OpenAsync(asErin, "child-team")).ShouldBe(HttpStatusCode.OK);
        (await OpenAsync(asFrank, "child-team")).ShouldBe(HttpStatusCode.OK);
        (await OpenAsync(asGina, "child-team")).ShouldBe(HttpStatusCode.NotFound);

        // a group selection narrows what a member reaches
        var other = await GroupAsync("Other", null, erin);
        (await asErin.PutAsJsonAsync("/api/v1/identity/groups/mine/selection", new IdListRequest([other]), Ct)).EnsureSuccessStatusCode();
        (await OpenAsync(asErin, "child-team")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Visible_lists_only_what_the_caller_may_open()
    {
        var erin = await CreateUserAsync("erin@acme.test");
        var bob = await CreateUserAsync("bob@acme.test");
        var role = await CreateRoleAsync("Readers", erin);
        await CreateAsync(Admin, Page("public", CmsAccess.Anonymous) with { InFooter = true, FooterOrder = 2, Icon = "info", WithLayout = false });
        await CreateAsync(Admin, Page("members"));
        await CreateAsync(Admin, Page("readers", CmsAccess.Roles) with { RoleIds = [role] });
        await CreateAsync(Admin, Page("team", CmsAccess.Groups) with { GroupIds = [Guid.NewGuid()] });

        (await VisibleAsync(SignedOut)).ShouldBe(["public"]);
        (await VisibleAsync(app.As(bob, _setup.TenantId))).ShouldBe(["members", "public"]);
        (await VisibleAsync(app.As(erin, _setup.TenantId))).ShouldBe(["members", "public", "readers"]);
        var pub = (await SignedOut.GetFromJsonAsync<List<CmsVisiblePageDto>>($"{Pages}/visible", Ct))!.Single();
        // without the layout the navigation opens it in a new tab by default
        (pub.Icon, pub.InFooter, pub.FooterOrder, pub.Access, pub.WithLayout).ShouldBe(("info", true, 2, CmsAccess.Anonymous, false));
    }

    [Fact]
    public async Task An_anonymous_slug_must_be_unique_across_tenants()
    {
        await CreateAsync(Admin, Page("imprint", CmsAccess.Anonymous));
        var other = await app.CreateTenantAdminAsync();
        var theirs = app.As(other.UserId, other.TenantId);

        var clash = await theirs.PostAsJsonAsync(Pages, Page("imprint", CmsAccess.Anonymous), Ct);
        clash.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await clash.Content.ReadAsStringAsync(Ct);
        body.ShouldContain("A page of another tenant already uses this address for everybody.");
        body.ShouldContain("Page.Slug");

        var signedIn = await CreateAsync(theirs, Page("imprint"));
        // switching it to anonymous clashes as well
        (await theirs.PutAsJsonAsync($"{Pages}/{signedIn.Id}", Page("imprint", CmsAccess.Anonymous), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // the owner may keep saving its own anonymous page
        var mine = (await Admin.GetFromJsonAsync<List<CmsPageSummaryDto>>(Pages, Ct))!.Single();
        (await Admin.PutAsJsonAsync($"{Pages}/{mine.Id}", Page("imprint", CmsAccess.Anonymous) with { Title = "Imprint" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignedOut.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/imprint", Ct))!.Title.ShouldBe("Imprint");
    }

    [Fact]
    public async Task A_duplicate_anonymous_slug_in_the_same_tenant_reports_one_error()
    {
        await CreateAsync(Admin, Page("imprint", CmsAccess.Anonymous));

        var response = await Admin.PostAsJsonAsync(Pages, Page("imprint", CmsAccess.Anonymous), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync(Ct);
        body.ShouldContain("Another page already uses this address.");
        body.ShouldNotContain("another tenant");
    }

    [Fact]
    public async Task Pages_of_a_deactivated_tenant_are_gone_for_signed_out_visitors()
    {
        var other = await app.CreateTenantAdminAsync();
        await CreateAsync(app.As(other.UserId, other.TenantId), Page("gone", CmsAccess.Anonymous));
        await CreateAsync(Admin, Page("here", CmsAccess.Anonymous));
        (await OpenAsync(SignedOut, "gone")).ShouldBe(HttpStatusCode.OK);

        await app.InDbAsync(new ImpersonatedUser(null, null), async services =>
        {
            var db = services.GetRequiredService<CmsTestDbContext>();
            (await db.Set<Tenant>().SingleAsync(t => t.Id == other.TenantId, Ct)).IsActive = false;
            return await db.SaveChangesAsync(Ct);
        });

        (await OpenAsync(SignedOut, "gone")).ShouldBe(HttpStatusCode.NotFound);
        (await VisibleAsync(SignedOut)).ShouldBe(["here"]);
    }

    [Fact]
    public async Task A_slug_over_200_characters_is_rejected()
    {
        (await SignedOut.GetAsync($"{Pages}/by-slug/{new string('a', 201)}", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Nested_slugs_resolve()
    {
        await CreateAsync(Admin, Page("legal/imprint", CmsAccess.Anonymous));

        (await SignedOut.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/legal/imprint", Ct))!.Slug.ShouldBe("legal/imprint");
        (await OpenAsync(SignedOut, "legal")).ShouldBe(HttpStatusCode.NotFound);
    }

    // a signed-out request as the test server's peer, with the headers a proxy would write
    private async Task<HttpStatusCode> OpenFromAsync(string path, string? peer, string host = "localhost", params (string Name, string Value)[] headers) =>
        (HttpStatusCode)(await app.App.GetTestServer().SendAsync(c =>
        {
            c.Request.Path = path;
            c.Request.Host = new HostString(host);
            foreach (var (name, value) in headers)
            {
                c.Request.Headers[name] = value;
            }

            c.Connection.RemoteIpAddress = peer is null ? null : IPAddress.Parse(peer);
        }, Ct)).Response.StatusCode;

    private async Task<List<string>> VisibleFromAsync(string host)
    {
        var context = await app.App.GetTestServer().SendAsync(c =>
        {
            c.Request.Path = $"{Pages}/visible";
            c.Request.Host = new HostString(host);
            c.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.4");
        }, Ct);
        return (await JsonSerializer.DeserializeAsync<List<CmsVisiblePageDto>>(context.Response.Body, JsonSerializerOptions.Web, Ct))!.Select(p => p.Slug).Order().ToList();
    }

    [Fact]
    public async Task A_page_restricted_to_ip_ranges_is_404_from_other_addresses()
    {
        await CreateAsync(Admin, Page("x", CmsAccess.Anonymous) with { AllowedIpRanges = ["203.0.113.0/24"] });
        const string path = $"{Pages}/by-slug/x";

        (await OpenFromAsync(path, "203.0.113.4")).ShouldBe(HttpStatusCode.OK);
        (await OpenFromAsync(path, "198.51.100.1")).ShouldBe(HttpStatusCode.NotFound);
        // a trusted proxy (private network) names the client
        (await OpenFromAsync(path, "10.0.0.5", headers: ("X-Forwarded-For", "203.0.113.4"))).ShouldBe(HttpStatusCode.OK);
        // a client's own header from outside decides nothing
        (await OpenFromAsync(path, "198.51.100.1", headers: ("X-Forwarded-For", "203.0.113.4"))).ShouldBe(HttpStatusCode.NotFound);
        (await OpenFromAsync(path, null)).ShouldBe(HttpStatusCode.NotFound);
        // the admin API ignores the restriction
        (await Admin.GetFromJsonAsync<List<CmsPageSummaryDto>>(Pages, Ct))!.ShouldContain(p => p.Slug == "x");
    }

    [Fact]
    public async Task A_page_restricted_to_a_domain_is_404_elsewhere()
    {
        await CreateAsync(Admin, Page("x", CmsAccess.Anonymous) with { AllowedDomains = ["tracking.example.com"] });
        await CreateAsync(Admin, Page("open", CmsAccess.Anonymous));
        const string path = $"{Pages}/by-slug/x";

        (await OpenFromAsync(path, "203.0.113.4", "Tracking.Example.com:8443")).ShouldBe(HttpStatusCode.OK);
        (await OpenFromAsync(path, "203.0.113.4", "other.example.com")).ShouldBe(HttpStatusCode.NotFound);
        (await OpenFromAsync(path, "10.0.0.5", "internal", ("X-Forwarded-Host", "tracking.example.com"))).ShouldBe(HttpStatusCode.OK);
        (await OpenFromAsync(path, "198.51.100.1", "internal", ("X-Forwarded-Host", "tracking.example.com"))).ShouldBe(HttpStatusCode.NotFound);
        (await VisibleFromAsync("other.example.com")).ShouldBe(["open"]);
        (await VisibleFromAsync("tracking.example.com")).ShouldBe(["open", "x"]);
    }

    [Fact]
    public async Task Restrictions_are_validated_and_need_the_manage_permission()
    {
        var badRange = await Admin.PostAsJsonAsync(Pages, Page("a") with { AllowedIpRanges = ["10.0.0.0/33"] }, Ct);
        badRange.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await badRange.Content.ReadAsStringAsync(Ct)).ShouldContain("Enter IP addresses or ranges such as 203.0.113.0/24, one per line.");
        var badDomain = await Admin.PostAsJsonAsync(Pages, Page("b") with { AllowedDomains = ["https://x.example/"] }, Ct);
        badDomain.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await badDomain.Content.ReadAsStringAsync(Ct)).ShouldContain("Enter host names such as tracking.example.com, without https:// or a path, one per line.");
        (await Admin.PostAsJsonAsync(Pages, Page("c") with { AllowedDomains = ["x.example:8443"] }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Pages, Page("d") with { AllowedIpRanges = [.. Enumerable.Range(0, 51).Select(i => $"10.0.{i}.0/24")] }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var bob = app.As(await CreateUserAsync("bob@acme.test"), _setup.TenantId);
        (await bob.PostAsJsonAsync(Pages, Page("e") with { AllowedIpRanges = ["203.0.113.0/24"] }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // stored trimmed, domains in lower case without the trailing dot
        var saved = await CreateAsync(Admin, Page("f") with { AllowedIpRanges = [" 203.0.113.0/24 "], AllowedDomains = ["Tracking.Example.com."] });
        saved.AllowedIpRanges.ShouldBe(["203.0.113.0/24"]);
        saved.AllowedDomains.ShouldBe(["tracking.example.com"]);

        // a page of tenant A with restrictions stays A's: tenant B neither opens, lists nor reads it
        var other = await app.CreateTenantAdminAsync();
        var theirs = app.As(other.UserId, other.TenantId);
        (await OpenAsync(theirs, "f")).ShouldBe(HttpStatusCode.NotFound);
        (await VisibleAsync(theirs)).ShouldNotContain("f");
        (await theirs.GetAsync($"{Pages}/{saved.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // the assistant's edit tool and older clients send no lists: the page must not open up to everybody
    [Fact]
    public async Task An_update_without_the_lists_keeps_the_restrictions_and_empty_lists_remove_them()
    {
        var page = await CreateAsync(Admin, Page("x", CmsAccess.Anonymous) with { AllowedIpRanges = ["203.0.113.0/24"], AllowedDomains = ["tracking.example.com"] });
        const string path = $"{Pages}/by-slug/x";

        var kept = await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page("x", CmsAccess.Anonymous) with { Title = "Renamed" }, Ct);
        kept.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = (await kept.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
        saved.Title.ShouldBe("Renamed");
        saved.AllowedIpRanges.ShouldBe(["203.0.113.0/24"]);
        saved.AllowedDomains.ShouldBe(["tracking.example.com"]);
        (await OpenFromAsync(path, "198.51.100.1", "tracking.example.com")).ShouldBe(HttpStatusCode.NotFound);
        (await OpenFromAsync(path, "203.0.113.4", "other.example.com")).ShouldBe(HttpStatusCode.NotFound);

        // one list given, the other left out: only the given one changes
        var domainsOnly = await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page("x", CmsAccess.Anonymous) with { AllowedDomains = [] }, Ct);
        saved = (await domainsOnly.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
        saved.AllowedIpRanges.ShouldBe(["203.0.113.0/24"]);
        saved.AllowedDomains.ShouldBeEmpty();
        (await OpenFromAsync(path, "203.0.113.4", "other.example.com")).ShouldBe(HttpStatusCode.OK);
        (await OpenFromAsync(path, "198.51.100.1")).ShouldBe(HttpStatusCode.NotFound);

        var cleared = await Admin.PutAsJsonAsync($"{Pages}/{page.Id}", Page("x", CmsAccess.Anonymous) with { AllowedIpRanges = [], AllowedDomains = [] }, Ct);
        saved = (await cleared.Content.ReadFromJsonAsync<CmsPageDto>(Ct))!;
        saved.AllowedIpRanges.ShouldBeEmpty();
        saved.AllowedDomains.ShouldBeEmpty();
        (await OpenFromAsync(path, "198.51.100.1", "other.example.com")).ShouldBe(HttpStatusCode.OK);
    }

    // a page saved before its web component was registered (the stored render lost the tag) shows it without another save
    [Fact]
    public async Task Html_pages_show_the_web_components_registered_now_without_another_save()
    {
        var page = await CreateAsync(Admin, Page("x", CmsAccess.Anonymous) with { Content = $"<div><{TestCmsModule.Widget} page-size=\"3\"></{TestCmsModule.Widget}></div>" });
        page.Html.ShouldBe($"<div><{TestCmsModule.Widget} page-size=\"3\"></{TestCmsModule.Widget}></div>");
        await app.InDbAsync(new ImpersonatedUser(null, null), async services =>
        {
            var db = services.GetRequiredService<CmsTestDbContext>();
            (await db.Set<CmsPage>().IgnoreQueryFilters().SingleAsync(p => p.Id == page.Id, Ct)).RenderedHtml = "<div></div>";
            return await db.SaveChangesAsync(Ct);
        });

        (await SignedOut.GetFromJsonAsync<CmsPageViewDto>($"{Pages}/by-slug/x", Ct))!.Html.ShouldContain($"<{TestCmsModule.Widget} page-size=\"3\">");
        // the editor's preview starts from the same render
        (await Admin.GetFromJsonAsync<CmsPageDto>($"{Pages}/{page.Id}", Ct))!.Html.ShouldContain($"<{TestCmsModule.Widget} page-size=\"3\">");
    }
}
