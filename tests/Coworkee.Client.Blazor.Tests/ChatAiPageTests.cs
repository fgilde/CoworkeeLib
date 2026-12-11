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
    public async Task In_a_chat_at_offers_its_members_without_the_writer_and_the_assistant_first()
    {
        var chat = Guid.CreateVersion7();
        ChatMemberDto[] members = [new(Me, "Ada", null, true), new(Bob, "Bob Builder", null, false)];
        ChatApi.GetMembersAsync(chat, "bo", 0, ChatMentionSource.MaxSuggestions + 1, Arg.Any<CancellationToken>()).Returns(members);
        ChatApi.GetMembersAsync(chat, null, 0, ChatMentionSource.MaxSuggestions + 1, Arg.Any<CancellationToken>()).Returns(members);
        var source = new ChatMentionSource(ChatApi, null, () => Task.FromResult(true), () => (chat, Me)) { Pause = TimeSpan.Zero };

        (await source.SearchAsync('@', "bo")).ShouldBe([new ChatMentionItem(ChatMentionItem.User, Bob.ToString(), "Bob Builder")]);
        (await source.SearchAsync('@', "")).ShouldBe([ChatAi.Mention, new ChatMentionItem(ChatMentionItem.User, Bob.ToString(), "Bob Builder")]);
        await ChatApi.DidNotReceiveWithAnyArgs().FindPeopleAsync(default, default, default);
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
    public async Task Ai_chats_are_listed_marked_started_as_draft_created_by_their_first_message_renamed_by_their_answers_and_deleted()
    {
        var old = new AiSessionDto(Guid.CreateVersion7(), "Plan the summer party", DateTimeOffset.UtcNow.AddDays(-1));
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([old]);
        _assistant.CreateSessionAsync(default, default).ReturnsForAnyArgs(call => new AiSessionDto(call.Arg<Guid?>()!.Value, ChatAiPanelTitle, DateTimeOffset.UtcNow));
        _assistant.GetSessionAsync(default, default).ReturnsForAnyArgs(call => new AiSessionDetailDto(call.Arg<Guid>(), "x", DateTimeOffset.UtcNow, []));
        _assistant.SendAsync(default, default!, default, default, default).ReturnsForAnyArgs(Events(new AiStreamEvent(AiStreamEvent.Delta, Text: "Five.")));
        var dialogs = Render<MudDialogProvider>();
        var popover = Render<MudPopoverProvider>();
        var page = Render<Pages.Chat>();

        page.WaitForAssertion(() => page.Find($"[data-ai-chat='{old.Id}']").TextContent.ShouldContain("Plan the summer party"));
        page.Find($"[data-ai-chat='{old.Id}'] .cw-chat-ai-chip").TextContent.ShouldBe("AI");
        page.Find($"[data-conversation='{ChatPageTests.Chat(0).Id}']");

        await page.Find("[data-testid='chat-new-ai']").ClickAsync(new());

        // a draft: nothing is created, listed, renamed, deleted or opened in a window of its own before its first message
        page.WaitForAssertion(() => page.Find("[data-ai-panel] [data-testid='assistant-conversation']"));
        var draft = Guid.Parse(page.Find("[data-ai-panel]").GetAttribute("data-ai-panel")!);
        await _assistant.DidNotReceiveWithAnyArgs().CreateSessionAsync(default, default);
        page.FindAll("[data-ai-chat]").Count.ShouldBe(1);
        page.FindAll($"[data-ai-panel='{draft}'] [data-testid='chat-ai-menu']").ShouldBeEmpty();
        page.FindAll($"[data-ai-panel='{draft}'] [data-testid='chat-ai-popout']").ShouldBeEmpty();
        page.Find($"[data-ai-panel='{draft}'] [data-testid='chat-title']").TextContent.ShouldBe("New conversation");
        // its panel has an id of its own: the dock activates, retitles and keeps it by that id
        var panel = page.FindComponents<MudBlazor.Extensions.Components.MudExDockItem>().Single(i => i.Instance.Id == Pages.Chat.AiPanelId(draft));
        panel.Instance.Title.ShouldBe("✨ New conversation");
        // "New AI chat" again brings the same draft to the front
        await page.Find("[data-testid='chat-new-ai']").ClickAsync(new());
        page.FindAll("[data-ai-panel]").Count.ShouldBe(1);

        page.Find($"[data-ai-panel='{draft}'] [data-testid='assistant-input']").Input("How many orders?");
        await page.Find($"[data-ai-panel='{draft}'] [data-testid='assistant-send']").ClickAsync(new());

        // created with the draft's id: the same panel, now on the list with its menu
        await _assistant.Received(1).CreateSessionAsync(draft, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find($"[data-ai-chat='{draft}']"));
        page.Find($"[data-ai-panel='{draft}'] [data-testid='chat-ai-menu']");
        page.FindAll("[data-ai-panel]").Count.ShouldBe(1);

        // another tab answered its first question: the server named it
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([new AiSessionDto(draft, "Orders this week", DateTimeOffset.UtcNow), old]);
        Realtime.Push(RealtimeTopics.User(Me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("AiChatSession", draft.ToString(), EntityChangedPayload.Updated, []));
        page.WaitForAssertion(() => page.Find($"[data-ai-panel='{draft}'] [data-testid='chat-title']").TextContent.ShouldBe("Orders this week"));

        await page.Find($"[data-ai-panel='{draft}'] [data-testid='chat-ai-menu'] button").ClickAsync(new());
        popover.WaitForAssertion(() => popover.Find("[data-testid='chat-ai-delete']"));
        var deleting = popover.Find("[data-testid='chat-ai-delete']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Delete").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;

        await _assistant.Received(1).DeleteSessionAsync(draft, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.FindAll($"[data-ai-panel='{draft}']").ShouldBeEmpty());
        page.FindAll($"[data-ai-chat='{draft}']").ShouldBeEmpty();

        // deleted in another tab
        await page.Find($"[data-ai-chat='{old.Id}']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find($"[data-ai-panel='{old.Id}']"));
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([]);
        Realtime.Push(RealtimeTopics.User(Me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("AiChatSession", old.Id.ToString(), EntityChangedPayload.Deleted, []));
        page.WaitForAssertion(() => page.FindAll($"[data-ai-panel='{old.Id}']").ShouldBeEmpty());
    }

    [Fact]
    public async Task A_draft_closed_before_its_first_message_leaves_nothing_behind()
    {
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.Find("[data-testid='chat-new-ai']"));
        await page.Find("[data-testid='chat-new-ai']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-ai-panel]"));
        var draft = Guid.Parse(page.Find("[data-ai-panel]").GetAttribute("data-ai-panel")!);

        var layout = page.FindComponent<MudBlazor.Extensions.Components.MudExDockLayout>().Instance;
        await page.InvokeAsync(() => layout.OnPanelRemoved.InvokeAsync(Pages.Chat.AiPanelId(draft)));

        page.WaitForAssertion(() => page.FindAll("[data-ai-panel]").ShouldBeEmpty());
        await page.Find("[data-testid='chat-new-ai']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-ai-panel]").GetAttribute("data-ai-panel").ShouldNotBe(draft.ToString()));
        await _assistant.DidNotReceiveWithAnyArgs().CreateSessionAsync(default, default);
    }

    [Fact]
    public async Task An_ai_chat_opens_in_a_window_of_its_own_and_leaves_the_dock()
    {
        var plans = new AiSessionDto(Guid.CreateVersion7(), "Plan the summer party", DateTimeOffset.UtcNow);
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([plans]);
        _assistant.GetSessionAsync(default, default).ReturnsForAnyArgs(new AiSessionDetailDto(plans.Id, plans.Title, DateTimeOffset.UtcNow, []));
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/chat.js");
        module.Setup<bool>("popOut", _ => true).SetResult(true);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.Find($"[data-ai-chat='{plans.Id}']"));
        await page.Find($"[data-ai-chat='{plans.Id}']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find($"[data-ai-panel='{plans.Id}']"));

        await page.Find($"[data-ai-panel='{plans.Id}'] [data-testid='chat-ai-popout']").ClickAsync(new());

        module.Invocations["popOut"].Single().Arguments.ShouldBe([$"http://localhost/chat/app?ai={plans.Id}&solo=1", $"cw-chat-ai-{plans.Id:N}", 460, 700]);
        page.WaitForAssertion(() => page.FindAll($"[data-ai-panel='{plans.Id}']").ShouldBeEmpty());
        page.Find($"[data-ai-chat='{plans.Id}']");
    }

    [Fact]
    public void An_ai_chat_on_its_own_shows_only_that_chat_and_closes_its_window_when_deleted_elsewhere()
    {
        var plans = new AiSessionDto(Guid.CreateVersion7(), "Plan the summer party", DateTimeOffset.UtcNow);
        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([plans]);
        _assistant.GetSessionAsync(default, default).ReturnsForAnyArgs(new AiSessionDetailDto(plans.Id, plans.Title, DateTimeOffset.UtcNow, []));
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/chat/app?ai={plans.Id}&solo=1");

        var page = Render<Pages.ChatApp>();

        page.WaitForAssertion(() => page.Find($"[data-testid='chat-solo'] [data-ai-panel='{plans.Id}'] [data-testid='chat-title']").TextContent.ShouldBe("Plan the summer party"));
        page.FindAll("[data-conversation]").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-ai-popout']").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-back']").ShouldBeEmpty();

        _assistant.GetSessionsAsync(default, default).ReturnsForAnyArgs([]);
        Realtime.Push(RealtimeTopics.User(Me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("AiChatSession", plans.Id.ToString(), EntityChangedPayload.Deleted, []));
        page.WaitForAssertion(() => JSInterop.Invocations["close"].ShouldNotBeEmpty());
    }

    [Fact]
    public async Task The_one_who_asked_and_the_owners_of_the_chat_may_delete_an_answer_the_others_not()
    {
        var mine = ChatPageTests.Message(Me, "<p>@AI mine</p>", "@AI mine");
        var bobs = ChatPageTests.Message(Bob, "<p>@AI his</p>", "@AI his");
        var direct = ChatPageTests.Chat(0);
        var group = direct with { IsGroup = true, Members = [new ChatMemberDto(Me, "Ada", null, true), new ChatMemberDto(Bob, "Bob", null, false)] };
        var ownGroup = direct with { IsGroup = true, Members = [], GroupId = Guid.CreateVersion7(), OwnsGroup = true };
        var popover = Render<MudPopoverProvider>();
        async Task<bool> MayDeleteAsync(ChatMessageDto message, ChatConversationDto chat)
        {
            var view = Render<Components.Chat.ChatMessageView>(p => p.Add(v => v.Message, message).Add(v => v.Conversation, chat).Add(v => v.Me, Me));
            await view.Find("[data-testid='chat-actions'] button").ClickAsync(new());
            popover.WaitForAssertion(() => popover.Find("[data-testid='chat-reply']"));
            var may = popover.FindAll("[data-testid='chat-delete']").Count == 1;
            await view.Find("[data-testid='chat-actions'] button").ClickAsync(new());
            popover.WaitForAssertion(() => popover.FindAll("[data-testid='chat-reply']").ShouldBeEmpty());
            return may;
        }

        (await MayDeleteAsync(Answer(mine), direct)).ShouldBeTrue();
        (await MayDeleteAsync(Answer(bobs), direct)).ShouldBeFalse();
        (await MayDeleteAsync(bobs, group)).ShouldBeFalse("an owner deletes the assistant's answers, not the words of the others");
        (await MayDeleteAsync(Answer(bobs), group)).ShouldBeTrue();
        (await MayDeleteAsync(Answer(bobs), group with { Members = [new ChatMemberDto(Me, "Ada", null, false)] })).ShouldBeFalse();
        (await MayDeleteAsync(Answer(bobs), ownGroup)).ShouldBeTrue();
        (await MayDeleteAsync(Answer(bobs), ownGroup with { OwnsGroup = false })).ShouldBeFalse();
    }

    [Fact]
    public void Back_online_after_a_restart_the_chat_loads_again_and_stops_showing_the_assistant_thinking()
    {
        var question = ChatPageTests.Message(Me, "<p>@AI how many?</p>", "@AI how many?");
        ChatApi.GetMessagesAsync(default, null, null, default).ReturnsForAnyArgs([question]);
        var thread = Render<Components.Chat.ChatThread>(p => p.Add(t => t.ConversationId, ChatPageTests.Chat(0).Id));
        thread.WaitForAssertion(() => thread.Find($"[data-message='{question.Id}']"));
        Realtime.Push(RealtimeTopics.User(Me), ChatEvents.Ai, new ChatAiStateDto(question.ConversationId, question.Id, Me, string.Empty, false));
        thread.WaitForAssertion(() => thread.Find("[data-testid='chat-ai-working']"));

        var aborted = Answer(question) with { Text = ChatAi.FailurePrefix + ChatAi.Aborted, Html = "<p>" + ChatAi.FailurePrefix + ChatAi.Aborted + "</p>" };
        ChatApi.GetMessagesAsync(default, null, null, default).ReturnsForAnyArgs([question, aborted]);
        thread.InvokeAsync(Realtime.ReconnectAsync);

        thread.WaitForAssertion(() => thread.FindAll("[data-testid='chat-ai-working']").ShouldBeEmpty());
        thread.Find("[data-testid='chat-ai-failure']").TextContent.ShouldBe(ChatAi.FailurePrefix + "Answer aborted, please ask again.");
        thread.Find("[data-ai='true']").ClassList.ShouldContain("failed");
    }

    private static ChatMessageDto Answer(ChatMessageDto question) =>
        new(Guid.CreateVersion7(), ChatAi.UserId, null, "Answer to " + question.Text, question.SentAt.AddSeconds(1), null)
        {
            ConversationId = question.ConversationId, Html = $"<p>Answer to {question.Text}</p>", ReplyTo = new ChatReplyDto(question.Id, question.FromUserId, question.Text),
        };

    private static async IAsyncEnumerable<AiStreamEvent> Events(params AiStreamEvent[] events)
    {
        foreach (var item in events)
        {
            await Task.Yield();
            yield return item;
        }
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
