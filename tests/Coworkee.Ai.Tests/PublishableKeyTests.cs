using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.ApiKeys;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Ai.Tests;

public sealed class PublishableKeyTests(AiApp app) : IAsyncLifetime
{
    private const string Shop = "https://shop.example.com";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Creating_a_publishable_key_needs_its_own_permission()
    {
        var creator = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId);
        (await TryCreateAsync(creator, Publishable(NotePermissions.View))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // a personal key with the same scope is fine
        (await TryCreateAsync(creator, Personal(NotePermissions.View))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var publisher = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var created = await CreateAsync(publisher, Publishable(NotePermissions.View));

        created.Secret.ShouldStartWith(ApiKeyDefaults.PublishablePrefix);
        created.Secret.Length.ShouldBe(ApiKeyDefaults.PublishablePrefix.Length + 64);
        created.Key.Kind.ShouldBe(ApiKeyKind.Publishable);
        created.Key.Origins.ShouldBe([Shop]);
        created.Key.Prefix.ShouldBe(created.Secret[..(ApiKeyDefaults.PublishablePrefix.Length + 6)]);
    }

    [Fact]
    public async Task The_owner_reads_a_publishable_secret_others_do_not()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var other = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var publishable = await CreateAsync(owner, Publishable(NotePermissions.View));
        var personal = await CreateAsync(owner, Personal(NotePermissions.View));

        var mine = (await owner.GetFromJsonAsync<ApiKeyDto[]>("/api/v1/identity/api-keys", Ct))!;
        mine.Single(k => k.Id == publishable.Key.Id).PublishableKey.ShouldBe(publishable.Secret);
        mine.Single(k => k.Id == personal.Key.Id).PublishableKey.ShouldBeNull();
        (await owner.GetStringAsync("/api/v1/identity/api-keys", Ct)).ShouldNotContain(personal.Secret[10..]);
        (await KeyAsync(personal.Key.Id)).PublishableSecret.ShouldBeNull();

        (await other.GetFromJsonAsync<ApiKeyDto[]>("/api/v1/identity/api-keys", Ct))!.ShouldBeEmpty();
        (await other.GetStringAsync("/api/v1/identity/api-keys", Ct)).ShouldNotContain(publishable.Secret[10..]);

        var all = await Admin.GetStringAsync("/odata/ApiKeys", Ct);
        JsonNode.Parse(all)!["value"]!.AsArray().Count.ShouldBe(2);
        all.ShouldNotContain(publishable.Secret[10..]);
        all.ShouldNotContain("PublishableSecret");
        (await Admin.GetStringAsync($"/odata/ApiKeys({publishable.Key.Id})", Ct)).ShouldNotContain(publishable.Secret[10..]);
        (await Admin.GetAsync($"/odata/ApiKeys?$select=PublishableSecret", Ct)).IsSuccessStatusCode.ShouldBeFalse();
    }

