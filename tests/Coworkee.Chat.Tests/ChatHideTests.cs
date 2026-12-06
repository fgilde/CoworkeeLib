using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Notifications;
using Coworkee.Contracts.Realtime;

namespace Coworkee.Chat.Tests;

/// <summary>Taking a chat off the own list: until when it stays away, what brings it back, and the other tabs of the user follow.</summary>
public sealed class ChatHideTests(ChatApp app) : IAsyncLifetime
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

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient Bob => app.As(_bob.Id, _setup.TenantId);

    private HttpClient Carol => app.As(_carol.Id, _setup.TenantId);

    [Fact]
    public async Task A_hidden_direct_chat_comes_back_with_the_next_message()
    {
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/direct/{_carol.Id}", null, Ct));
        await PostAsync(Bob, chat.Id, "<p>Lunch?</p>");
        var (connection, events) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var _ = connection;

        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).EnsureSuccessStatusCode();

        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Hidden && Payload<ChatHiddenDto>(e).ConversationId == chat.Id));
        (await ChatsAsync(Carol)).ShouldBeEmpty();
        (await UnreadAsync(Carol)).ShouldBe(0, "hiding marks the chat read");
        // still readable by link
        (await Carol.GetAsync($"/api/v1/chat/chats/{chat.Id}/messages", Ct)).EnsureSuccessStatusCode();
        (await ChatsAsync(Bob)).ShouldHaveSingleItem("Bob still has it");

        await PostAsync(Bob, chat.Id, "<p>Still hungry?</p>");

        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Message));
        var back = (await ChatsAsync(Carol)).ShouldHaveSingleItem();
        (back.Id, back.Unread, back.LastMessage).ShouldBe((chat.Id, 1, "Still hungry?"));
        (await UnreadAsync(Carol)).ShouldBe(1);
    }

    [Fact]
    public async Task A_hidden_chat_of_a_group_stays_away_until_someone_mentions_the_user_or_he_opens_it()
    {
        var sales = await CreateGroupAsync("Sales", _bob.Id, _carol.Id);
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct));
        var (connection, events) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var _ = connection;
        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).EnsureSuccessStatusCode();
        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Hidden));

        await PostAsync(Bob, chat.Id, "<p>Numbers are in</p>");
        await PostAsync(Bob, chat.Id, $"<p>{ChatMentions.Person(_setup.AdminUserId, "Ada")} not you, Carol</p>");

        (await ChatsAsync(Carol)).ShouldBeEmpty();
        (await UnreadAsync(Carol)).ShouldBe(0);
        await Task.Delay(300, Ct);
        events.ShouldNotContain(e => e.Type == ChatEvents.Message, "a hidden chat reaches nobody live");

        await PostAsync(Bob, chat.Id, $"<p>{ChatMentions.Person(_carol.Id, "Carol")} please check</p>");

        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Message));
        var back = (await ChatsAsync(Carol)).ShouldHaveSingleItem();
        (back.Id, back.Unread).ShouldBe((chat.Id, 3), "what was said while it was hidden counts as unread once it is back");

        // opening it from the group picker brings it back too, also in the other tabs
        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).EnsureSuccessStatusCode();
        (await ChatsAsync(Carol)).ShouldBeEmpty();
        events.Clear();
        (await ReadAsync<ChatConversationDto>(await Carol.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct))).Id.ShouldBe(chat.Id);
        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Conversation && Payload<ChatConversationDto>(e).Id == chat.Id));
        (await ChatsAsync(Carol)).ShouldHaveSingleItem().Id.ShouldBe(chat.Id);
    }

    [Fact]
    public async Task Writing_in_a_hidden_chat_or_opening_it_again_brings_it_back()
    {
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/direct/{_carol.Id}", null, Ct));
        (await Bob.PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).EnsureSuccessStatusCode();
        await PostAsync(Bob, chat.Id, "<p>Me again</p>");
        (await ChatsAsync(Bob)).ShouldHaveSingleItem().Id.ShouldBe(chat.Id);

        (await Bob.PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).EnsureSuccessStatusCode();
        (await Bob.PostAsync($"/api/v1/chat/chats/direct/{_carol.Id}", null, Ct)).EnsureSuccessStatusCode();
        (await ChatsAsync(Bob)).ShouldHaveSingleItem().Id.ShouldBe(chat.Id);
    }

    [Fact]
    public async Task A_free_group_chat_is_left_not_hidden_and_the_last_one_leaving_hears_of_it_in_his_tabs()
    {
        var group = await ReadAsync<ChatConversationDto>(await Admin.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Lunch", [_bob.Id]), Ct));
        (await Bob.PostAsync($"/api/v1/chat/chats/{group.Id}/hide", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await Bob.DeleteAsync($"/api/v1/chat/chats/{group.Id}/members/{_bob.Id}", Ct)).EnsureSuccessStatusCode();
        var (connection, events) = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await using var _ = connection;
        (await Admin.DeleteAsync($"/api/v1/chat/chats/{group.Id}/members/{_setup.AdminUserId}", Ct)).EnsureSuccessStatusCode();

        await WaitForAsync(() => events.Any(e => e.Type == ChatEvents.Conversation && Payload<ChatConversationDto>(e).Members.Count == 0));
        (await ChatsAsync(Admin)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Hiding_needs_the_chat_permission_and_a_chat_of_ones_own_in_ones_own_tenant()
    {
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/direct/{_carol.Id}", null, Ct));
        var nobody = await app.CreateUserAsync(_setup, "nobody@acme.test");

        (await app.As(nobody.Id, _setup.TenantId).PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Admin.PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await app.As(_bob.Id, Guid.NewGuid()).PostAsync($"/api/v1/chat/chats/{chat.Id}/hide", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ChatsAsync(Bob)).ShouldHaveSingleItem();
    }

    private async Task<Guid> CreateGroupAsync(string name, params Guid[] members)
    {
        var id = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{id}/members/add", new IdListRequest(members), Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<List<ChatConversationDto>> ChatsAsync(HttpClient client) => (await client.GetFromJsonAsync<List<ChatConversationDto>>("/api/v1/chat/chats", Ct))!;

    private static async Task<int> UnreadAsync(HttpClient client) => (await client.GetFromJsonAsync<UnreadCountDto>("/api/v1/chat/unread-count", Ct))!.Count;

    private static T Payload<T>(RealtimeEnvelope envelope) => envelope.Payload.Deserialize<T>(JsonSerializerOptions.Web)!;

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
