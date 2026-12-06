using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat.Tests;

/// <summary>The people search of <c>@</c> mentions: the people <i>Chat with…</i> finds, best matches first, a few at a time, among many.</summary>
public sealed class ChatPeopleTests(ChatApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private UserDto _bob = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _bob = await CreateAsync("bob@acme.test", "Bob", "Builder");
    }

    public ValueTask DisposeAsync()
    {
        TestSubgroupSwitch.Enabled = true;
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient Bob => app.As(_bob.Id, _setup.TenantId);

    [Fact]
    public async Task Names_starting_with_the_word_come_before_recent_chat_partners_who_merely_contain_it()
    {
        // Bob chats with "Joanna" and three people whose email contains "ann"; Anna has no chat with him yet
        var anna = await CreateAsync("a.smith@acme.test", "Anna", "Smith");
        var joanna = await CreateAsync("jo@acme.test", "Joanna", "Miller");
        foreach (var partner in new[] { joanna, await CreateAsync("hannes@acme.test", "Hannes", "Berg"), await CreateAsync("ann.t@acme.test", "Tom", "Ritter") })
        {
            var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/direct/{partner.Id}", null, Ct));
            (await Bob.PostAsJsonAsync($"/api/v1/chat/chats/{chat.Id}/messages", new PostChatMessageRequest("<p>hi</p>"), Ct)).EnsureSuccessStatusCode();
        }

        var found = await PeopleAsync(Bob, "ann", 8);

        found.Select(p => p.Name).ShouldBe(["Anna Smith", "Hannes Berg", "Joanna Miller", "Tom Ritter"]);
        (await PeopleAsync(Bob, "ann", 1)).ShouldHaveSingleItem().UserId.ShouldBe(anna.Id);
        // every word counts, so first and last name narrow down together
        (await PeopleAsync(Bob, "jo mil", 8)).ShouldHaveSingleItem().UserId.ShouldBe(joanna.Id);
        // without a word those with a direct chat come first, as in Chat with…
        (await PeopleAsync(Bob, null, 8)).Take(3).Select(p => p.UserId).ShouldNotContain(anna.Id);
        (await PeopleAsync(Bob, "bob", 8)).ShouldBeEmpty("nobody mentions himself");
    }

    [Fact]
    public async Task Mentions_find_exactly_the_people_chat_with_finds()
    {
        var dave = await CreateAsync("dave@acme.test", "Dave", "Dent");
        var carol = await CreateAsync("carol@acme.test", "Carol", "Dent");
        var parent = await CreateGroupAsync("Germany", null, dave.Id);
        await CreateGroupAsync("Hamburg", parent, _bob.Id);
        (await Admin.PutAsJsonAsync("/api/v1/settings/tenant", new SetSettingsRequest(new Dictionary<string, string?> { [ChatSettings.PeopleOfMyGroupsOnly] = "true" }), Ct))
            .EnsureSuccessStatusCode();

        foreach (var subgroups in new[] { true, false })
        {
            TestSubgroupSwitch.Enabled = subgroups;
            var contacts = (await Bob.GetFromJsonAsync<List<ChatContactDto>>("/api/v1/chat/contacts?search=dent", Ct))!.Select(c => c.UserId);
            (await PeopleAsync(Bob, "dent", 8)).Select(c => c.UserId).ShouldBe(contacts, ignoreOrder: true);
        }

        TestSubgroupSwitch.Enabled = true;
        (await PeopleAsync(Bob, "dent", 8)).ShouldHaveSingleItem().UserId.ShouldBe(dave.Id, "Carol shares no group with Bob");
        (await PeopleAsync(Admin, "dent", 8)).Select(p => p.UserId).ShouldBe([carol.Id, dave.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task The_search_needs_the_chat_permission_stays_in_the_tenant_and_takes_a_few()
    {
        var nobody = await app.CreateUserAsync(_setup, "nobody@acme.test");

        (await app.As(nobody.Id, _setup.TenantId).GetAsync("/api/v1/chat/people?search=bob", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.As(_bob.Id, Guid.NewGuid()).GetAsync("/api/v1/chat/people?search=ada", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Bob.GetAsync("/api/v1/chat/people?search=a&take=51", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Bob.GetAsync("/api/v1/chat/people?search=a&take=0", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Among_ten_thousand_people_a_mention_finds_the_one_meant_quickly()
    {
        await SeedPeopleAsync(10_000);

        var watch = Stopwatch.StartNew();
        (await PeopleAsync(Bob, "person", 8)).Count.ShouldBe(8);
        (await PeopleAsync(Bob, "person 04711", 8)).ShouldHaveSingleItem().Name.ShouldBe("Person 04711");
        (await PeopleAsync(Bob, "047", 8)).Select(p => p.Name).ShouldAllBe(n => n.StartsWith("Person 047", StringComparison.Ordinal));
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5), "three mention searches among 10 000 people");
    }

    private async Task SeedPeopleAsync(int count)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatTestDbContext>();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        for (var i = 0; i < count; i++)
        {
            var email = $"person{i:00000}@acme.test";
            db.Add(new User
            {
                TenantId = _setup.TenantId, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(),
                FirstName = "Person", LastName = i.ToString("00000", System.Globalization.CultureInfo.InvariantCulture), SecurityStamp = Guid.NewGuid().ToString("N"),
            });
        }

        await db.SaveChangesAsync(Ct);
    }

    private async Task<UserDto> CreateAsync(string email, string firstName, string lastName)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", firstName, lastName), Ct);
        var user = await ReadAsync<UserDto>(response);
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Chat {email}", null), Ct));
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest([ChatPermissions.Use]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return user;
    }

    private async Task<Guid> CreateGroupAsync(string name, Guid? parentId, params Guid[] members)
    {
        var id = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null, parentId), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{id}/members/add", new IdListRequest(members), Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<List<ChatContactDto>> PeopleAsync(HttpClient client, string? search, int take) =>
        (await client.GetFromJsonAsync<List<ChatContactDto>>($"/api/v1/chat/people?take={take}{(search is null ? null : "&search=" + Uri.EscapeDataString(search))}", Ct))!;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<T>(Ct))!;
}
