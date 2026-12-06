using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;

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

        // nobody edits or deletes the assistant's words; the next question reads its earlier answer as its own
        (await Bob.PutAsJsonAsync($"/api/v1/chat/messages/{answer.Id}", new EditChatMessageRequest("<p>forged</p>"), Ct)).IsSuccessStatusCode.ShouldBeFalse();
        (await Bob.DeleteAsync($"/api/v1/chat/messages/{answer.Id}", Ct)).IsSuccessStatusCode.ShouldBeFalse();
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
        await PostAsync(Admin, chat.Id, "<p>AI, are you there? @AI</p>");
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

    public static Guid? AskedBy { get; private set; }

    public static IReadOnlyList<AiChatTurn>? History { get; private set; }

    public static int Calls => _calls;

    private static int _calls;

    public static void Reset()
    {
        (Answer, Error, AskedBy, History, _calls) = ("Hello.", null, null, null, 0);
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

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