    [Fact]
    public async Task A_publishable_key_dies_when_its_owner_loses_create_publishable()
    {
        var userId = await app.UserAsync(Admin);
        var user = app.As(userId, _setup.TenantId);
        var role = await AiApp.RoleAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View);
        await AiApp.SetRolesAsync(Admin, userId, role);
        var noteId = await NoteAsync(_setup.TenantId, "Shared");
        // the user may view this one note through a role of its own, whatever his roles give
        var viewer = await AiApp.RoleAsync(Admin, NotePermissions.View);
        await app.InDbAsync(async db =>
        {
            db.Add(new ResourcePermission
            {
                TenantId = _setup.TenantId, ResourceType = nameof(TenantNote), ResourceId = noteId, PrincipalType = PrincipalType.User, PrincipalId = userId, RoleId = viewer,
            });
            return await db.SaveChangesAsync(Ct);
        });
        var key = KeyClient((await CreateAsync(user, Publishable(NotePermissions.View))).Secret);
        (await key.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await key.GetAsync($"/test/tenant-notes/{noteId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // without Notes.View in his roles the note's own grant still counts (InScopeAsync)
        await GrantAsync(role, ApiKeyPermissions.CreatePublishable);
        (await key.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await key.GetAsync($"/test/tenant-notes/{noteId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // ApiKeys.Create keeps personal keys alive, not publishable ones: on the resource path ...
        await GrantAsync(role, ApiKeyPermissions.Create);
        (await key.GetAsync($"/test/tenant-notes/{noteId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // ... and on the granted path (GetGrantedAsync)
        await GrantAsync(role, ApiKeyPermissions.Create, NotePermissions.View);
        (await key.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await key.GetAsync($"/test/tenant-notes/{noteId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await key.GetFromJsonAsync<string[]>("/api/v1/identity/permissions/me", Ct))!.ShouldBeEmpty();

        await GrantAsync(role, ApiKeyPermissions.CreatePublishable, NotePermissions.View);
        (await key.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_publishable_key_takes_only_view_scopes_outside_admin_groups()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, IdentityPermissions.Users.View, NotePermissions.View, NotePermissions.Write), _setup.TenantId);

        var refused = await TryCreateAsync(user, Publishable(IdentityPermissions.Users.View));
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ErrorsAsync(refused)).Keys.ShouldContain(nameof(CreateApiKeyRequest.Scopes));
        (await TryCreateAsync(user, Publishable(NotePermissions.View))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await TryCreateAsync(user, Publishable(ApiKeyPermissions.Create))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await TryCreateAsync(user, Publishable(NotePermissions.Write))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var offered = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!;
        offered.Select(g => g.Name).ShouldNotContain(IdentityPermissions.GroupName);
        offered.Select(g => g.Name).ShouldNotContain(ApiKeyPermissions.GroupName);
        offered.SelectMany(g => g.Permissions).Select(p => p.Name).ShouldContain(NotePermissions.View);
        offered.SelectMany(g => g.Permissions).ShouldAllBe(p => p.Name.EndsWith(".View"));
        // personal keys still get everything
        (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes", Ct))!.Select(g => g.Name).ShouldContain(IdentityPermissions.GroupName);
    }

    [Fact]
    public async Task A_view_permission_implying_an_administrative_one_is_no_publishable_scope()
    {
        // the checker grants what a scope implies: Notes.Shared.View brings Identity.Users.View along
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.SharedView, NotePermissions.View), _setup.TenantId);

        var refused = await TryCreateAsync(user, Publishable(NotePermissions.SharedView));
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = await ErrorsAsync(refused);
        errors.Keys.ShouldContain(nameof(CreateApiKeyRequest.Scopes));
        errors[nameof(CreateApiKeyRequest.Scopes)].ShouldContain(m => m.Contains(IdentityPermissions.Users.View));
        (await TryCreateAsync(user, Publishable(NotePermissions.View, NotePermissions.SharedView))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await TryCreateAsync(user, Personal(NotePermissions.SharedView))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var offered = (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes?kind=Publishable", Ct))!.SelectMany(g => g.Permissions).Select(p => p.Name).ToList();
        offered.ShouldContain(NotePermissions.View);
        offered.ShouldNotContain(NotePermissions.SharedView);
        (await Admin.GetFromJsonAsync<PermissionGroupDto[]>("/api/v1/identity/api-keys/scopes", Ct))!.SelectMany(g => g.Permissions).Select(p => p.Name)
            .ShouldContain(NotePermissions.SharedView);
    }

    // every permission group of the library holds administration or personal data (Files: everyone's registration documents); a new group must be added
    [Fact]
    public void Every_library_permission_group_stays_out_of_publishable_keys_by_default()
    {
        var groups = typeof(ApiKeyPermissions).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Permissions", StringComparison.Ordinal))
            .Select(t => t.GetField("GroupName", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            .Where(f => f is { IsLiteral: true })
            .Select(f => (string)f!.GetRawConstantValue()!)
            .ToList();

        groups.ShouldContain("Files");
        groups.Count.ShouldBeGreaterThan(20);
        groups.Except(new ApiKeyOptions().PublishableDeniedGroups).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_publishable_key_sends_only_requests_that_check_a_permission()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId);
        var publishable = KeyClient((await CreateAsync(owner, Publishable(NotePermissions.View))).Secret);
        var personal = KeyClient((await CreateAsync(owner, Personal(NotePermissions.View))).Secret, origin: null);

        // an app request without a permission (in the library: chats, notifications, the profile) acts on the owner's own data unchecked
        (await personal.GetAsync("/test/notes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await publishable.GetAsync("/test/notes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // the library's own endpoints refuse it, apart from OData, the web component endpoints and what answers about the key itself
        (await personal.GetAsync("/api/v1/identity/api-keys", Ct)).StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized);
        (await publishable.GetAsync("/api/v1/identity/api-keys", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await publishable.GetAsync("/api/v1/ai/sessions", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await publishable.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await publishable.GetAsync("/api/v1/identity/permissions/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await publishable.GetAsync("/test/claims", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // an app request mapped from its [Get] runs through the library's mapping code, yet it is the app's: the key reaches it. What its handler
    // sends in turn and what the system sends inside the request are not the key's own requests
    [Fact]
    public async Task A_publishable_key_reaches_the_apps_attributed_requests_and_their_inner_requests()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var publishable = KeyClient((await CreateAsync(owner, Publishable(NotePermissions.View))).Secret);

        var count = await publishable.GetAsync("/api/v1/test/note-count", Ct);
        count.StatusCode.ShouldBe(HttpStatusCode.OK, await count.Content.ReadAsStringAsync(Ct));
        (await publishable.GetAsync("/test/notes-as-system", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Mcp_refuses_a_publishable_key()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var publishable = KeyClient((await CreateAsync(owner, Publishable(NotePermissions.View))).Secret);

        (await publishable.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_publishable_key_needs_origins()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);

        foreach (var origins in new string[][] { [], ["null"], ["*"], ["ftp://shop.example.com"], ["https://user:pw@shop.example.com"] })
        {
            var response = await TryCreateAsync(user, Publishable(NotePermissions.View) with { Origins = origins });
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, string.Join(",", origins));
            (await ErrorsAsync(response)).Keys.ShouldContain(k => k.Contains(nameof(CreateApiKeyRequest.Origins)));
        }

        var created = await CreateAsync(user, Publishable(NotePermissions.View) with { Origins = ["https://Shop.Example.com:443/", "https://shop.example.com", "http://localhost:5173/x?y"] });
        created.Key.Origins.ShouldBe(["https://shop.example.com", "http://localhost:5173"]);
        (await KeyAsync(created.Key.Id)).Origins.ShouldBe(["https://shop.example.com", "http://localhost:5173"]);

        // personal keys have no origins to check, so they take none
        (await TryCreateAsync(app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId),
            Personal(NotePermissions.View) with { Origins = [Shop] })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_publishable_key_answers_only_its_origins()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var secret = (await CreateAsync(user, Publishable(NotePermissions.View))).Secret;

        (await KeyClient(secret).GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KeyClient(secret, "https://evil.example").GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await KeyClient(secret, "null").GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await KeyClient(secret, origin: null).GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var referred = KeyClient(secret, origin: null);
        referred.DefaultRequestHeaders.Referrer = new Uri("https://shop.example.com/products/1");
        (await referred.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var sameHost = KeyClient(secret, origin: null);
        sameHost.DefaultRequestHeaders.Referrer = new Uri("http://localhost/page");
        (await sameHost.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KeyClient(secret, "http://localhost").GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        // another port of the API's host is another site
        (await KeyClient(secret, "http://localhost:5173").GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        // Origin wins over Referer
        var mixed = KeyClient(secret, "https://evil.example");
        mixed.DefaultRequestHeaders.Referrer = new Uri("https://shop.example.com/");
        (await mixed.GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_publishable_key_cannot_manage_keys_or_act_as_a_personal_key()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var created = await CreateAsync(user, Publishable(NotePermissions.View));
        var key = KeyClient(created.Secret);

        // the key endpoints of the library do not take a publishable key at all
        (await TryCreateAsync(key, Publishable(NotePermissions.View))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await key.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var claims = (await key.GetFromJsonAsync<string[][]>("/test/claims", Ct))!;
        claims.ShouldContain(c => c[0] == ApiKeyDefaults.KindClaim && c[1] == nameof(ApiKeyKind.Publishable));

        // a personal key says so too
        var personal = await CreateAsync(app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId), Personal(NotePermissions.View));
        (await KeyClient(personal.Secret, origin: null).GetFromJsonAsync<string[][]>("/test/claims", Ct))!
            .ShouldContain(c => c[0] == ApiKeyDefaults.KindClaim && c[1] == nameof(ApiKeyKind.Personal));
    }

    [Fact]
    public async Task A_key_with_ip_ranges_refuses_other_addresses()
    {
        string[] ranges = ["203.0.113.0/24", "2001:db8::/32"];
        var personal = await CreateAsync(app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId),
            Personal(NotePermissions.View) with { AllowedIpRanges = ranges });
        personal.Key.AllowedIpRanges.ShouldBe(ranges);
        var publishable = await CreateAsync(app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId),
            Publishable(NotePermissions.View) with { AllowedIpRanges = ranges });

        foreach (var secret in new[] { personal.Secret, publishable.Secret })
        {
            (await FromAsync(secret, "203.0.113.7")).ShouldBe(HttpStatusCode.OK);
            (await FromAsync(secret, "::ffff:203.0.113.7")).ShouldBe(HttpStatusCode.OK);
            (await FromAsync(secret, "2001:db8::5")).ShouldBe(HttpStatusCode.OK);
            (await FromAsync(secret, "198.51.100.1")).ShouldBe(HttpStatusCode.Unauthorized);
            // behind a trusted proxy the forwarded address counts, from anyone else it does not
            (await FromAsync(secret, "10.0.0.5", "203.0.113.7")).ShouldBe(HttpStatusCode.OK);
            (await FromAsync(secret, "10.0.0.5", "198.51.100.1")).ShouldBe(HttpStatusCode.Unauthorized);
            (await FromAsync(secret, "198.51.100.1", "203.0.113.7")).ShouldBe(HttpStatusCode.Unauthorized);
            (await FromAsync(secret, null)).ShouldBe(HttpStatusCode.Unauthorized);
        }

        // a key without ranges works from anywhere
        var open = await CreateAsync(app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId), Personal(NotePermissions.View));
        (await FromAsync(open.Secret, "198.51.100.1")).ShouldBe(HttpStatusCode.OK);
        (await FromAsync(open.Secret, null)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_stored_range_that_does_not_read_refuses_instead_of_failing()
    {
        var key = await CreateAsync(app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId),
            Personal(NotePermissions.View) with { AllowedIpRanges = ["203.0.113.0/24"] });
        await app.InDbAsync(async db =>
        {
            var stored = await db.Set<ApiKey>().IgnoreQueryFilters().SingleAsync(k => k.Id == key.Key.Id, Ct);
            stored.AllowedIpRanges = ["not a range", "203.0.113.0/24"];
            await db.SaveChangesAsync(Ct);
            return 0;
        });

        (await FromAsync(key.Secret, "203.0.113.7")).ShouldBe(HttpStatusCode.OK);
        (await FromAsync(key.Secret, "198.51.100.1")).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Invalid_ip_ranges_are_refused_and_stored_canonical()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, NotePermissions.View), _setup.TenantId);

        var created = await CreateAsync(user, Personal(NotePermissions.View) with { AllowedIpRanges = ["10.1.2.3/8", " 2001:DB8::1/32 "] });
        created.Key.AllowedIpRanges.ShouldBe(["10.0.0.0/8", "2001:db8::/32"]);
        (await KeyAsync(created.Key.Id)).AllowedIpRanges.ShouldBe(["10.0.0.0/8", "2001:db8::/32"]);

        foreach (var invalid in new[] { "abc", "10.0.0.0/33", "10.1" })
        {
            var response = await TryCreateAsync(user, Personal(NotePermissions.View) with { AllowedIpRanges = [invalid] });
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, invalid);
            (await ErrorsAsync(response)).Keys.ShouldContain(k => k.Contains(nameof(CreateApiKeyRequest.AllowedIpRanges)));
        }
    }

    [Fact]
    public async Task Publishable_keys_stay_in_their_tenant()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.CreatePublishable, NotePermissions.View), _setup.TenantId);
        var created = await CreateAsync(user, Publishable(NotePermissions.View));
        await NoteAsync(_setup.TenantId, "Ours");
        await NoteAsync(Guid.NewGuid(), "Theirs");

        var notes = JsonNode.Parse(await KeyClient(created.Secret).GetStringAsync("/odata/TenantNotes", Ct))!["value"]!.AsArray();
        notes.Select(n => n!["Title"]?.GetValue<string>() ?? n["title"]!.GetValue<string>()).ShouldBe(["Ours"]);

        var stranger = await StrangerWithManageAsync();
        JsonNode.Parse(await stranger.GetStringAsync("/odata/ApiKeys", Ct))!["value"]!.AsArray().ShouldBeEmpty();
        (await stranger.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await KeyClient(created.Secret).GetAsync("/odata/TenantNotes", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static CreateApiKeyRequest Publishable(params string[] scopes) =>
        new("Shop widgets", null, DateTimeOffset.UtcNow.AddDays(30), scopes, ApiKeyKind.Publishable, [Shop]);

    private static CreateApiKeyRequest Personal(params string[] scopes) => new("Script", null, DateTimeOffset.UtcNow.AddDays(30), scopes);

    private static Task<HttpResponseMessage> TryCreateAsync(HttpClient client, CreateApiKeyRequest request) =>
        client.PostAsJsonAsync("/api/v1/identity/api-keys", request, Ct);

    private static async Task<CreatedApiKeyDto> CreateAsync(HttpClient client, CreateApiKeyRequest request)
    {
        var response = await TryCreateAsync(client, request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CreatedApiKeyDto>(Ct))!;
    }

    private static async Task<Dictionary<string, string[]>> ErrorsAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;

    private HttpClient KeyClient(string secret, string? origin = Shop)
    {
        var client = app.App.GetTestClient();
        client.DefaultRequestHeaders.Add(ApiKeyDefaults.Header, secret);
        if (origin is not null)
        {
            client.DefaultRequestHeaders.Add("Origin", origin);
        }

        return client;
    }

    // the address the test server reports as the peer, X-Forwarded-For as a proxy would write it
    private async Task<HttpStatusCode> FromAsync(string secret, string? ip, string? forwardedFor = null) =>
        (HttpStatusCode)(await app.App.GetTestServer().SendAsync(c =>
        {
            c.Request.Path = "/api/v1/identity/permissions/me";
            c.Request.Headers[ApiKeyDefaults.Header] = secret;
            c.Request.Headers.Origin = Shop;
            if (forwardedFor is not null)
            {
                c.Request.Headers["X-Forwarded-For"] = forwardedFor;
            }

            c.Connection.RemoteIpAddress = ip is null ? null : IPAddress.Parse(ip);
        }, Ct)).Response.StatusCode;

    private async Task GrantAsync(Guid role, params string[] permissions) =>
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();

    private async Task<Guid> NoteAsync(Guid tenantId, string title)
    {
        var note = new TenantNote { TenantId = tenantId, Title = title };
        await app.InDbAsync(db =>
        {
            db.Add(note);
            return db.SaveChangesAsync(Ct);
        });
        return note.Id;
    }

    private Task<ApiKey> KeyAsync(Guid id) => app.InDbAsync(db => db.Set<ApiKey>().IgnoreQueryFilters().AsNoTracking().SingleAsync(k => k.Id == id, Ct));

    private async Task<HttpClient> StrangerWithManageAsync()
    {
        var tenant = new Tenant { Name = "Globex", Identifier = "globex-" + Guid.NewGuid().ToString("N")[..6] };
        var stranger = new User { TenantId = tenant.Id, UserName = $"{Guid.NewGuid():N}@globex.test", Email = "boss@globex.test" };
        await app.InDbAsync(async db =>
        {
            db.Add(tenant);
            db.Add(stranger);
            db.Add(new PermissionGrant { TenantId = tenant.Id, Name = ApiKeyPermissions.Manage, ProviderType = PermissionProviderType.User, ProviderKey = stranger.Id });
            return await db.SaveChangesAsync(Ct);
        });
        return app.As(stranger.Id, tenant.Id);
    }
}
