using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Chat;
using Coworkee.Contracts.Chat;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>Taking a chat off the list (here and from another tab), the chat page fitting its room, and the people suggested as mentions.</summary>
public sealed class ChatHideAndLayoutTests : ClientTestBase
{
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();
    private static readonly Guid LunchId = Guid.CreateVersion7();
    private static readonly Guid SalesChatId = Guid.CreateVersion7();

    public ChatHideAndLayoutTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString())).SetPolicies(Security.PermissionPolicy.For(ChatPermissions.Use));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ChatPermissions.Use]);
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([ChatPageTests.Chat(0), Lunch(), Sales()]);
        ChatApi.GetMessagesAsync(default, null, null, default).ReturnsForAnyArgs([]);
        JSInterop.SetupVoid("localStorage.setItem", _ => true).SetVoidResult();
    }

    private static ChatConversationDto Lunch() =>
        new(LunchId, true, "Lunch", [new ChatMemberDto(Me, "Ada", null, true), new ChatMemberDto(Bob, "Bob Builder", null, false)], null, DateTimeOffset.UtcNow.AddMinutes(-2), 0)
        {
            MemberCount = 2,
        };

    private static ChatConversationDto Sales() =>
        new(SalesChatId, true, "Sales and marketing of the northern region", [], null, DateTimeOffset.UtcNow.AddMinutes(-3), 0) { GroupId = Guid.NewGuid(), MemberCount = 4_812 };

    private FakeRealtimeConnection Realtime => Services.GetRequiredService<FakeRealtimeConnection>();

    [Fact]
    public async Task A_direct_chat_is_hidden_from_its_menu_and_disappears_from_the_list()
    {
        var popover = Render<MudPopoverProvider>();
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(3));
        await page.Find($"[data-conversation='{ChatPageTests.Chat(0).Id}']").ClickAsync(new());

        await OpenMenuAsync(page);
        popover.WaitForAssertion(() => popover.Find("[data-testid='chat-hide']"));
        popover.FindAll("[data-testid='chat-leave']").ShouldBeEmpty();
        await popover.Find("[data-testid='chat-hide']").ClickAsync(new());

        await ChatApi.Received(1).HideAsync(ChatPageTests.Chat(0).Id, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        page.FindAll("[data-testid='chat-title']").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_free_group_chat_offers_leaving_and_the_chat_of_a_group_hiding(bool free)
    {
        var popover = Render<MudPopoverProvider>();
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(3));

        await page.Find($"[data-conversation='{(free ? LunchId : SalesChatId)}']").ClickAsync(new());
        await OpenMenuAsync(page);

        popover.WaitForAssertion(() => popover.Find("[data-testid='chat-members']"));
        popover.FindAll("[data-testid='chat-leave']").Count.ShouldBe(free ? 1 : 0);
        popover.FindAll("[data-testid='chat-hide']").Count.ShouldBe(free ? 0 : 1);
        popover.FindAll("[data-testid='chat-rename']").Count.ShouldBe(free ? 1 : 0, "Ada is an admin of Lunch; the chat of a group takes its name from the group");
    }

    [Fact]
    public async Task A_chat_hidden_in_another_tab_leaves_the_list_the_open_chat_and_the_mini_chats()
    {
        ChatApi.GetChatAsync(SalesChatId, default).ReturnsForAnyArgs(Sales());
        var dock = Render<ChatDockHost>();
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(3));
        await page.Find($"[data-conversation='{SalesChatId}']").ClickAsync(new());
        var docked = Services.GetRequiredService<ChatDock>();
        await dock.InvokeAsync(() => docked.OpenAsync(SalesChatId));
        dock.WaitForAssertion(() => dock.Find($"[data-window='{SalesChatId}']"));
        ChatApi.ClearReceivedCalls();

        Realtime.Push($"user:{Me}", ChatEvents.Hidden, new ChatHiddenDto(SalesChatId));

        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Select(e => e.GetAttribute("data-conversation")).ShouldNotContain(SalesChatId.ToString()));
        page.FindAll("[data-testid='chat-title']").ShouldBeEmpty();
        dock.WaitForAssertion(() => dock.FindAll($"[data-window='{SalesChatId}']").ShouldBeEmpty());
        ChatApi.DidNotReceiveWithAnyArgs().GetChatsAsync(default);
    }

    [Fact]
    public async Task The_chat_fills_the_page_and_the_bars_keep_every_button_inside()
    {
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(3));
        await page.Find($"[data-conversation='{SalesChatId}']").ClickAsync(new());

        // no fixed height: the dock takes the room below the page header (the main content is as high as the window), its panels follow it
        page.Find("[data-testid='chat-dock-layout']").ClassList.ShouldContain("cw-chat-page");
        page.FindAll(".mud-paper, .cw-chat-pane").ShouldAllBe(p => (p.GetAttribute("style") ?? string.Empty).IndexOf("vh", StringComparison.Ordinal) < 0);
        page.Markup.ShouldContain(".cw-page > .cw-chat-page { flex: 1 1 0;");
        page.Markup.ShouldContain(".cw-main:has(.cw-chat-page) { height: calc(100dvh - env(safe-area-inset-top, 0px)); min-height: 0; }");

        // the search gives way and the buttons move below it; in the head only the title gives way
        page.Find(".cw-chat-tools .cw-chat-filter");
        page.FindAll(".cw-chat-tools > .cw-chat-tool-buttons button").Count.ShouldBe(3);
        page.Find(".cw-chat-tools > .cw-chat-tool-buttons [data-testid='chat-app']");
        var head = page.Find("[data-testid='chat-head']");
        head.ClassList.ShouldContain("cw-chat-head");
        head.QuerySelector(".cw-chat-title")!.TextContent.ShouldBe("Sales and marketing of the northern region");
        page.Find("[data-testid='chat-members-open']").GetAttribute("aria-label").ShouldBe("Show members");
        page.Find("[data-testid='chat-member-count']").ClassList.ShouldContain("cw-chat-count");
        page.Markup.ShouldContain(".cw-chat-head .cw-chat-count { white-space: nowrap; }");
        // a narrow panel (chats side by side) drops the count and keeps the buttons
        page.Markup.ShouldContain(".cw-chat-panel { container-type: inline-size; }");
        page.Markup.ShouldContain("@container (max-width: 480px)");
        page.Markup.ShouldContain(".cw-chat-head .cw-chat-count { display: none; }");
        head.QuerySelector("[data-testid='chat-members-open'] .mud-icon-root").ShouldNotBeNull();
        page.Find("[data-testid='chat-menu']");
    }

    [Fact]
    public async Task Mentions_ask_the_people_search_and_a_late_answer_to_an_older_term_never_wins()
    {
        var slow = new TaskCompletionSource<IReadOnlyList<ChatContactDto>>();
        ChatApi.FindPeopleAsync("a", ChatMentionSource.MaxSuggestions, Arg.Any<CancellationToken>()).Returns(slow.Task);
        ChatApi.FindPeopleAsync("an", ChatMentionSource.MaxSuggestions, Arg.Any<CancellationToken>()).Returns([new ChatContactDto(Bob, "Anna Smith", null, null, 0)]);
        var source = new ChatMentionSource(ChatApi, null);

        var older = source.SearchAsync('@', "a");
        await WaitUntilAsync(() => ChatApi.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IChatApi.FindPeopleAsync)));
        var newer = await source.SearchAsync('@', "an ");
        slow.SetResult([new ChatContactDto(Guid.NewGuid(), "Aaron Old", null, null, 0)]);

        newer.ShouldBe([new ChatMentionItem(ChatMentionItem.User, Bob.ToString(), "Anna Smith")]);
        (await older).ShouldBe(newer, "the editor shows whichever answer comes last");
        await ChatApi.DidNotReceive().GetContactsAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Keys_typed_in_a_row_ask_the_server_once_and_a_failing_search_suggests_nobody()
    {
        ChatApi.FindPeopleAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([new ChatContactDto(Bob, "Bob Builder", null, null, 0)]);
        var source = new ChatMentionSource(ChatApi, null);

        var typed = await Task.WhenAll(source.SearchAsync('@', "b"), source.SearchAsync('@', "bo"), source.SearchAsync('@', "bob"));

        typed.ShouldAllBe(t => t.Single().Label == "Bob Builder");
        await ChatApi.Received(1).FindPeopleAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await ChatApi.Received(1).FindPeopleAsync("bob", ChatMentionSource.MaxSuggestions, Arg.Any<CancellationToken>());

        ChatApi.FindPeopleAsync("x", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<IReadOnlyList<ChatContactDto>>(new HttpRequestException("offline")));
        (await source.SearchAsync('@', "x")).ShouldBeEmpty();
    }

    private static async Task OpenMenuAsync(IRenderedComponent<Pages.Chat> page)
    {
        page.WaitForAssertion(() => page.Find("[data-testid='chat-menu'] button"));
        await page.Find("[data-testid='chat-menu'] button").ClickAsync(new());
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        condition().ShouldBeTrue();
    }
}
