using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The assistant in the chat: @AI in the editor, its answers and its work in a chat, AI chats on the chat page.</summary>
public sealed class ChatAiPageTests : ClientTestBase
{
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();
    private readonly IAssistantApi _assistant = Substitute.For<IAssistantApi>();

    public ChatAiPageTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString()))
            .SetPolicies(Security.PermissionPolicy.For(ChatPermissions.Use), Security.PermissionPolicy.For(AiPermissions.Chat));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ChatPermissions.Use, AiPermissions.Chat]);
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([ChatPageTests.Chat(0)]);
        ChatApi.GetChatAsync(default, default).ReturnsForAnyArgs(ChatPageTests.Chat(0));
        ChatApi.GetMessagesAsync(default, null, null, default).ReturnsForAnyArgs([]);
        JSInterop.SetupVoid("localStorage.setItem", _ => true).SetVoidResult();
        Services.AddSingleton(_assistant);
        Services.AddScoped<AssistantState>();
        _assistant.GetStatusAsync(default).ReturnsForAnyArgs(new AiStatusDto(true));
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([]);
    }

    private FakeRealtimeConnection Realtime => Services.GetRequiredService<FakeRealtimeConnection>();

    [Fact]
    public async Task The_assistant_is_suggested_first_for_at_and_only_to_those_who_may_use_it()
    {
        ChatApi.FindPeopleAsync(default, default, default).ReturnsForAnyArgs([new ChatContactDto(Bob, "Bob Builder", null, null, 0)]);
        var allowed = new ChatMentionSource(ChatApi, null, () => Task.FromResult(true)) { Pause = TimeSpan.Zero };
        var refused = new ChatMentionSource(ChatApi, null, () => Task.FromResult(false)) { Pause = TimeSpan.Zero };

        (await allowed.SearchAsync('@', "")).First().ShouldBe(ChatAi.Mention);
        (await allowed.SearchAsync('@', "a")).First().ShouldBe(ChatAi.Mention);
        (await allowed.SearchAsync('@', "bo")).ShouldNotContain(ChatAi.Mention);
        (await refused.SearchAsync('@', "")).ShouldNotContain(ChatAi.Mention);
        (await new ChatMentionSource(ChatApi, null) { Pause = TimeSpan.Zero }.SearchAsync('@', "")).ShouldNotContain(ChatAi.Mention);
    }

    [Fact]
    public void The_assistant_answers_as_ai_thinks_and_writes_live_and_says_why_it_cannot()
    {
        var question = ChatPageTests.Message(Me, "<p><span class=\"cw-mention cw-ai\">@AI</span> how many?</p>", "@AI how many?");
        ChatApi.GetMessagesAsync(default, null, null, default).ReturnsForAnyArgs([question]);
        var thread = Render<Components.Chat.ChatThread>(p => p.Add(t => t.ConversationId, ChatPageTests.Chat(0).Id));
        thread.WaitForAssertion(() => thread.Find(".cw-mention.cw-ai").TextContent.ShouldBe("@AI"));

        Realtime.Push(RealtimeTopics.User(Me), ChatEvents.Ai, new ChatAiStateDto(question.ConversationId, question.Id, Me, string.Empty, false));
        thread.WaitForAssertion(() => thread.Find("[data-testid='chat-ai-working']").TextContent.ShouldContain("Thinking…"));
        Realtime.Push(RealtimeTopics.User(Me), ChatEvents.Ai, new ChatAiStateDto(question.ConversationId, question.Id, Me, "There are **12**", false));
        thread.WaitForAssertion(() => thread.Find("[data-testid='chat-ai-working']").QuerySelector("b, strong").ShouldNotBeNull().TextContent.ShouldBe("12"));

        var answer = new ChatMessageDto(Guid.CreateVersion7(), ChatAi.UserId, null, "There are 12 orders.", DateTimeOffset.UtcNow, null)
        {
            ConversationId = question.ConversationId, Html = "<p>There are <strong>12</strong> orders.</p>", ReplyTo = new ChatReplyDto(question.Id, Me, question.Text),
        };
        Realtime.Push(RealtimeTopics.User(Me), ChatEvents.Message, answer);

        thread.WaitForAssertion(() => thread.FindAll("[data-testid='chat-ai-working']").ShouldBeEmpty());
        var bubble = thread.Find("[data-ai='true']");
        bubble.QuerySelector("[data-testid='chat-ai-sender']")!.TextContent.ShouldContain("AI");
        bubble.QuerySelector("[data-testid='chat-quote']")!.TextContent.ShouldBe("@AI how many?");
        bubble.ClassList.ShouldNotContain("failed");
        bubble.ParentElement!.QuerySelector(".cw-chat-ai-avatar").ShouldNotBeNull();
        // nobody edits the assistant's words
        thread.FindAll($"[data-message='{answer.Id}'] [data-testid='chat-edit']").ShouldBeEmpty();

        Realtime.Push(RealtimeTopics.User(Me), ChatEvents.Message, answer with { Id = Guid.CreateVersion7(), Text = ChatAi.FailurePrefix + "The assistant could not answer. Busy.", Html = "<p>x</p>" });
        thread.WaitForAssertion(() => thread.FindAll("[data-ai='true']").Last().ClassList.ShouldContain("failed"));
    }

    [Fact]
    public async Task Ai_chats_are_listed_marked_started_renamed_by_their_answers_and_deleted()
    {
        var old = new AiSessionDto(Guid.CreateVersion7(), "Plan the summer party", DateTimeOffset.UtcNow.AddDays(-1));
        var fresh = new AiSessionDto(Guid.CreateVersion7(), ChatAiPanelTitle, DateTimeOffset.UtcNow);
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([old]);
        _assistant.CreateSessionAsync(default).ReturnsForAnyArgs(fresh);
        _assistant.GetSessionAsync(default, default).ReturnsForAnyArgs(call => new AiSessionDetailDto(call.Arg<Guid>(), "x", DateTimeOffset.UtcNow, []));
        var dialogs = Render<MudDialogProvider>();
        var popover = Render<MudPopoverProvider>();
        var page = Render<Pages.Chat>();

        page.WaitForAssertion(() => page.Find($"[data-ai-chat='{old.Id}']").TextContent.ShouldContain("Plan the summer party"));
        page.Find($"[data-ai-chat='{old.Id}'] .cw-chat-ai-chip").TextContent.ShouldBe("AI");
        page.Find($"[data-conversation='{ChatPageTests.Chat(0).Id}']");

        await page.Find("[data-testid='chat-new-ai']").ClickAsync(new());

        await _assistant.Received(1).CreateSessionAsync(Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find($"[data-ai-panel='{fresh.Id}'] [data-testid='assistant-conversation']"));
        page.Find($"[data-ai-panel='{fresh.Id}'] [data-testid='chat-title']").TextContent.ShouldBe("New conversation");
        // its panel has an id of its own: the dock activates, retitles and keeps it by that id
        var panel = page.FindComponents<MudBlazor.Extensions.Components.MudExDockItem>().Single(i => i.Instance.Id == Pages.Chat.AiPanelId(fresh.Id));
        panel.Instance.Title.ShouldBe("✨ New conversation");
        page.Find($"[data-ai-chat='{fresh.Id}']");

        // another tab answered its first question: the server named it
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([fresh with { Title = "Orders this week" }, old]);
        Realtime.Push(RealtimeTopics.User(Me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("AiChatSession", fresh.Id.ToString(), EntityChangedPayload.Updated, []));
        page.WaitForAssertion(() => page.Find($"[data-ai-panel='{fresh.Id}'] [data-testid='chat-title']").TextContent.ShouldBe("Orders this week"));

        await page.Find($"[data-ai-panel='{fresh.Id}'] [data-testid='chat-ai-menu'] button").ClickAsync(new());
        popover.WaitForAssertion(() => popover.Find("[data-testid='chat-ai-delete']"));
        var deleting = popover.Find("[data-testid='chat-ai-delete']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Delete").ShouldBeTrue());
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new());
        await deleting;

        await _assistant.Received(1).DeleteSessionAsync(fresh.Id, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.FindAll($"[data-ai-panel='{fresh.Id}']").ShouldBeEmpty());
        page.FindAll($"[data-ai-chat='{fresh.Id}']").ShouldBeEmpty();

        // deleted in another tab
        await page.Find($"[data-ai-chat='{old.Id}']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find($"[data-ai-panel='{old.Id}']"));
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([]);
        Realtime.Push(RealtimeTopics.User(Me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("AiChatSession", old.Id.ToString(), EntityChangedPayload.Deleted, []));
        page.WaitForAssertion(() => page.FindAll($"[data-ai-panel='{old.Id}']").ShouldBeEmpty());
    }

    [Fact]
    public void Without_the_assistant_the_chat_page_offers_no_ai_chats()
    {
        _assistant.GetStatusAsync(default).ReturnsForAnyArgs(new AiStatusDto(false));
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([new AiSessionDto(Guid.CreateVersion7(), "Old", DateTimeOffset.UtcNow)]);

        var page = Render<Pages.Chat>();

        page.WaitForAssertion(() => page.Find($"[data-conversation='{ChatPageTests.Chat(0).Id}']"));
        page.FindAll("[data-testid='chat-new-ai']").ShouldBeEmpty();
        page.FindAll("[data-ai-chat]").ShouldBeEmpty();
    }

    private const string ChatAiPanelTitle = Components.Chat.ChatAiPanel.NewTitle;
}
