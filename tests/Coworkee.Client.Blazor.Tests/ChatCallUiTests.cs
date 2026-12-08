using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Chat;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>Calls in the UI: start from the head of a chat, the stage, the ring with accept and decline, running calls in list and mini chat, call messages.</summary>
public sealed class ChatCallUiTests : ClientTestBase
{
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();
    private static readonly Guid ChatId = Guid.CreateVersion7();

    public ChatCallUiTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString())).SetPolicies(Security.PermissionPolicy.For(ChatPermissions.Use));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ChatPermissions.Use, ChatPermissions.Calls]);
        Api.GetUserCardsAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<IReadOnlyList<Guid>>().Select(id => new UserCardDto(id, id == Bob ? "Bob Builder" : "Ada", null)).ToList());
        ChatCallApi.GetStatusAsync(default).ReturnsForAnyArgs(new ChatCallStatusDto(true));
        ChatCallApi.JoinAsync(default, default, default).ReturnsForAnyArgs(call =>
            new ChatCallTokenDto("ws://localhost:7880", "token", $"chat-{ChatId:N}", Call(Me, [Me])));
        ChatApi.GetChatAsync(ChatId, default).ReturnsForAnyArgs(Chat());
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([Chat()]);
        ChatApi.GetMessagesAsync(ChatId, null, null, default).ReturnsForAnyArgs([]);
    }

    private static ChatConversationDto Chat(ChatCallDto? call = null) =>
        new(ChatId, false, "Bob Builder", [new ChatMemberDto(Me, "Ada", null, false), new ChatMemberDto(Bob, "Bob Builder", null, false)], "Hi", DateTimeOffset.UtcNow, 0)
        {
            Call = call,
        };

    private static ChatCallDto Call(Guid startedBy, Guid[] participants, DateTimeOffset? endedAt = null, Guid[]? declined = null, Guid[]? busy = null) =>
        new(Guid.Parse("0193e8a0-0000-7000-8000-000000000001"), ChatId, startedBy, DateTimeOffset.UtcNow, false, participants, declined ?? [], true, endedAt, busy ?? []); // the server always sends the lists

    private ChatCalls Calls => Services.GetRequiredService<ChatCalls>();

    private void Push(ChatCallDto call) => Services.GetRequiredService<FakeRealtimeConnection>().Push($"user:{Me}", ChatEvents.Call, call);

    // the host as the layout renders it, with the head button of the chat next to it
    private IRenderedComponent<IComponent> RenderWithHost(ChatConversationDto chat) =>
        Render(builder =>
        {
            builder.OpenComponent<ChatCallHost>(0);
            builder.CloseComponent();
            builder.OpenComponent<ChatCallButton>(1);
            builder.AddAttribute(2, nameof(ChatCallButton.Chat), chat);
            builder.CloseComponent();
        });

    [Fact]
    public async Task Starting_a_call_shows_the_stage_with_the_people_LiveKit_reports_and_leaving_tells_the_server()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-video']"));

        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());

        await ChatCallApi.Received(1).JoinAsync(ChatId, false, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage'] .cw-call-title").TextContent.ShouldBe("Bob Builder"));
        page.Find("[data-testid='chat-call-status']").TextContent.ShouldContain("Connecting…");

        await page.InvokeAsync(() => Calls.CallChanged(new ChatCallMedia("connected", true, true, false, false,
        [
            new ChatCallPeer(Me.ToString(), "Ada", true, true, false, false, false, "excellent"),
            new ChatCallPeer(Bob.ToString(), "Bob Builder", false, false, true, true, true, "good"),
        ])));

        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-tile']").Count.ShouldBe(2));
        page.Find($"[data-identity='{Me}'] .cw-call-name").TextContent.ShouldContain("You");
        page.Find($"[data-identity='{Bob}']").ClassList.ShouldContain("speaking");
        page.Find($"[data-identity='{Bob}'] [data-testid='chat-call-muted']");
        page.Find($"[data-call-video='{Bob}']");
        page.Find($"[data-call-screen='{Bob}']");
        page.Find("[data-testid='chat-call-leave']");

        await page.Find("[data-testid='chat-call-hangup']").ClickAsync(new());

        await ChatCallApi.Received(1).LeaveAsync(ChatId, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty());
    }

    [Fact]
    public void A_call_that_started_before_the_window_opened_rings_and_shows_join()
    {
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([Chat(Call(Bob, [Bob]))]);

        var page = RenderWithHost(Chat());

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-ring-caller']").TextContent.ShouldBe("Bob Builder"));
        page.Find("[data-testid='chat-call-join']");
    }

    [Fact]
    public async Task An_incoming_call_rings_until_it_is_declined_answered_elsewhere_or_accepted()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

        Push(Call(Bob, [Bob]));
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-ring-caller']").TextContent.ShouldBe("Bob Builder"));
        page.Find("[data-testid='chat-call-ring']").TextContent.ShouldContain("Incoming call");
        page.Find("[data-testid='chat-call-join']");

        await page.Find("[data-testid='chat-call-decline']").ClickAsync(new());
        await ChatCallApi.Received(1).DeclineAsync(ChatId, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty());

        // a new call rings again, and stops when the user answered it in another window
        var again = Call(Bob, [Bob]) with { Id = Guid.CreateVersion7() };
        Push(again);
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-ring']"));
        Push(again with { Participants = [Bob, Me] });
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty());

        var third = Call(Bob, [Bob]) with { Id = Guid.CreateVersion7() };
        Push(third);
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-accept-video']"));
        await page.Find("[data-testid='chat-call-accept-video']").ClickAsync(new());

        await ChatCallApi.Received(1).JoinAsync(ChatId, true, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage']"));
        page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty();
    }

    [Fact]
    public void A_call_of_the_user_himself_or_one_that_ended_does_not_ring()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

        Push(Call(Me, [Me]));
        Push(Call(Bob, [Bob]) with { Id = Guid.CreateVersion7(), ConversationId = Guid.CreateVersion7(), EndedAt = DateTimeOffset.UtcNow });
        Push(Call(Bob, [Bob]) with { Id = Guid.CreateVersion7(), ConversationId = Guid.CreateVersion7(), Rings = false });

        page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty();
    }

    [Fact]
    public void A_running_call_shows_join_in_the_head_and_on_the_list_until_it_ends()
    {
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.Find($"[data-conversation='{ChatId}']"));
        page.FindAll("[data-testid='chat-call-running']").ShouldBeEmpty();

        Push(Call(Bob, [Bob]));
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-running']"));

        Push(Call(Bob, [], DateTimeOffset.UtcNow));
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-running']").ShouldBeEmpty());

        // a newer call the head loaded after the end wins over the ended one
        var button = Render<ChatCallButton>(p => p.Add(b => b.Chat, Chat(Call(Bob, [Bob]) with { Id = Guid.CreateVersion7(), StartedAt = DateTimeOffset.UtcNow.AddSeconds(1) })));
        button.WaitForAssertion(() => button.Find("[data-testid='chat-call-join']").TextContent.ShouldContain("Join"));
    }

    [Fact]
    public void The_mini_chat_joins_a_running_call_with_an_icon()
    {
        var button = Render<ChatCallButton>(p => p.Add(b => b.Chat, Chat(Call(Bob, [Bob]))).Add(b => b.Compact, true));

        button.WaitForAssertion(() => button.Find("[data-testid='chat-call-join']").TextContent.Trim().ShouldBeEmpty());
        button.FindAll("[data-testid='chat-call-video']").ShouldBeEmpty();
    }

    [Fact]
    public void Without_calls_the_head_offers_none_and_shows_no_join()
    {
        ChatCallApi.GetStatusAsync(default).ReturnsForAnyArgs(new ChatCallStatusDto(false));

        var button = Render<ChatCallButton>(p => p.Add(b => b.Chat, Chat(Call(Bob, [Bob]))));

        button.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void Call_messages_show_as_a_line_in_the_reader_s_language_and_the_list_names_the_last_call()
    {
        ChatApi.GetMessagesAsync(ChatId, null, null, default).ReturnsForAnyArgs(
        [
            new ChatMessageDto(Guid.CreateVersion7(), Bob, Me, "Missed call", DateTimeOffset.UtcNow.AddMinutes(-5), null)
            {
                ConversationId = ChatId,
                Call = new ChatCallMessageDto(Guid.CreateVersion7(), true, TimeSpan.Zero, false),
            },
            new ChatMessageDto(Guid.CreateVersion7(), Me, Bob, "Call ended (3:05)", DateTimeOffset.UtcNow, null)
            {
                ConversationId = ChatId,
                Call = new ChatCallMessageDto(Guid.CreateVersion7(), false, TimeSpan.FromSeconds(185), true),
            },
        ]);

        var thread = Render<ChatThread>(p => p.Add(t => t.ConversationId, ChatId));

        thread.WaitForAssertion(() => thread.FindAll("[data-testid='chat-call-message']").Count.ShouldBe(2));
        var lines = thread.FindAll("[data-testid='chat-call-message']");
        lines[0].ClassList.ShouldContain("missed");
        lines[0].TextContent.ShouldContain("Missed call");
        lines[1].TextContent.ShouldContain("Call ended (3:05)");
        thread.FindAll("[data-testid='chat-actions']").ShouldBeEmpty("nobody edits or deletes a call message");

        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([Chat() with { LastMessage = "Missed call", LastCall = new ChatCallMessageDto(Guid.CreateVersion7(), true, TimeSpan.Zero, false) }]);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.Find($"[data-conversation='{ChatId}']").TextContent.ShouldContain("Missed call"));
    }

    [Fact]
    public async Task A_direct_call_nobody_answers_ends_as_missed_after_the_ring()
    {
        var ring = ChatCalls.RingFor;
        ChatCalls.RingFor = TimeSpan.FromMilliseconds(300);
        try
        {
            var page = RenderWithHost(Chat());
            page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

            await page.Find("[data-testid='chat-call-start']").ClickAsync(new());
            page.WaitForAssertion(() => page.Find("[data-testid='chat-call-status']").TextContent.ShouldContain("Connecting…"));

            page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty());
            // the leave reaches the server after the last render, and WaitForAssertion checks only on renders: poll for it
            for (var waited = 0; ChatCallApi.ReceivedCalls().All(c => c.GetMethodInfo().Name != nameof(IChatCallApi.LeaveAsync)); waited += 50)
            {
                waited.ShouldBeLessThan(5000, "the unanswered call is never left");
                await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
            }

            await ChatCallApi.Received(1).LeaveAsync(ChatId, Arg.Any<CancellationToken>());
        }
        finally
        {
            ChatCalls.RingFor = ring;
        }
    }

    [Fact]
    public async Task A_call_nobody_answers_tells_the_caller_who_is_not_answering_with_a_tone_and_offers_to_call_again()
    {
        var ring = ChatCalls.RingFor;
        ChatCalls.RingFor = TimeSpan.FromMilliseconds(300);
        try
        {
            var page = RenderWithHost(Chat());
            page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

            await page.Find("[data-testid='chat-call-start']").ClickAsync(new());

            page.WaitForAssertion(() => page.Find("[data-testid='chat-call-outcome-title']").TextContent.ShouldBe("Bob Builder is not answering"), TimeSpan.FromSeconds(5));
            page.Find("[data-testid='chat-call-outcome']").GetAttribute("data-reason").ShouldBe("NoAnswer");
            page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty();
            page.WaitForAssertion(() => JSInterop.Invocations.ShouldContain(i => i.Identifier == "endTone"));

            await page.Find("[data-testid='chat-call-outcome-again']").ClickAsync(new());

            await ChatCallApi.Received(2).JoinAsync(ChatId, false, Arg.Any<CancellationToken>());
            page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-outcome']").ShouldBeEmpty());
        }
        finally
        {
            ChatCalls.RingFor = ring;
        }
    }

    [Fact]
    public async Task A_declined_direct_call_tells_the_caller_at_once_and_a_message_opens_the_chat()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));
        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage']"));

        Push(Call(Me, [], DateTimeOffset.UtcNow, declined: [Bob]));

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-outcome-title']").TextContent.ShouldBe("Bob Builder declined"));
        page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty();
        await page.Find("[data-testid='chat-call-outcome-write']").ClickAsync(new());
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"/chat?c={ChatId}"); // no mini chats here: the chat page
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-outcome']").ShouldBeEmpty());
    }

    [Fact]
    public async Task A_declined_call_whose_room_closes_before_its_message_still_tells_the_caller()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));
        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage']"));

        // the server ends the call: LiveKit deletes the room, the browser hears that first
        await page.InvokeAsync(() => Calls.CallEnded("left"));
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty());
        Push(Call(Me, [], DateTimeOffset.UtcNow, declined: [Bob]));

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-outcome-title']").TextContent.ShouldBe("Bob Builder declined"));
    }

    [Fact]
    public async Task A_call_to_someone_busy_does_not_connect_and_says_so()
    {
        ChatCallApi.JoinAsync(default, default, default).ReturnsForAnyArgs(new ChatCallTokenDto("ws://localhost:7880", "", $"chat-{ChatId:N}", Call(Me, [], DateTimeOffset.UtcNow, busy: [Bob])));
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-outcome-title']").TextContent.ShouldBe("Bob Builder is busy"));
        page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty();
        JSInterop.Invocations.ShouldNotContain(i => i.Identifier == "join", "nothing to connect to");
    }

    [Fact]
    public void A_call_does_not_ring_for_who_does_not_want_to_be_disturbed()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

        Push(Call(Bob, [Bob], busy: [Me]));

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-join']"));
        page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_call_that_moved_to_another_window_ends_here_without_taking_the_user_out()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));
        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage']"));

        await page.InvokeAsync(() => Calls.CallEnded("elsewhere"));

        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty());
        await ChatCallApi.DidNotReceiveWithAnyArgs().LeaveAsync(default, default);
    }

    [Fact]
    public async Task The_chat_page_and_the_host_starting_at_once_follow_the_calls_once()
    {
        var first = Calls.StartAsync(Me);
        var second = Calls.StartAsync(Me);

        second.ShouldBeSameAs(first, "one realtime subscription per window");
        await first;
        await ChatApi.ReceivedWithAnyArgs(1).GetChatsAsync(default);
    }

    [Fact]
    public void A_live_call_rings_from_when_this_window_heard_of_it_whatever_the_server_s_clock_says()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

        // the browser's clock runs two minutes ahead of the server's
        Push(Call(Bob, [Bob]) with { StartedAt = DateTimeOffset.UtcNow.AddMinutes(-2) });

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-ring']"));
    }

    [Fact]
    public void A_call_loaded_with_the_window_that_runs_for_minutes_does_not_ring()
    {
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([Chat(Call(Bob, [Bob]) with { StartedAt = DateTimeOffset.UtcNow.AddMinutes(-10) })]);

        var page = RenderWithHost(Chat());

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-join']"));
        page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_host_going_away_while_it_rings_stops_the_tone()
    {
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/calls.js");
        module.Mode = JSRuntimeMode.Loose;
        var host = Render<ChatCallHost>();
        host.WaitForAssertion(() => ChatCallApi.ReceivedWithAnyArgs().GetStatusAsync(default));
        await Calls.StartAsync(Me);
        Push(Call(Bob, [Bob]));
        host.WaitForAssertion(() => host.Find("[data-testid='chat-call-ring']"));
        host.WaitForAssertion(() => module.Invocations["ring"].Select(i => i.Arguments.Single()).ShouldBe([true]));

        host.Instance.Dispose();

        host.WaitForAssertion(() => module.Invocations["ring"].Last().Arguments.ShouldBe([false]));
    }

    [Fact]
    public async Task The_stage_puts_the_videos_into_their_tiles_when_the_media_change_not_every_second()
    {
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/calls.js");
        module.Mode = JSRuntimeMode.Loose;
        var call = module.SetupModule("join", _ => true);
        call.Mode = JSRuntimeMode.Loose;
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));
        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());
        await page.InvokeAsync(() => Calls.CallChanged(new ChatCallMedia("connected", true, true, false, false, [new ChatCallPeer(Me.ToString(), "Ada", true, true, false, false, false, null)])));
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-tile']").Count.ShouldBe(1));
        var synced = call.Invocations["sync"].Count;
        synced.ShouldBeGreaterThan(0);

        await Task.Delay(TimeSpan.FromSeconds(2.5), Xunit.TestContext.Current.CancellationToken);

        call.Invocations["sync"].Count.ShouldBe(synced, "the clock ticks on its own");
        page.Find("[data-testid='chat-call-time']").TextContent.ShouldMatch(@"^0:0[1-4]$");
        await page.InvokeAsync(() => Calls.CallChanged(new ChatCallMedia("connected", true, true, true, false, [new ChatCallPeer(Me.ToString(), "Ada", true, true, true, false, false, null)])));
        page.WaitForAssertion(() => call.Invocations["sync"].Count.ShouldBe(synced + 1));
    }

    [Fact]
    public async Task In_the_call_in_another_window_the_head_offers_to_move_it_here_instead_of_join()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));

        Push(Call(Bob, [Bob, Me]));

        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-elsewhere']").TextContent.ShouldContain("Move here"));
        page.FindAll("[data-testid='chat-call-join']").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-call-ring']").ShouldBeEmpty();

        await page.Find("[data-testid='chat-call-elsewhere']").ClickAsync(new());

        await ChatCallApi.Received(1).JoinAsync(ChatId, false, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage']"));
    }

    [Fact]
    public async Task Removed_from_the_call_by_the_server_the_stage_closes_without_telling_the_server_again()
    {
        var page = RenderWithHost(Chat());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-start']"));
        await page.Find("[data-testid='chat-call-start']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-call-stage']"));

        await page.InvokeAsync(() => Calls.CallEnded("removed"));

        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-call-stage']").ShouldBeEmpty());
        await ChatCallApi.DidNotReceiveWithAnyArgs().LeaveAsync(default, default);
    }
}
