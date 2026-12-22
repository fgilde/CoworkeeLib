using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Notifications;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat.Tests;

/// <summary>Chats of groups of the organisation, free group chats with admins, who may be found, and the chat with thousands of people.</summary>
public sealed class ChatGroupTests(ChatApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private UserDto _bob = null!;
    private UserDto _carol = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _bob = await app.CreateUserAsync(_setup, "bob@acme.test", ChatPermissions.Use);
        _carol = await app.CreateUserAsync(_setup, "carol@acme.test", ChatPermissions.Use);
    }

    public ValueTask DisposeAsync()
    {
        TestSubgroupSwitch.Enabled = true;
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient Bob => app.As(_bob.Id, _setup.TenantId);

    private HttpClient Carol => app.As(_carol.Id, _setup.TenantId);

    [Fact]
    public async Task Creating_a_free_group_chat_needs_its_permission()
    {
        (await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Lunch", [_carol.Id]), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var dave = await app.CreateUserAsync(_setup, "dave@acme.test", ChatPermissions.CreateGroups);
        var group = await ReadAsync<ChatConversationDto>(await app.As(dave.Id, _setup.TenantId).PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Lunch", [_carol.Id]), Ct));

        // Chat.Groups.Create implies Chat.Use
        (await app.As(dave.Id, _setup.TenantId).GetAsync($"/api/v1/chat/chats/{group.Id}", Ct)).EnsureSuccessStatusCode();
        group.Members.Single(m => m.UserId == dave.Id).IsOwner.ShouldBeTrue();
    }

    [Fact]
    public async Task Admins_make_others_admins_one_admin_always_stays_and_the_longest_member_takes_over()
    {
        var group = await ReadAsync<ChatConversationDto>(await Admin.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Plan", [_bob.Id]), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/chat/chats/{group.Id}/members", new ChatMembersRequest([_carol.Id]), Ct)).EnsureSuccessStatusCode();

        (await Bob.PutAsJsonAsync($"/api/v1/chat/chats/{group.Id}/members/{_carol.Id}/owner", new SetChatOwnerRequest(true), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Admin.PutAsJsonAsync($"/api/v1/chat/chats/{group.Id}/members/{_setup.AdminUserId}/owner", new SetChatOwnerRequest(false), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var promoted = await ReadAsync<ChatConversationDto>(await Admin.PutAsJsonAsync($"/api/v1/chat/chats/{group.Id}/members/{_carol.Id}/owner", new SetChatOwnerRequest(true), Ct));
        promoted.Members.Where(m => m.IsOwner).Select(m => m.UserId).ShouldBe([_setup.AdminUserId, _carol.Id], ignoreOrder: true);
        (await Carol.PutAsJsonAsync($"/api/v1/chat/chats/{group.Id}/name", new RenameChatRequest("Carol's plan"), Ct)).EnsureSuccessStatusCode();
        (await Carol.PutAsJsonAsync($"/api/v1/chat/chats/{group.Id}/members/{_carol.Id}/owner", new SetChatOwnerRequest(false), Ct)).EnsureSuccessStatusCode();

        // the last admin leaves: Bob joined before Carol
        (await Admin.DeleteAsync($"/api/v1/chat/chats/{group.Id}/members/{_setup.AdminUserId}", Ct)).EnsureSuccessStatusCode();
        var left = await Bob.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{group.Id}", Ct);
        left!.Members.Select(m => (m.UserId, m.IsOwner)).ShouldBe([(_bob.Id, true), (_carol.Id, false)], ignoreOrder: true);
        left.Name.ShouldBe("Carol's plan");

        var members = await Bob.GetFromJsonAsync<List<ChatMemberDto>>($"/api/v1/chat/chats/{group.Id}/members?search=carol", Ct);
        members!.ShouldHaveSingleItem().UserId.ShouldBe(_carol.Id);
    }

    [Fact]
    public async Task The_chat_of_a_group_follows_its_members_and_its_name_live()
    {
        var sales = await CreateGroupAsync("Sales", null, _bob.Id);

        (await Carol.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var offered = (await Bob.GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups", Ct))!.ShouldHaveSingleItem();
        (offered.GroupId, offered.Name, offered.ConversationId).ShouldBe((sales, "Sales", (Guid?)null));
        (await Carol.GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups", Ct))!.ShouldBeEmpty();

        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct));
        (chat.GroupId, chat.Name, chat.IsGroup, chat.MemberCount, chat.Members.Count).ShouldBe(((Guid?)sales, "Sales", true, 1, 0));
        (await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct))).Id.ShouldBe(chat.Id);
        (await Bob.GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups?search=sal", Ct))!.Single().ConversationId.ShouldBe(chat.Id);
        await PostAsync(Bob, chat.Id, "<p>Kick-off at 9</p>");

        // an administrator of everything reads no chat he is not in
        (await Admin.GetAsync($"/api/v1/chat/chats/{chat.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Carol.GetAsync($"/api/v1/chat/chats/{chat.Id}/messages", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var (connection, events) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var _ = connection;
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{sales}/members/add", new IdListRequest([_carol.Id]), Ct)).EnsureSuccessStatusCode();

        var joined = (await Carol.GetFromJsonAsync<List<ChatConversationDto>>("/api/v1/chat/chats", Ct))!.ShouldHaveSingleItem();
        (joined.Id, joined.Unread, joined.MemberCount, joined.LastMessage).ShouldBe((chat.Id, 1, 2, "Kick-off at 9"));
        (await Carol.GetFromJsonAsync<UnreadCountDto>("/api/v1/chat/unread-count", Ct))!.Count.ShouldBe(1);
        await PostAsync(Bob, chat.Id, "<p>Welcome Carol</p>");
        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Message));
        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/read", null, Ct)).EnsureSuccessStatusCode();
        (await Carol.GetFromJsonAsync<UnreadCountDto>("/api/v1/chat/unread-count", Ct))!.Count.ShouldBe(0);
        (await Carol.GetFromJsonAsync<List<ChatMemberDto>>($"/api/v1/chat/chats/{chat.Id}/members", Ct))!.Select(m => m.UserId).ShouldBe([_bob.Id, _carol.Id], ignoreOrder: true);

        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{sales}", new GroupRequest("Sales EMEA", null), Ct)).EnsureSuccessStatusCode();
        (await Carol.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{chat.Id}", Ct))!.Name.ShouldBe("Sales EMEA");

        // name and people come from the group
        (await Bob.PutAsJsonAsync($"/api/v1/chat/chats/{chat.Id}/name", new RenameChatRequest("Mine"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Bob.PostAsJsonAsync($"/api/v1/chat/chats/{chat.Id}/members", new ChatMembersRequest([_setup.AdminUserId]), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Bob.DeleteAsync($"/api/v1/chat/chats/{chat.Id}/members/{_bob.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{sales}/members/remove", new IdListRequest([_carol.Id]), Ct)).EnsureSuccessStatusCode();
        (await Carol.GetAsync($"/api/v1/chat/chats/{chat.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Carol.PostAsJsonAsync($"/api/v1/chat/chats/{chat.Id}/messages", new PostChatMessageRequest("<p>still here?</p>"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Carol.GetFromJsonAsync<List<ChatConversationDto>>("/api/v1/chat/chats", Ct))!.ShouldBeEmpty();
        (await Carol.GetFromJsonAsync<UnreadCountDto>("/api/v1/chat/unread-count", Ct))!.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Members_of_a_group_are_in_the_chats_of_its_sub_groups_while_memberships_include_them()
    {
        var parent = await CreateGroupAsync("Germany", null, _bob.Id);
        var child = await CreateGroupAsync("Hamburg", parent, _carol.Id);
        var chat = await ReadAsync<ChatConversationDto>(await Carol.PostAsync($"/api/v1/chat/chats/group/{child}", null, Ct));

        (await Bob.GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups", Ct))!.Select(g => g.Name).ShouldBe(["Germany", "Hamburg"]);
        (await Carol.GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups", Ct))!.Select(g => g.Name).ShouldBe(["Hamburg"]);
        (await Bob.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{chat.Id}", Ct))!.MemberCount.ShouldBe(2);
        (await Carol.PostAsync($"/api/v1/chat/chats/group/{parent}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        TestSubgroupSwitch.Enabled = false;
        (await Bob.GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups", Ct))!.Select(g => g.Name).ShouldBe(["Germany"]);
        (await Bob.GetAsync($"/api/v1/chat/chats/{chat.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Carol.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{chat.Id}", Ct))!.MemberCount.ShouldBe(1);
    }

    [Fact]
    public async Task With_the_setting_people_find_only_those_who_share_a_group()
    {
        var dave = await app.CreateUserAsync(_setup, "dave@acme.test", ChatPermissions.Use);
        var parent = await CreateGroupAsync("Germany", null, dave.Id);
        await CreateGroupAsync("Hamburg", parent, _bob.Id);
        (await Admin.PutAsJsonAsync("/api/v1/settings/tenant", new SetSettingsRequest(new Dictionary<string, string?> { [ChatSettings.PeopleOfMyGroupsOnly] = "true" }), Ct))
            .EnsureSuccessStatusCode();

        // Dave works in Hamburg as well (sub-groups included): Bob finds him, Carol (no group) is nobody's
        (await Bob.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts", Ct))!.Select(c => c.UserId).ShouldBe([dave.Id]);
        (await Bob.PostAsync($"/api/v1/chat/chats/direct/{_carol.Id}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Bob.PostAsJsonAsync($"/api/v1/chat/conversations/{_carol.Id}", new SendChatMessageRequest("hi"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Carol.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts", Ct))!.ShouldBeEmpty();
        // the administrator reaches every group (Identity.Groups.ScopeAll)
        (await Admin.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts", Ct))!.Select(c => c.UserId).ShouldBe([_bob.Id, _carol.Id, dave.Id], ignoreOrder: true);

        TestSubgroupSwitch.Enabled = false;
        (await Bob.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts", Ct))!.ShouldBeEmpty();
    }

    [Fact]
    public async Task Group_chats_stay_within_their_tenant()
    {
        var sales = await CreateGroupAsync("Sales", null, _bob.Id);
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct));
        var stranger = app.As(_bob.Id, Guid.NewGuid());

        (await stranger.GetAsync("/api/v1/chat/groups", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await stranger.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await stranger.GetAsync($"/api/v1/chat/chats/{chat.Id}/members", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Thousands_of_people_are_found_a_page_at_a_time_and_a_big_group_chats_within_its_time_budget()
    {
        const int people = 20_000;
        const int inGroup = 5_000;
        var sales = await CreateGroupAsync("Sales", null, _bob.Id);
        await SeedPeopleAsync(people, inGroup, sales);

        var watch = Stopwatch.StartNew();
        var page = await Bob.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts", Ct);
        page!.Count.ShouldBe(50);
        var next = await Bob.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts?skip=50&take=50", Ct);
        next!.Select(c => c.UserId).Intersect(page.Select(c => c.UserId)).ShouldBeEmpty();
        var found = await Bob.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts?search=person%2012345", Ct);
        found!.ShouldHaveSingleItem().Name.ShouldBe("Person 12345");
        (await Bob.GetAsync("/api/v1/chat/contacts?take=1000", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10), "three searches among 20 000 people");

        watch.Restart();
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct));
        chat.MemberCount.ShouldBe(inGroup + 1);
        chat.Members.ShouldBeEmpty();
        await PostAsync(Bob, chat.Id, "<p>Hello everyone</p>");
        (await Bob.GetFromJsonAsync<List<ChatConversationDto>>("/api/v1/chat/chats", Ct))!.ShouldHaveSingleItem();
        var members = await Bob.GetFromJsonAsync<List<ChatMemberDto>>($"/api/v1/chat/chats/{chat.Id}/members?search=person%2000042", Ct);
        members!.ShouldHaveSingleItem();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15), "a chat of 5 001 people opened, written to (every member gets it live) and searched");
    }

    private async Task SeedPeopleAsync(int count, int inGroup, Guid groupId)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatTestDbContext>();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        for (var start = 0; start < count; start += 2_000)
        {
            for (var i = start; i < Math.Min(count, start + 2_000); i++)
            {
                var email = $"person{i:00000}@acme.test";
                var user = new User
                {
                    TenantId = _setup.TenantId, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(),
                    FirstName = "Person", LastName = i.ToString("00000", System.Globalization.CultureInfo.InvariantCulture), SecurityStamp = Guid.NewGuid().ToString("N"),
                };
                if (i < inGroup)
                {
                    user.Groups.Add(new UserGroupMember { GroupId = groupId, UserId = user.Id });
                }

                db.Add(user);
            }

            await db.SaveChangesAsync(Ct);
            db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task An_api_key_restricted_to_groups_is_in_the_chats_of_those_groups_only()
    {
        // a key works while its user may create keys
        var dave = await app.CreateUserAsync(_setup, "dave@acme.test", ChatPermissions.Use, ApiKeyPermissions.Create);
        var sales = await CreateGroupAsync("Sales", null, dave.Id);
        await CreateGroupAsync("Support", null, dave.Id);
        (await app.As(dave.Id, _setup.TenantId).GetFromJsonAsync<List<ChatGroupDto>>("/api/v1/chat/groups", Ct))!.Count.ShouldBe(2);
        var key = await KeyAsync(dave.Id, sales);

        await using var scope = app.App.Services.CreateAsyncScope();
        using var actor = CurrentUserScope.Begin(new KeyActor(dave.Id, _setup.TenantId, key, [ChatPermissions.Use]));
        var groups = await scope.ServiceProvider.GetRequiredService<Coworkee.Application.Messaging.IDispatcher>().SendAsync(new GetChatGroupsQuery(), Ct);

        groups.Value!.Select(g => g.GroupId).ShouldBe([sales]);
    }

    private async Task<Guid> KeyAsync(Guid userId, params Guid[] groups)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>();
        var key = new Coworkee.Identity.ApiKeys.ApiKey
        {
            TenantId = _setup.TenantId, UserId = userId, Name = "key", Prefix = "cwk_test", SecretHash = Guid.NewGuid().ToString("N"), Scopes = [ChatPermissions.Use],
            GroupIds = [.. groups],
        };
        db.Add(key);
        await db.SaveChangesAsync(Ct);
        return key.Id;
    }

    private sealed record KeyActor(Guid? UserId, Guid? TenantId, Guid? ApiKeyId, IReadOnlyCollection<string>? PermissionScopes) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles => [];
    }

    private async Task<Guid> CreateGroupAsync(string name, Guid? parentId, params Guid[] members)
    {
        var id = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null, parentId), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{id}/members/add", new IdListRequest(members), Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task PostAsync(HttpClient client, Guid chatId, string html) =>
        (await client.PostAsJsonAsync($"/api/v1/chat/chats/{chatId}/messages", new PostChatMessageRequest(html), Ct)).EnsureSuccessStatusCode();

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<T>(Ct))!;

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50, Ct);
        }

        condition().ShouldBeTrue();
    }
}
