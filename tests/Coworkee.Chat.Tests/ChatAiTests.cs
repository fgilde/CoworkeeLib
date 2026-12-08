using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Coworkee.Application;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat.Tests;

public sealed class ChatAiTests(ChatApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private UserDto _bob = null!;
    private UserDto _carol = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _bob = await app.CreateUserAsync(_setup, "bob@acme.test", ChatPermissions.Use);
        _carol = await app.CreateUserAsync(_setup, "carol@acme.test", ChatPermissions.Use);
        FakeAiResponder.Reset();
        ChatAiAnswers.WritingEvery = TimeSpan.Zero;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private HttpClient Bob => app.As(_bob.Id, _setup.TenantId);

    private HttpClient Carol => app.As(_carol.Id, _setup.TenantId);

    [Fact]
    public async Task A_mention_of_the_assistant_gets_its_answer_in_the_chat_for_every_member_live()
    {
        var group = await CreateGroupAsync("Team", _bob.Id, _carol.Id);
        var (connection, carolEvents) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var hub = connection;
        await PostAsync(Admin, group.Id, "<p>The March numbers are in.</p>");
        FakeAiResponder.Answer = "There are **12** orders.";

        var question = await PostAsync(Bob, group.Id, $"<p>{ChatAiMentions.Ai()} how many orders?</p>");

        question.Text.ShouldBe("@AI how many orders?");
        question.Html!.ShouldContain("""<span class="cw-mention cw-ai">@AI</span>""");
        var answer = await AnswerAsync(Carol, group.Id);
        answer.ReplyTo!.Id.ShouldBe(question.Id);
        answer.Html.ShouldBe("<p>There are <strong>12</strong> orders.</p>");
        answer.Text.ShouldBe("There are 12 orders.");
        answer.Source.ShouldBeNull();

        // it ran as the one who mentioned it, over the chat so far, the mention last
        FakeAiResponder.AskedBy.ShouldBe(_bob.Id);
        FakeAiResponder.History!.Select(t => (t.Author, t.Text, t.FromAssistant)).ShouldBe([("Ada Admin", "The March numbers are in.", false), ("bob@acme.test", "@AI how many orders?", false)]);

        var states = await StatesAsync(carolEvents, question.Id);
        states[0].ShouldBe(new ChatAiStateDto(group.Id, question.Id, _bob.Id, string.Empty, false));
        states.ShouldContain(s => !s.Done && s.Text == "There ");
        states[^1].Done.ShouldBeTrue();
        carolEvents.ShouldContain(e => e.Type == ChatEvents.Message && e.Payload.Deserialize<ChatMessageDto>(JsonSerializerOptions.Web)!.FromUserId == ChatAi.UserId);
        (await Carol.GetFromJsonAsync<List<ChatConversationDto>>("/api/v1/chat/chats", Ct))!.Single().LastMessage.ShouldBe("There are 12 orders.");

        // nobody edits the assistant's words; the next question reads its earlier answer as its own
        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{answer.Id}", new EditChatMessageRequest("<p>forged</p>"), Ct)).IsSuccessStatusCode.ShouldBeFalse();
        await PostAsync(Carol, group.Id, $"<p>{ChatAiMentions.Ai()} and in April?</p>");
        await WaitAsync(() => FakeAiResponder.Calls == 2);
        FakeAiResponder.History!.ShouldContain(t => t.FromAssistant && t.Text == "There are 12 orders.");
        FakeAiResponder.AskedBy.ShouldBe(_carol.Id);
    }

    [Fact]
    public async Task Only_members_hear_the_assistant_and_a_message_without_its_mention_never_asks_it()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        var (connection, carolEvents) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var hub = connection;
        // @AI in code, a link or an address is no question to it
        await PostAsync(Admin, chat.Id, "<p>AI, are you there? <code>@AI</code> <a href=\"/x\">@AI</a> mail@AI.test</p>");
        var question = await PostAsync(Admin, chat.Id, $"<p>{ChatAiMentions.Ai()} hello</p>");

        await AnswerAsync(Bob, chat.Id);

        FakeAiResponder.Calls.ShouldBe(1);
        (await Carol.PostAsJsonAsync($"/api/v1/chat/chats/{chat.Id}/messages", new PostChatMessageRequest($"<p>{ChatAiMentions.Ai()} hi</p>"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await Task.Delay(300, Ct);
        carolEvents.ShouldNotContain(e => e.Type == ChatEvents.Ai || e.Type == ChatEvents.Message);
        FakeAiResponder.Calls.ShouldBe(1);
        (await Bob.GetFromJsonAsync<List<ChatMessageDto>>($"/api/v1/chat/chats/{chat.Id}/messages", Ct))!.Last().ReplyTo!.Id.ShouldBe(question.Id);
    }

    [Fact]
    public async Task AI_typed_without_taking_it_from_the_list_asks_the_assistant_where_the_writer_may_ask_it()
    {
        var group = await CreateGroupAsync("Team", _bob.Id, _carol.Id);

        var question = await PostAsync(Bob, group.Id, "<p>@ai how many orders, <strong>@AI</strong>?</p>");

        question.Html!.ShouldContain("""<span class="cw-mention cw-ai">@AI</span> how many orders, <strong><span class="cw-mention cw-ai">@AI</span></strong>?""");
        question.Text.ShouldBe("@AI how many orders, @AI?");
        (await AnswerAsync(Carol, group.Id)).ReplyTo!.Id.ShouldBe(question.Id);
        FakeAiResponder.Calls.ShouldBe(1);
        FakeAiResponder.AskedBy.ShouldBe(_bob.Id);

        // without the assistant it stays text
        FakeAiResponder.Available = false;
        var plain = await PostAsync(Carol, group.Id, "<p>@AI hello</p>");
        plain.Html.ShouldBe("<p>@AI hello</p>");
        await Task.Delay(300, Ct);
        FakeAiResponder.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task The_files_of_the_mentioning_message_go_to_the_assistant()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        var file = await UploadAsync(Admin, chat.Id, "plan.txt", "text/plain", "the plan");

        await PostAsync(Admin, chat.Id, $"<p>{ChatAiMentions.Ai()} summarise this</p>", [file.Id]);
        await AnswerAsync(Admin, chat.Id);

        var sent = FakeAiResponder.History![^1].Files.ShouldHaveSingleItem();
        (sent.Name, sent.ContentType, Encoding.UTF8.GetString(sent.Content.Span)).ShouldBe(("plan.txt", "text/plain", "the plan"));
    }

    [Fact]
    public async Task When_the_assistant_cannot_answer_the_chat_says_why()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        FakeAiResponder.Error = "You may not use the assistant.";

        await PostAsync(Bob, chat.Id, $"<p>{ChatAiMentions.Ai()} hi</p>");
        var answer = await AnswerAsync(Admin, chat.Id);

        answer.Text.ShouldBe(ChatAi.FailurePrefix + "The assistant could not answer. You may not use the assistant.");
        answer.Html.ShouldStartWith("<p>" + ChatAi.FailurePrefix);
    }

    [Fact]
    public async Task Raw_html_and_mentions_in_an_answer_stay_text()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        FakeAiResponder.Answer = $"<script>alert(1)</script> {ChatMentions.Person(_carol.Id, "Carol")} [site](javascript:alert(1))";

        await PostAsync(Bob, chat.Id, $"<p>{ChatAiMentions.Ai()} hi</p>");
        var answer = await AnswerAsync(Admin, chat.Id);

        var html = answer.Html.ShouldNotBeNull();
        html.ShouldNotContain("<script");
        html.ShouldNotContain("cw-mention");
        html.ShouldNotContain("javascript:");
    }

    [Fact]
    public async Task The_one_who_asked_and_the_owners_of_the_chat_delete_an_answer_live_for_everyone()
    {
        var group = await CreateGroupAsync("Team", _bob.Id, _carol.Id);
        var (connection, carolEvents) = await app.ConnectAsync(_carol.Id, _setup.TenantId);
        await using var hub = connection;
        await PostAsync(Bob, group.Id, $"<p>{ChatAiMentions.Ai()} first</p>");
        var first = await AnswerAsync(Carol, group.Id);
        await PostAsync(Carol, group.Id, $"<p>{ChatAiMentions.Ai()} second</p>");
        await WaitAsync(async () => (await MessagesAsync(Carol, group.Id)).Count(m => m.FromUserId == ChatAi.UserId) == 2);
        var second = (await MessagesAsync(Carol, group.Id)).Last(m => m.FromUserId == ChatAi.UserId);

        // Carol neither asked the first question nor owns the chat
        var refused = await Carol.DeleteAsync($"/api/v1/chat/messages/{first.Id}", Ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("chat.not_your_answer");
        (await Bob.DeleteAsync($"/api/v1/chat/messages/{first.Id}", Ct)).EnsureSuccessStatusCode();
        // Ada created the chat and owns it
        (await Admin.DeleteAsync($"/api/v1/chat/messages/{second.Id}", Ct)).EnsureSuccessStatusCode();

        var messages = await MessagesAsync(Carol, group.Id);
        messages.Where(m => m.FromUserId == ChatAi.UserId).ShouldAllBe(m => m.Deleted && m.Text.Length == 0);
        await WaitAsync(() => carolEvents.Count(e => e.Type == ChatEvents.Message && e.Payload.Deserialize<ChatMessageDto>(JsonSerializerOptions.Web)!.Deleted) == 2);
        // still answered: an edit does not ask again
        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{messages.First(m => m.FromUserId == _bob.Id).Id}",
            new EditChatMessageRequest($"<p>{ChatAiMentions.Ai()} first, edited</p>"), Ct)).EnsureSuccessStatusCode();
        await Task.Delay(300, Ct);
        FakeAiResponder.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task In_a_direct_chat_only_the_one_who_asked_deletes_the_answer_and_in_a_groups_chat_also_the_groups_owners()
    {
        var direct = await OpenDirectAsync(Admin, _bob.Id);
        await PostAsync(Bob, direct.Id, $"<p>{ChatAiMentions.Ai()} hi</p>");
        var answer = await AnswerAsync(Admin, direct.Id);
        (await Admin.DeleteAsync($"/api/v1/chat/messages/{answer.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // outside the chat the message does not exist
        (await Carol.DeleteAsync($"/api/v1/chat/messages/{answer.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var sales = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Sales", null, null), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{sales}/members/add", new IdListRequest([_bob.Id, _carol.Id]), Ct)).EnsureSuccessStatusCode();
        var chat = await ReadAsync<ChatConversationDto>(await Bob.PostAsync($"/api/v1/chat/chats/group/{sales}", null, Ct));
        chat.OwnsGroup.ShouldBeFalse();
        await PostAsync(Bob, chat.Id, $"<p>{ChatAiMentions.Ai()} hi</p>");
        var inGroup = await AnswerAsync(Carol, chat.Id);
        (await Carol.DeleteAsync($"/api/v1/chat/messages/{inGroup.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{sales}/owners", new IdListRequest([_carol.Id]), Ct)).EnsureSuccessStatusCode();
        (await Carol.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{chat.Id}", Ct))!.OwnsGroup.ShouldBeTrue();
        (await Bob.GetFromJsonAsync<ChatConversationDto>($"/api/v1/chat/chats/{chat.Id}", Ct))!.OwnsGroup.ShouldBeFalse();
        (await Carol.DeleteAsync($"/api/v1/chat/messages/{inGroup.Id}", Ct)).EnsureSuccessStatusCode();
        // an owner deletes the assistant's answers, not the words of the others
        var bobs = (await MessagesAsync(Carol, chat.Id)).First(m => m.FromUserId == _bob.Id);
        (await Carol.DeleteAsync($"/api/v1/chat/messages/{bobs.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task An_edit_that_adds_the_mention_asks_the_assistant_once_per_message()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        var message = await PostAsync(Bob, chat.Id, "<p>how many orders?</p>");
        await Task.Delay(200, Ct);
        FakeAiResponder.Calls.ShouldBe(0);

        var edited = await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{message.Id}", new EditChatMessageRequest($"<p>{ChatAiMentions.Ai()} how many orders?</p>"), Ct);
        edited.EnsureSuccessStatusCode();
        // edited again at once, while the answer may still run, and after it came
        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{message.Id}", new EditChatMessageRequest($"<p>{ChatAiMentions.Ai()} how many orders today?</p>"), Ct))
            .EnsureSuccessStatusCode();
        var answer = await AnswerAsync(Admin, chat.Id);
        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{message.Id}", new EditChatMessageRequest("<p>never mind</p>"), Ct)).EnsureSuccessStatusCode();
        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{message.Id}", new EditChatMessageRequest($"<p>{ChatAiMentions.Ai()} once more</p>"), Ct)).EnsureSuccessStatusCode();
        await Task.Delay(300, Ct);

        answer.ReplyTo!.Id.ShouldBe(message.Id);
        FakeAiResponder.Calls.ShouldBe(1);
        (await MessagesAsync(Admin, chat.Id)).Count(m => m.FromUserId == ChatAi.UserId).ShouldBe(1);
    }

    [Fact]
    public async Task Over_the_assistants_rate_limit_the_chat_says_so_and_asks_nothing()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        for (var i = 0; i < ChatApp.AiPermitLimit + 1; i++)
        {
            await PostAsync(Bob, chat.Id, $"<p>{ChatAiMentions.Ai()} question {i}</p>");
        }

        await WaitAsync(async () => (await MessagesAsync(Admin, chat.Id)).Count(m => m.FromUserId == ChatAi.UserId) == ChatAppAnswers);
        var answers = (await MessagesAsync(Admin, chat.Id)).Where(m => m.FromUserId == ChatAi.UserId).ToList();
        answers.Count(a => a.Text == ChatAi.FailurePrefix + ChatAi.TooMany).ShouldBe(1);
        FakeAiResponder.Calls.ShouldBe(ChatApp.AiPermitLimit);
        // the budget is his own
        await PostAsync(Admin, chat.Id, $"<p>{ChatAiMentions.Ai()} mine</p>");
        await WaitAsync(() => FakeAiResponder.Calls == ChatApp.AiPermitLimit + 1);
    }

    private static int ChatAppAnswers => ChatApp.AiPermitLimit + 1;

    [Fact]
    public async Task At_start_answers_lost_in_a_restart_become_a_note_to_ask_again()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        var (connection, events) = await app.ConnectAsync(_bob.Id, _setup.TenantId);
        await using var hub = connection;
        var mention = ChatHtml.Parse($"<p>{ChatAiMentions.Ai()} still there?</p>");
        var now = DateTimeOffset.UtcNow;
        var lost = Message(chat.Id, mention, now.AddMinutes(-1));
        var old = Message(chat.Id, mention, now - ChatAiAborted.MaxAge - TimeSpan.FromHours(1));
        var deleted = Message(chat.Id, mention, now.AddMinutes(-2));
        deleted.DeletedAt = now;
        var plain = Message(chat.Id, ChatHtml.Parse("<p>data-id=\"ai\" is just text here</p>"), now.AddMinutes(-3));
        using (CurrentUserScope.Begin(new ImpersonatedUser(_bob.Id, _setup.TenantId)))
        {
            await using var scope = app.App.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ChatTestDbContext>();
            db.AddRange(lost, old, deleted, plain);
            await db.SaveChangesAsync(Ct);
        }

        await ChatAiAborted.AnswerAsync(app.App.Services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, Ct);
        await ChatAiAborted.AnswerAsync(app.App.Services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, Ct);

        var answer = (await MessagesAsync(Bob, chat.Id)).Where(m => m.FromUserId == ChatAi.UserId).ShouldHaveSingleItem();
        (answer.ReplyTo!.Id, answer.Text).ShouldBe((lost.Id, ChatAi.FailurePrefix + ChatAi.Aborted));
        FakeAiResponder.Calls.ShouldBe(0);
        // the tabs that still show it thinking stop
        await WaitAsync(() => events.Any(e => e.Type == ChatEvents.Ai && e.Payload.Deserialize<ChatAiStateDto>(JsonSerializerOptions.Web) is { Done: true } s && s.ReplyToId == lost.Id));
        events.ShouldContain(e => e.Type == ChatEvents.Message && e.Payload.Deserialize<ChatMessageDto>(JsonSerializerOptions.Web)!.FromUserId == ChatAi.UserId);
    }

    [Fact]
    public async Task An_answer_another_instance_writes_is_neither_started_again_nor_aborted()
    {
        var chat = await OpenDirectAsync(Admin, _bob.Id);
        var message = await PostAsync(Bob, chat.Id, "<p>how many orders?</p>");
        var scopes = app.App.Services.GetRequiredService<IServiceScopeFactory>();
        // another instance answers the message: it holds the lock across all instances
        var held = await app.App.Services.GetRequiredService<IDistributedLock>().AcquireAsync(ChatAiAnswers.Lock(message.Id), TimeSpan.FromSeconds(5), Ct);
        held.ShouldNotBeNull();
        await using (held)
        {
            (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{message.Id}", new EditChatMessageRequest($"<p>{ChatAiMentions.Ai()} how many orders?</p>"), Ct))
                .EnsureSuccessStatusCode();
            await ChatAiAborted.AnswerAsync(scopes, TimeProvider.System, Ct);
            await Task.Delay(300, Ct);
            FakeAiResponder.Calls.ShouldBe(0);
            (await MessagesAsync(Bob, chat.Id)).ShouldNotContain(m => m.FromUserId == ChatAi.UserId);
        }

        // that instance went away without an answer: the next start says so
        await ChatAiAborted.AnswerAsync(scopes, TimeProvider.System, Ct);
        (await MessagesAsync(Bob, chat.Id)).Where(m => m.FromUserId == ChatAi.UserId).ShouldHaveSingleItem().Text.ShouldBe(ChatAi.FailurePrefix + ChatAi.Aborted);
        FakeAiResponder.Calls.ShouldBe(0);
    }

    private ChatMessage Message(Guid chatId, ChatContent content, DateTimeOffset at) =>
        new() { TenantId = _setup.TenantId, ConversationId = chatId, FromUserId = _bob.Id, Html = content.Html, Text = content.Text, SentAt = at };

    private static async Task<List<ChatMessageDto>> MessagesAsync(HttpClient client, Guid chatId) =>
        (await client.GetFromJsonAsync<List<ChatMessageDto>>($"/api/v1/chat/chats/{chatId}/messages", Ct))!;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<T>(Ct))!;

    private async Task<ChatMessageDto> AnswerAsync(HttpClient client, Guid chatId)
    {
        ChatMessageDto? answer = null;
        await WaitAsync(async () => (answer = (await client.GetFromJsonAsync<List<ChatMessageDto>>($"/api/v1/chat/chats/{chatId}/messages", Ct))!
            .LastOrDefault(m => m.FromUserId == ChatAi.UserId)) is not null);
        return answer!;
    }

    private static async Task<List<ChatAiStateDto>> StatesAsync(ConcurrentQueue<RealtimeEnvelope> events, Guid question)
    {
        List<ChatAiStateDto> states = [];
        await WaitAsync(() => (states = [.. events.Where(e => e.Type == ChatEvents.Ai).Select(e => e.Payload.Deserialize<ChatAiStateDto>(JsonSerializerOptions.Web)!)
            .Where(s => s.ReplyToId == question)]).Any(s => s.Done));
        return states;
    }

    private static Task WaitAsync(Func<bool> done) => WaitAsync(() => Task.FromResult(done()));

    private static async Task WaitAsync(Func<Task<bool>> done)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await done())
            {
                return;
            }

            await Task.Delay(100, Ct);
        }

        throw new TimeoutException("The assistant did not answer.");
    }

    private async Task<ChatConversationDto> CreateGroupAsync(string name, params Guid[] members) =>
        (await (await Admin.PostAsJsonAsync("/api/v1/chat/chats", new CreateChatGroupRequest(name, members), Ct)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<ChatConversationDto>(Ct))!;

    private static async Task<ChatConversationDto> OpenDirectAsync(HttpClient client, Guid userId) =>
        (await (await client.PostAsync($"/api/v1/chat/chats/direct/{userId}", null, Ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ChatConversationDto>(Ct))!;

    private static async Task<ChatMessageDto> PostAsync(HttpClient client, Guid chatId, string html, IReadOnlyList<Guid>? attachments = null) =>
        (await (await client.PostAsJsonAsync($"/api/v1/chat/chats/{chatId}/messages", new PostChatMessageRequest(html, null, attachments), Ct)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<ChatMessageDto>(Ct))!;

    private static async Task<ChatAttachmentDto> UploadAsync(HttpClient client, Guid chatId, string name, string type, string content)
    {
        var body = new StringContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(type);
        return (await (await client.PostAsync($"/api/v1/chat/chats/{chatId}/attachments?name={name}", body, Ct)).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<ChatAttachmentDto>(Ct))!;
    }
}

internal static class ChatAiMentions
{
    public static string Ai() =>
        $"""<span class="mention" data-__type="{ChatHtml.MentionType}" data-denotation-char="@" data-id="ai" data-value="AI" data-__data-json="{WebUtility.HtmlEncode(JsonSerializer.Serialize(ChatAi.Mention, JsonSerializerOptions.Web))}"><span contenteditable="false">@AI</span></span>""";
}

/// <summary>Stands in for the AI module: answers with <see cref="Answer"/> in two parts, or fails with <see cref="Error"/>; keeps who asked and what it read.</summary>
public sealed class FakeAiResponder(ICurrentUser currentUser) : IAiChatResponder
{
    public static string Answer { get; set; } = "Hello.";

    public static string? Error { get; set; }

    public static bool Available { get; set; } = true;

    public static Guid? AskedBy { get; private set; }

    public static IReadOnlyList<AiChatTurn>? History { get; private set; }

    public static int Calls => _calls;

    private static int _calls;

    public static void Reset()
    {
        (Answer, Error, Available, AskedBy, History, _calls) = ("Hello.", null, true, null, null, 0);
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(Available);

    public async Task<AiChatReply> AnswerAsync(IReadOnlyList<AiChatTurn> history, Func<string, Task> onText, CancellationToken cancellationToken)
    {
        (AskedBy, History) = (currentUser.UserId, history);
        Interlocked.Increment(ref _calls);
        if (Error is { } error)
        {
            return new AiChatReply(string.Empty, error);
        }

        var cut = Answer.IndexOf(' ', StringComparison.Ordinal) + 1;
        await onText(Answer[..cut]);
        await Task.Delay(50, cancellationToken);
        await onText(Answer[cut..]);
        return new AiChatReply(Answer);
    }
}
