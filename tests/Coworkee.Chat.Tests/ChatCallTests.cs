using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat.Tests;

/// <summary>Calls: the LiveKit token only for members with the permission while calls are on, the state of a call live for every member, its end in the chat.</summary>
public sealed class ChatCallTests(ChatApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private UserDto _bob = null!;
    private UserDto _carol = null!;
    private UserDto _dave = null!;
    private UserDto _erin = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _bob = await app.CreateUserAsync(_setup, "bob@acme.test", ChatPermissions.Calls, ChatPermissions.CreateGroups);
        _carol = await app.CreateUserAsync(_setup, "carol@acme.test", ChatPermissions.Calls);
        _dave = await app.CreateUserAsync(_setup, "dave@acme.test", ChatPermissions.Calls);
        _erin = await app.CreateUserAsync(_setup, "erin@acme.test", ChatPermissions.Use);
        FakeLiveKit.Rooms.Clear();
        FakeLiveKit.Removed.Clear();
        FakeLiveKit.Deleted.Clear();
        FakeLiveKit.Down = false;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient Bob => app.As(_bob.Id, _setup.TenantId);

    private HttpClient Carol => app.As(_carol.Id, _setup.TenantId);

    private HttpClient Dave => app.As(_dave.Id, _setup.TenantId);

    private HttpClient Erin => app.As(_erin.Id, _setup.TenantId);

    [Fact]
    public async Task The_token_admits_the_user_to_the_room_of_the_chat_signed_with_the_secret_which_never_leaves_the_server()
    {
        var chat = await DirectAsync(Bob, _carol.Id);

        var response = await Bob.PostAsJsonAsync($"/api/v1/chat/chats/{chat.Id}/call", new JoinChatCallRequest(Video: true), Ct);

        var raw = await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(Ct);
        raw.ShouldNotContain(FakeLiveKit.ApiSecret);
        var token = JsonSerializer.Deserialize<ChatCallTokenDto>(raw, JsonSerializerOptions.Web)!;
        (token.Url, token.Room).ShouldBe((FakeLiveKit.Url, $"chat-{chat.Id:N}"));
        (token.Call.ConversationId, token.Call.StartedBy, token.Call.Video, token.Call.Rings).ShouldBe((chat.Id, _bob.Id, true, true));
        token.Call.Participants.ShouldBe([_bob.Id]);

        var parts = token.Token.Split('.');
        parts.Length.ShouldBe(3);
        Json(parts[0]).GetProperty("alg").GetString().ShouldBe("HS256");
        var expected = Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(FakeLiveKit.ApiSecret), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}")));
        parts[2].ShouldBe(expected, "signed with the API secret");
        var claims = Json(parts[1]);
        claims.GetProperty("iss").GetString().ShouldBe(FakeLiveKit.ApiKey);
        claims.GetProperty("sub").GetString().ShouldBe(_bob.Id.ToString());
        claims.GetProperty("name").GetString().ShouldBe("bob@acme.test");
        (claims.GetProperty("exp").GetInt64() - DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ShouldBeInRange(250, 310, "short: leaving does not revoke a token");
        var video = claims.GetProperty("video");
        video.GetProperty("room").GetString().ShouldBe($"chat-{chat.Id:N}");
        video.GetProperty("roomJoin").GetBoolean().ShouldBeTrue();
        video.GetProperty("canPublish").GetBoolean().ShouldBeTrue();
        video.GetProperty("canSubscribe").GetBoolean().ShouldBeTrue();
        video.TryGetProperty("roomAdmin", out _).ShouldBeFalse("a browser never administers the room");
    }

    [Fact]
    public async Task Only_members_with_the_permission_get_a_token_and_only_while_calls_are_on()
    {
        var chat = await DirectAsync(Bob, _erin.Id);

        (await Dave.PostAsync($"/api/v1/chat/chats/{chat.Id}/call", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound, "not his chat: as for its messages");
        (await Erin.PostAsync($"/api/v1/chat/chats/{chat.Id}/call", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "no Chat.Calls");
        (await StatusAsync(Erin)).Available.ShouldBeFalse();
        (await StatusAsync(Bob)).Available.ShouldBeTrue();

        await CallsAsync(false);
        try
        {
            var refused = await Bob.PostAsync($"/api/v1/chat/chats/{chat.Id}/call", null, Ct);
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("chat.calls_off");
            (await StatusAsync(Bob)).Available.ShouldBeFalse();
        }
        finally
        {
            await CallsAsync(true);
        }

        (await Bob.PostAsync($"/api/v1/chat/chats/{chat.Id}/call", null, Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Every_member_follows_the_call_live_and_its_end_reports_the_duration_in_the_chat()
    {
        var chat = await DirectAsync(Bob, _carol.Id);
        var (connection, events) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var _ = connection;

        await JoinAsync(Bob, chat.Id);
        await WaitForAsync(() => Calls(events).Any(c => c.Participants.SequenceEqual([_bob.Id])));
        var running = (await ChatsAsync(Carol)).ShouldHaveSingleItem().Call.ShouldNotBeNull();
        (running.StartedBy, running.Rings, running.EndedAt).ShouldBe((_bob.Id, true, null));

        var joined = await JoinAsync(Carol, chat.Id);
        joined.Call.Id.ShouldBe(running.Id, "the running call, not a second one");
        joined.Call.Participants.ShouldBe([_bob.Id, _carol.Id]);
        await WaitForAsync(() => Calls(events).Any(c => c.Participants.Count == 2));

        // a direct call ends when one of the two hangs up, like a phone call
        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/leave", null, Ct)).EnsureSuccessStatusCode();

        await WaitForAsync(() => Calls(events).Last().EndedAt is not null);
        var message = (await MessagesAsync(Carol, chat.Id)).Last();
        (message.FromUserId, message.Call!.Missed, message.Call.Video).ShouldBe((_bob.Id, false, false));
        message.Text.ShouldStartWith("Call ended (0:");
        var listed = (await ChatsAsync(Carol)).ShouldHaveSingleItem();
        listed.Call.ShouldBeNull();
        listed.LastCall!.CallId.ShouldBe(running.Id);
        listed.Unread.ShouldBe(1);
        // leaving again is no error
        (await Bob.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/leave", null, Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task A_declined_direct_call_ends_as_missed_and_nobody_edits_or_deletes_its_message()
    {
        var chat = await DirectAsync(Bob, _carol.Id);
        var (connection, events) = await app.ConnectAsync(_bob.Id, _setup.TenantId);
        await using var _ = connection;
        await JoinAsync(Bob, chat.Id);

        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/decline", null, Ct)).EnsureSuccessStatusCode();

        await WaitForAsync(() => Calls(events).Any(c => c.EndedAt is not null && c.Declined.Contains(_carol.Id)));
        var message = (await MessagesAsync(Bob, chat.Id)).Last();
        (message.Text, message.Call!.Missed).ShouldBe(("Missed call", true));
        (await app.NotificationsAsync()).ShouldNotContain(n => n.Type == ChatNotificationTypes.MissedCall, "the one who declined knows");

        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{message.Id}", new EditChatMessageRequest("<p>forged</p>"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Bob.DeleteAsync($"/api/v1/chat/messages/{message.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task In_a_group_a_decline_leaves_the_call_ringing_for_the_others_and_an_unanswered_call_notifies_them()
    {
        var group = await ReadAsync<ChatConversationDto>(await app.As(_bob.Id, _setup.TenantId)
            .PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        await JoinAsync(Bob, group.Id);

        (await Carol.PostAsync($"/api/v1/chat/chats/{group.Id}/call/decline", null, Ct)).EnsureSuccessStatusCode();
        var call = (await ChatsAsync(Dave)).Single(c => c.Id == group.Id).Call.ShouldNotBeNull();
        call.Declined.ShouldBe([_carol.Id]);
        call.EndedAt.ShouldBeNull();

        (await Bob.PostAsync($"/api/v1/chat/chats/{group.Id}/call/leave", null, Ct)).EnsureSuccessStatusCode();

        (await MessagesAsync(Dave, group.Id)).Last().Call!.Missed.ShouldBeTrue();
        var missed = (await app.NotificationsAsync()).Where(n => n.Type == ChatNotificationTypes.MissedCall).ToList();
        missed.Select(n => n.UserId).ShouldBe([_dave.Id], "the rung who did not decline");
        missed[0].Link.ShouldBe($"/chat?c={group.Id}");
    }

    [Fact]
    public async Task The_sweep_takes_the_room_as_the_truth_and_ends_a_call_nobody_is_in()
    {
        var chat = await ReadAsync<ChatConversationDto>(await app.As(_bob.Id, _setup.TenantId)
            .PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        var room = $"chat-{chat.Id:N}";
        await JoinAsync(Bob, chat.Id);
        await JoinAsync(Carol, chat.Id);
        // Carol's window crashed: only Bob is in the room
        FakeLiveKit.Rooms[room] = [_bob.Id.ToString()];

        await SweepAsync();

        (await ChatsAsync(Bob)).Single().Call!.Participants.ShouldBe([_bob.Id]);
        var admin = Json(FakeLiveKit.Tokens.Last().Split('.')[1]).GetProperty("video");
        (admin.GetProperty("room").GetString(), admin.GetProperty("roomAdmin").GetBoolean()).ShouldBe((room, true));

        // LiveKit out of reach changes nothing
        FakeLiveKit.Rooms.Clear();
        FakeLiveKit.Down = true;
        await SweepAsync();
        (await ChatsAsync(Bob)).Single().Call.ShouldNotBeNull();

        // the room is gone (LiveKit closed it after the last left)
        FakeLiveKit.Down = false;
        await SweepAsync();

        (await ChatsAsync(Bob)).Single().Call.ShouldBeNull();
        var message = (await MessagesAsync(Bob, chat.Id)).Last();
        (message.FromUserId, message.Call!.Missed).ShouldBe((_bob.Id, false), "Carol had answered");
    }

    [Fact]
    public async Task A_direct_call_whose_other_side_crashed_ends_at_the_sweep()
    {
        var chat = await DirectAsync(Bob, _carol.Id);
        await JoinAsync(Bob, chat.Id);
        await JoinAsync(Carol, chat.Id);
        FakeLiveKit.Rooms[$"chat-{chat.Id:N}"] = [_bob.Id.ToString()];

        await SweepAsync();

        (await ChatsAsync(Bob)).Single().Call.ShouldBeNull("alone in a direct call is no call");
        (await MessagesAsync(Bob, chat.Id)).Last().Text.ShouldStartWith("Call ended (0:");
    }

    [Fact]
    public async Task Who_leaves_or_declines_is_disconnected_from_the_room_and_the_end_closes_it()
    {
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        var room = $"chat-{chat.Id:N}";
        await JoinAsync(Bob, chat.Id);
        await JoinAsync(Carol, chat.Id);
        FakeLiveKit.Rooms[room] = [_bob.Id.ToString(), _carol.Id.ToString()];

        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/leave", null, Ct)).EnsureSuccessStatusCode();
        (await Dave.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/decline", null, Ct)).EnsureSuccessStatusCode();

        FakeLiveKit.Removed.ShouldBe([$"{room}/{_carol.Id}", $"{room}/{_dave.Id}"]); // a token stays valid until it expires: LiveKit must let them go
        FakeLiveKit.Rooms[room].ShouldBe([_bob.Id.ToString()]);

        (await Bob.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/leave", null, Ct)).EnsureSuccessStatusCode();
        FakeLiveKit.Deleted.ShouldBe([room]);
    }

    [Fact]
    public async Task A_member_removed_from_the_chat_leaves_its_call_and_the_room()
    {
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        var room = $"chat-{chat.Id:N}";
        await JoinAsync(Bob, chat.Id);
        await JoinAsync(Carol, chat.Id);
        await JoinAsync(Dave, chat.Id);
        FakeLiveKit.Rooms[room] = [_bob.Id.ToString(), _carol.Id.ToString(), _dave.Id.ToString()];

        (await Bob.DeleteAsync($"/api/v1/chat/chats/{chat.Id}/members/{_carol.Id}", Ct)).EnsureSuccessStatusCode();

        (await ChatsAsync(Bob)).Single().Call!.Participants.ShouldBe([_bob.Id, _dave.Id]);
        FakeLiveKit.Removed.ShouldContain($"{room}/{_carol.Id}");
        FakeLiveKit.Rooms[room].ShouldNotContain(_carol.Id.ToString());
    }

    [Fact]
    public async Task Who_leaves_the_group_leaves_the_call_in_its_chat_at_once()
    {
        var sales = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Sales", null), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{sales}/members/add", new IdListRequest([_bob.Id, _carol.Id, _dave.Id]), Ct)).EnsureSuccessStatusCode();
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct));
        var room = $"chat-{chat.Id:N}";
        await JoinAsync(Bob, chat.Id);
        await JoinAsync(Carol, chat.Id);
        await JoinAsync(Dave, chat.Id);
        FakeLiveKit.Rooms[room] = [_bob.Id.ToString(), _carol.Id.ToString(), _dave.Id.ToString()];

        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{sales}/members/remove", new IdListRequest([_carol.Id]), Ct)).EnsureSuccessStatusCode();

        (await Bob.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{chat.Id}", Ct))!.Call!.Participants.ShouldBe([_bob.Id, _dave.Id]);
        FakeLiveKit.Removed.ShouldBe([$"{room}/{_carol.Id}"]);
    }

    [Fact]
    public async Task The_sweep_disconnects_who_is_in_the_room_without_being_in_the_call_instead_of_taking_him_back()
    {
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        var room = $"chat-{chat.Id:N}";
        await JoinAsync(Bob, chat.Id);
        await JoinAsync(Carol, chat.Id);
        (await Carol.PostAsync($"/api/v1/chat/chats/{chat.Id}/call/leave", null, Ct)).EnsureSuccessStatusCode();
        FakeLiveKit.Removed.Clear();
        // Carol's renewed token got her back in, and a stranger made a token of his own somewhere
        FakeLiveKit.Rooms[room] = [_bob.Id.ToString(), _carol.Id.ToString(), "stranger"];

        await SweepAsync();

        (await ChatsAsync(Bob)).Single().Call!.Participants.ShouldBe([_bob.Id], "a reload rejoins through the join command, the room alone admits nobody");
        FakeLiveKit.Removed.Order().ShouldBe(new[] { $"{room}/{_carol.Id}", $"{room}/stranger" }.Order());
        FakeLiveKit.Rooms[room].ShouldBe([_bob.Id.ToString()]);

        // a reload: the join command takes her in again
        await JoinAsync(Carol, chat.Id);
        FakeLiveKit.Rooms[room] = [_bob.Id.ToString(), _carol.Id.ToString()];
        await SweepAsync();
        (await ChatsAsync(Bob)).Single().Call!.Participants.ShouldBe([_bob.Id, _carol.Id]);
    }

    [Fact]
    public async Task A_ringing_call_schedules_its_ring_timeout_and_ends_as_missed_when_nobody_answered()
    {
        var chat = await DirectAsync(Bob, _carol.Id);
        var (connection, events) = await app.ConnectAsync(_bob.Id, _setup.TenantId);
        await using var _ = connection;
        ScheduledJobs.Scheduled.Clear();

        var token = await JoinAsync(Bob, chat.Id);

        var scheduled = ScheduledJobs.Scheduled.ShouldHaveSingleItem();
        (scheduled.Job, scheduled.Args, scheduled.Delay).ShouldBe((typeof(ChatCallRingTimeout), new ChatCallRingTimeoutArgs(token.Call.Id, chat.Id), TimeSpan.FromSeconds(45)));
        await RingTimeoutAsync(scheduled.Args!, TimeSpan.FromHours(1));
        (await ChatsAsync(Bob)).Single().Call.ShouldNotBeNull("still within the ring timeout");

        // the job runs as the caller, also when his window is closed
        await RingTimeoutAsync(scheduled.Args!, TimeSpan.Zero);

        await WaitForAsync(() => Calls(events).Any(c => c.EndedAt is not null));
        var ended = Calls(events).Last();
        (ended.Answered, ended.Declined.Count).ShouldBe((false, 0), "the caller shows: Carol is not answering");
        (await MessagesAsync(Carol, chat.Id)).Last().Text.ShouldBe("Missed call");
        (await app.NotificationsAsync()).Where(n => n.Type == ChatNotificationTypes.MissedCall).Select(n => n.UserId).ShouldBe([_carol.Id]);
        FakeLiveKit.Deleted.ShouldBe([$"chat-{chat.Id:N}"]);
    }

    [Fact]
    public async Task The_ring_timeout_leaves_an_answered_call_and_a_group_call_nobody_answered_ends_for_all()
    {
        var chat = await DirectAsync(Bob, _carol.Id);
        var call = (await JoinAsync(Bob, chat.Id)).Call;
        await JoinAsync(Carol, chat.Id);
        await RingTimeoutAsync(new ChatCallRingTimeoutArgs(call.Id, chat.Id), TimeSpan.Zero);
        (await ChatsAsync(Bob)).Single(c => c.Id == chat.Id).Call!.Answered.ShouldBeTrue();

        var group = await ReadAsync<ChatConversationDto>(await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        var groupCall = (await JoinAsync(Bob, group.Id)).Call;
        (await Carol.PostAsync($"/api/v1/chat/chats/{group.Id}/call/decline", null, Ct)).EnsureSuccessStatusCode();

        await RingTimeoutAsync(new ChatCallRingTimeoutArgs(groupCall.Id, group.Id), TimeSpan.Zero);

        (await ChatsAsync(Dave)).Single(c => c.Id == group.Id).Call.ShouldBeNull();
        (await MessagesAsync(Dave, group.Id)).Last().Call!.Missed.ShouldBeTrue();
        (await app.NotificationsAsync()).Where(n => n.Type == ChatNotificationTypes.MissedCall).Select(n => n.UserId).ShouldBe([_dave.Id], "Carol declined");
    }

    [Fact]
    public async Task A_direct_call_to_someone_who_does_not_want_to_be_disturbed_does_not_ring_and_ends_at_once()
    {
        var chat = await DirectAsync(Bob, _carol.Id);
        (await Carol.PutAsJsonAsync("/api/v1/realtime/status", new SetUserStatusRequest(UserStatusKeys.Busy, "Focus time"), Ct)).EnsureSuccessStatusCode();
        var (connection, events) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var _ = connection;
        ScheduledJobs.Scheduled.Clear();

        var token = await JoinAsync(Bob, chat.Id);

        token.Token.ShouldBeEmpty("nothing to connect to");
        token.Call.EndedAt.ShouldNotBeNull();
        token.Call.Busy.ShouldBe([_carol.Id], "the caller shows: Carol is busy");
        ScheduledJobs.Scheduled.ShouldBeEmpty();
        Calls(events).ShouldAllBe(c => c.EndedAt != null, "it never rang for her");
        (await MessagesAsync(Bob, chat.Id)).Last().Text.ShouldBe("Missed call");
        (await app.NotificationsAsync()).Where(n => n.Type == ChatNotificationTypes.MissedCall).Select(n => n.UserId).ShouldBe([_carol.Id], "listed for her, delivered silently");

        // the status ended: it rings again
        (await Carol.PutAsJsonAsync("/api/v1/realtime/status", new SetUserStatusRequest(null), Ct)).EnsureSuccessStatusCode();
        var again = await JoinAsync(Bob, chat.Id);
        (again.Token.Length > 0, again.Call.EndedAt).ShouldBe((true, null));
        again.Call.Busy.ShouldBeEmpty();
    }

    [Fact]
    public async Task In_a_group_the_call_rings_for_everyone_but_those_who_do_not_want_to_be_disturbed()
    {
        var group = await ReadAsync<ChatConversationDto>(await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        (await Dave.PutAsJsonAsync("/api/v1/realtime/status", new SetUserStatusRequest(UserStatusKeys.Busy, Until: DateTimeOffset.UtcNow.AddHours(1)), Ct)).EnsureSuccessStatusCode();

        var token = await JoinAsync(Bob, group.Id);

        token.Call.EndedAt.ShouldBeNull();
        token.Call.Busy.ShouldBe([_dave.Id]);
        // he may still join; then he is in the call, not busy
        var joined = await JoinAsync(Dave, group.Id);
        joined.Call.Participants.ShouldBe([_bob.Id, _dave.Id]);
        joined.Call.Busy.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_call_the_sweep_ends_unanswered_stores_the_missed_call_notices()
    {
        var group = await ReadAsync<ChatConversationDto>(await Bob.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest("Team", [_carol.Id, _dave.Id]), Ct));
        await JoinAsync(Bob, group.Id);
        // Bob's window crashed before anyone answered: his room is empty

        await SweepAsync();

        (await MessagesAsync(Carol, group.Id)).Last().Call!.Missed.ShouldBeTrue();
        (await app.NotificationsAsync()).Where(n => n.Type == ChatNotificationTypes.MissedCall).Select(n => n.UserId).Order().ShouldBe(new[] { _carol.Id, _dave.Id }.Order());
    }

    // the ring timeout job as the scheduler runs it: as the caller, here with the given timeout
    private async Task RingTimeoutAsync(object args, TimeSpan timeout)
    {
        using var actor = Coworkee.Core.Security.CurrentUserScope.Begin(new Coworkee.Core.Security.ImpersonatedUser(_bob.Id, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ChatOptions>>().Value;
        var calls = ActivatorUtilities.CreateInstance<ChatCalls>(scope.ServiceProvider,
            Microsoft.Extensions.Options.Options.Create(new ChatOptions { Calls = new ChatCallOptions { Url = options.Calls.Url, ApiKey = options.Calls.ApiKey, ApiSecret = options.Calls.ApiSecret, RingTimeout = timeout } }));
        await ActivatorUtilities.CreateInstance<ChatCallRingTimeout>(scope.ServiceProvider, calls).ExecuteAsync((ChatCallRingTimeoutArgs)args, Ct);
    }

    private async Task SweepAsync()
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<ChatCallSweep>(scope.ServiceProvider).ExecuteAsync(Ct);
    }

    private async Task CallsAsync(bool on) =>
        (await Admin.PutAsJsonAsync("/api/v1/settings/tenant", new SetSettingsRequest(new Dictionary<string, string?> { [ChatSettings.CallsEnabled] = on ? "true" : "false" }), Ct))
            .EnsureSuccessStatusCode();

    private static async Task<ChatCallTokenDto> JoinAsync(HttpClient client, Guid chatId) =>
        await ReadAsync<ChatCallTokenDto>(await client.PostAsJsonAsync($"/api/v1/chat/chats/{chatId}/call", new JoinChatCallRequest(), Ct));

    private static async Task<ChatCallStatusDto> StatusAsync(HttpClient client) => (await client.GetFromJsonAsync<ChatCallStatusDto>("/api/v1/chat/calls/status", Ct))!;

    private static async Task<ChatConversationDto> DirectAsync(HttpClient client, Guid userId) =>
        await ReadAsync<ChatConversationDto>(await client.PostAsync($"/api/v1/chat/chats/direct/{userId}", null, Ct));

    private static async Task<List<ChatConversationDto>> ChatsAsync(HttpClient client) => (await client.GetFromJsonAsync<List<ChatConversationDto>>("/api/v1/chat/chats", Ct))!;

    private static async Task<List<ChatMessageDto>> MessagesAsync(HttpClient client, Guid chatId) =>
        (await client.GetFromJsonAsync<List<ChatMessageDto>>($"/api/v1/chat/chats/{chatId}/messages", Ct))!;

    private static List<ChatCallDto> Calls(IEnumerable<RealtimeEnvelope> events) =>
        [.. events.Where(e => e.Type == ChatEvents.Call).Select(e => e.Payload.Deserialize<ChatCallDto>(JsonSerializerOptions.Web)!)];

    private static JsonElement Json(string base64Url)
    {
        var padded = base64Url.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        return JsonDocument.Parse(Convert.FromBase64String(padded)).RootElement;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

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
