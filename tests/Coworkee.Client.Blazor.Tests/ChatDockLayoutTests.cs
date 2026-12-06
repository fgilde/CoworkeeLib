using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Chat;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components;
using MudBlazor.Services;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The chat page as dock (list and chats as panels), its fallback on phones, windows of their own and the chat on its own (/chat/app).</summary>
public sealed class ChatDockLayoutTests : ClientTestBase
{
    private const string ChatModule = "./_content/Coworkee.Client.Blazor/chat.js";
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();
    private static readonly Guid LunchId = Guid.CreateVersion7();
    private readonly Guid _bobChat = ChatPageTests.Chat(0).Id;

    public ChatDockLayoutTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString())).SetPolicies(Security.PermissionPolicy.For(ChatPermissions.Use));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ChatPermissions.Use]);
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([ChatPageTests.Chat(0), Lunch()]);
        ChatApi.GetChatAsync(_bobChat, default).ReturnsForAnyArgs(ChatPageTests.Chat(0));
        ChatApi.GetChatAsync(LunchId, default).ReturnsForAnyArgs(Lunch());
        ChatApi.GetMessagesAsync(default, null, null, default).ReturnsForAnyArgs([ChatPageTests.Message(Bob, "<p>Hi</p>", "Hi")]);
        JSInterop.SetupVoid("localStorage.setItem", _ => true).SetVoidResult();
    }

    private static ChatConversationDto Lunch() =>
        new(LunchId, true, "Lunch", [new ChatMemberDto(Me, "Ada", null, true), new ChatMemberDto(Bob, "Bob Builder", null, false)], null, DateTimeOffset.UtcNow.AddMinutes(-2), 0)
        {
            MemberCount = 2,
        };

    private FakeRealtimeConnection Realtime => Services.GetRequiredService<FakeRealtimeConnection>();

    private static IRenderedComponent<MudExDockItem>? Panel(IRenderedComponent<Pages.Chat> page, string id) =>
        page.FindComponents<MudExDockItem>().SingleOrDefault(i => i.Instance.Id == id);

    private static async Task OpenAsync(IRenderedComponent<Pages.Chat> page, Guid conversation)
    {
        await page.Find($"[data-conversation='{conversation}']").ClickAsync(new());
        page.WaitForAssertion(() => Panel(page, Pages.Chat.PanelId(conversation)).ShouldNotBeNull());
        // dockview reports the panel it added
        var layout = page.FindComponent<MudExDockLayout>().Instance;
        await page.InvokeAsync(() => layout.OnPanelAdded.InvokeAsync(Pages.Chat.PanelId(conversation)));
    }

    [Fact]
    public async Task The_list_and_every_open_chat_are_panels_a_new_chat_joins_the_tab_in_front_and_closing_the_last_brings_the_hint_back()
    {
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));

        var list = Panel(page, Pages.Chat.ListPanel)!.Instance;
        list.CanClose.ShouldBeFalse();
        list.Renderer.ShouldBe(DockRendererMode.Always);
        Panel(page, Pages.Chat.EmptyPanel).ShouldNotBeNull();
        page.Find("[data-testid='chat-empty']").TextContent.ShouldContain("Pick a chat or start a new one.");

        // the first chat joins the hint's tab, which then goes, so the list keeps its width
        await OpenAsync(page, _bobChat);
        Panel(page, Pages.Chat.PanelId(_bobChat))!.Instance.StackWith.ShouldBe(Pages.Chat.EmptyPanel);
        page.WaitForAssertion(() => Panel(page, Pages.Chat.EmptyPanel).ShouldBeNull());

        // the next one becomes a tab beside the chat in front
        await OpenAsync(page, LunchId);
        Panel(page, Pages.Chat.PanelId(LunchId))!.Instance.Title.ShouldBe("Lunch");
        Panel(page, Pages.Chat.PanelId(LunchId))!.Instance.StackWith.ShouldBe(Pages.Chat.PanelId(_bobChat));
        page.FindAll("[data-testid='chat-head']").Count.ShouldBe(2);
        page.FindAll("[data-testid='chat-popout']").Count.ShouldBe(2);
        page.Find($"[data-conversation='{LunchId}']").ClassList.ShouldContain("mud-selected-item");

        // tabs closed in the dock
        var layout = page.FindComponent<MudExDockLayout>().Instance;
        await page.InvokeAsync(() => layout.OnPanelRemoved.InvokeAsync(Pages.Chat.PanelId(LunchId)));
        page.WaitForAssertion(() => Panel(page, Pages.Chat.PanelId(LunchId)).ShouldBeNull());
        await page.InvokeAsync(() => layout.OnActiveChanged.InvokeAsync(Pages.Chat.PanelId(_bobChat)));
        page.Find($"[data-conversation='{_bobChat}']").ClassList.ShouldContain("mud-selected-item");
        Services.GetRequiredService<NavigationManager>().Uri.ShouldContain($"c={_bobChat}");

        await page.InvokeAsync(() => layout.OnPanelRemoved.InvokeAsync(Pages.Chat.PanelId(_bobChat)));
        page.WaitForAssertion(() => Panel(page, Pages.Chat.EmptyPanel).ShouldNotBeNull());
        page.FindAll("[data-testid='chat-head']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_chat_in_a_tab_behind_another_marks_nothing_read_shows_the_count_on_its_tab_and_catches_up_when_it_comes_to_the_front()
    {
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        await OpenAsync(page, _bobChat);
        await OpenAsync(page, LunchId);
        await page.InvokeAsync(() => page.Instance.ShownPanels([Pages.Chat.ListPanel, Pages.Chat.PanelId(LunchId)]));
        ChatApi.ClearReceivedCalls();

        Realtime.Push($"user:{Me}", ChatEvents.Message, ChatPageTests.Message(Bob, "<p>Behind you</p>", "Behind you") with { SentAt = DateTimeOffset.UtcNow.AddMinutes(1) });

        page.WaitForAssertion(() => page.Find($"[data-panel='{_bobChat}'] [data-testid='chat-messages']").TextContent.ShouldContain("Behind you"));
        page.WaitForAssertion(() => Panel(page, Pages.Chat.PanelId(_bobChat))!.Instance.Title.ShouldBe("Bob Builder (1)"));
        await ChatApi.DidNotReceive().MarkChatReadAsync(_bobChat, Arg.Any<CancellationToken>());

        await page.InvokeAsync(() => page.Instance.ShownPanels([Pages.Chat.ListPanel, Pages.Chat.PanelId(_bobChat)]));
        await WaitUntilAsync(() => ChatApi.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IChatApi.MarkChatReadAsync) && (Guid)c.GetArguments()[0]! == _bobChat));
    }

    [Fact]
    public async Task A_chat_pops_out_into_a_window_of_its_own_and_leaves_the_dock_a_blocked_window_keeps_it()
    {
        var module = JSInterop.SetupModule(ChatModule);
        module.Setup<bool>("popOut", _ => true).SetResult(true);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        await OpenAsync(page, _bobChat);

        await page.Find("[data-testid='chat-popout']").ClickAsync(new());

        var call = module.Invocations["popOut"].Single();
        call.Arguments[0].ShouldBe($"http://localhost/chat/app?c={_bobChat}&solo=1");
        call.Arguments[1].ShouldBe($"cw-chat-{_bobChat:N}");
        page.WaitForAssertion(() => Panel(page, Pages.Chat.PanelId(_bobChat)).ShouldBeNull());

        // the list's button opens the whole chat on its own
        await page.Find("[data-testid='chat-app']").ClickAsync(new());
        module.Invocations["popOut"].Last().Arguments[0].ShouldBe("http://localhost/chat/app");
        module.Invocations["popOut"].Last().Arguments[1].ShouldBe("cw-chat-app");
    }

    [Fact]
    public async Task A_window_the_browser_blocks_leaves_the_chat_where_it_is()
    {
        JSInterop.SetupModule(ChatModule).Setup<bool>("popOut", _ => true).SetResult(false);
        var snackbars = Render<MudSnackbarProvider>();
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        await OpenAsync(page, _bobChat);

        await page.Find("[data-testid='chat-popout']").ClickAsync(new());

        snackbars.WaitForAssertion(() => snackbars.Markup.ShouldContain("The window could not be opened. Allow pop-ups for this site."));
        Panel(page, Pages.Chat.PanelId(_bobChat)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_mini_chat_pops_out_into_a_window_of_its_own()
    {
        var module = JSInterop.SetupModule(ChatModule);
        module.Setup<bool>("popOut", _ => true).SetResult(true);
        var dock = Render<ChatDockHost>();
        var windows = Services.GetRequiredService<ChatDock>();
        dock.WaitForAssertion(() => windows.Available.ShouldBeTrue());
        await dock.InvokeAsync(() => windows.OpenAsync(_bobChat));
        dock.WaitForAssertion(() => dock.Find($"[data-window='{_bobChat}']"));

        await dock.Find("[data-testid='chat-window-popout']").ClickAsync(new());

        var call = module.Invocations["popOut"].Single();
        call.Arguments.ShouldBe([$"http://localhost/chat/app?c={_bobChat}&solo=1", $"cw-chat-{_bobChat:N}", 460, 700]);
        dock.WaitForAssertion(() => dock.FindAll($"[data-window='{_bobChat}']").ShouldBeEmpty());
    }

    [Fact]
    public async Task Without_the_page_of_the_chat_on_its_own_nothing_offers_a_window_of_its_own()
    {
        var options = new CoworkeeClientOptions();
        options.Pages.Disable("chat-app");
        Services.AddSingleton(options);
        foreach (var library in Navigation.LibraryPages.All)
        {
            Services.AddSingleton(library);
        }

        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        await OpenAsync(page, _bobChat);

        page.FindAll("[data-testid='chat-popout']").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-app']").ShouldBeEmpty();
        Services.GetRequiredService<ChatDock>().CanPopOut.ShouldBeFalse();
    }

    [Fact]
    public async Task On_a_phone_the_page_shows_the_list_or_one_chat_with_a_way_back()
    {
        var viewport = Substitute.For<IBrowserViewportService>();
        viewport.SubscribeAsync(Arg.Any<Guid>(), Arg.Any<Action<BrowserViewportEventArgs>>(), Arg.Any<ResizeOptions?>(), Arg.Any<bool>()).Returns(call =>
        {
            call.Arg<Action<BrowserViewportEventArgs>>()(new BrowserViewportEventArgs(Guid.Empty, new BrowserWindowSize { Width = 390, Height = 844 }, Breakpoint.Xs, true));
            return Task.CompletedTask;
        });
        Services.AddSingleton(viewport);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-dock-layout']").ShouldBeEmpty());
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        page.Find(".mud-grid").ClassList.ShouldContain("cw-chat-page");
        // a long chat scrolls inside the page height instead of growing the page
        page.Markup.ShouldContain(".cw-chat-page > .mud-grid-item { height: 100%; min-height: 0; }");

        await page.Find($"[data-conversation='{_bobChat}']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-testid='chat-title']").TextContent.ShouldBe("Bob Builder"));
        page.Find("[data-testid='chat-filter']").Closest(".mud-grid-item")!.ClassList.ShouldContain("d-none");
        page.FindAll("[data-testid='chat-popout']").ShouldBeEmpty();

        await page.Find("[data-testid='chat-back']").ClickAsync(new());
        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-title']").ShouldBeEmpty());
        page.Find("[data-testid='chat-filter']").Closest(".mud-grid-item")!.ClassList.ShouldNotContain("d-none");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_phone_starts_with_the_list_also_with_a_saved_arrangement(bool sizeKnownFirst)
    {
        JSInterop.Setup<string?>("localStorage.getItem", $"coworkee.chat.page.panels.{Me:N}").SetResult(SavedPanels(_bobChat, LunchId));
        Action<BrowserViewportEventArgs>? follow = null;
        var viewport = Substitute.For<IBrowserViewportService>();
        viewport.SubscribeAsync(Arg.Any<Guid>(), Arg.Any<Action<BrowserViewportEventArgs>>(), Arg.Any<ResizeOptions?>(), Arg.Any<bool>()).Returns(call =>
        {
            follow = call.Arg<Action<BrowserViewportEventArgs>>();
            if (sizeKnownFirst)
            {
                follow(new BrowserViewportEventArgs(Guid.Empty, new BrowserWindowSize { Width = 390, Height = 844 }, Breakpoint.Xs, true));
            }

            return Task.CompletedTask;
        });
        Services.AddSingleton(viewport);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        if (!sizeKnownFirst)
        {
            // the browser tells the size only after the saved panels were restored
            page.WaitForAssertion(() => page.FindAll("[data-testid='chat-head']").Count.ShouldBe(2));
            page.InvokeAsync(() => follow!(new BrowserViewportEventArgs(Guid.Empty, new BrowserWindowSize { Width = 390, Height = 844 }, Breakpoint.Xs, true)));
        }

        page.WaitForAssertion(() => page.FindAll("[data-testid='chat-dock-layout']").ShouldBeEmpty());
        page.FindAll("[data-testid='chat-title']").ShouldBeEmpty();
        page.Find("[data-testid='chat-filter']").Closest(".mud-grid-item")!.ClassList.ShouldNotContain("d-none");
    }

    [Fact]
    public void The_chat_on_its_own_leaves_out_the_navigation_and_the_page_header()
    {
        foreach (var library in Navigation.LibraryPages.All)
        {
            Services.AddSingleton(library);
        }

        var pages = Services.GetRequiredService<Navigation.CoworkeePages>();
        pages.Href(ChatDock.AppPath).ShouldBe("/chat/app");
        pages.Match("/chat/app")!.Page.Key.ShouldBe("chat-app");
        var page = Render<Pages.ChatApp>();

        Services.GetRequiredService<LayoutState>().Bare.ShouldBeTrue();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        page.FindAll("[data-testid='page-header']").ShouldBeEmpty();
        page.Find("[data-testid='chat-dock-layout']").ClassList.ShouldContain("cw-chat-standalone");
        page.FindAll("[data-testid='chat-app']").ShouldBeEmpty("it is on its own already");
    }

    [Fact]
    public void One_chat_on_its_own_shows_only_that_chat_without_mini_chat_or_another_window()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/chat/app?c={_bobChat}&solo=1");
        var page = Render<Pages.ChatApp>();

        page.WaitForAssertion(() => page.Find("[data-testid='chat-solo'] [data-testid='chat-title']").TextContent.ShouldBe("Bob Builder"));
        page.FindAll("[data-conversation]").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-to-dock']").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-popout']").ShouldBeEmpty();
        page.FindAll("[data-testid='chat-back']").ShouldBeEmpty();
    }

    [Fact]
    public void A_chat_on_its_own_closes_its_window_when_the_chat_is_hidden_in_another_tab()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/chat/app?c={_bobChat}&solo=1");
        var page = Render<Pages.ChatApp>();
        page.WaitForAssertion(() => page.Find("[data-testid='chat-solo'] [data-testid='chat-title']"));

        Realtime.Push($"user:{Me}", ChatEvents.Hidden, new ChatHiddenDto(_bobChat));

        page.WaitForAssertion(() => JSInterop.Invocations["close"].ShouldNotBeEmpty());
        page.FindAll("[data-testid='chat-title']").ShouldBeEmpty();
    }

    private string SavedPanels(params Guid[] chats)
    {
        // the list beside a group holding the chats as tabs, the last one in front
        var views = string.Join(',', chats.Select(c => $"\"{Pages.Chat.PanelId(c)}\""));
        var panels = string.Join(',', chats.Select(c => $"\"{Pages.Chat.PanelId(c)}\":{{\"id\":\"{Pages.Chat.PanelId(c)}\",\"title\":\"old (9)\"}}"));
        return $$"""
            {"grid":{"root":{"type":"branch","data":[
                {"type":"leaf","data":{"views":["{{Pages.Chat.ListPanel}}"],"activeView":"{{Pages.Chat.ListPanel}}","id":"1"},"size":300},
                {"type":"leaf","data":{"views":[{{views}}],"activeView":"{{Pages.Chat.PanelId(chats[^1])}}","id":"2"},"size":700}],"size":700},
              "width":1000,"height":700,"orientation":"HORIZONTAL"},
             "panels":{"{{Pages.Chat.ListPanel}}":{"id":"{{Pages.Chat.ListPanel}}","title":"Chats"},{{panels}}},"activeGroup":"2"}
            """;
    }

    [Fact]
    public async Task The_page_restores_its_saved_panels_without_the_chats_the_user_cannot_see_any_more_and_marks_only_the_tab_in_front_read()
    {
        var hidden = Guid.CreateVersion7();
        JSInterop.Setup<string?>("localStorage.getItem", $"coworkee.chat.page.panels.{Me:N}").SetResult(SavedPanels(_bobChat, hidden, LunchId));
        var page = Render<Pages.Chat>();

        page.WaitForAssertion(() => Panel(page, Pages.Chat.PanelId(LunchId)).ShouldNotBeNull());
        Panel(page, Pages.Chat.PanelId(_bobChat)).ShouldNotBeNull();
        // hidden, left or taken away: not on the list, so not back
        Panel(page, Pages.Chat.PanelId(hidden)).ShouldBeNull();
        Panel(page, Pages.Chat.EmptyPanel).ShouldBeNull();
        var saved = page.FindComponent<MudExDockLayout>().Instance.InitialLayoutJson;
        saved.ShouldContain(Pages.Chat.PanelId(_bobChat));
        saved.ShouldNotContain(hidden.ToString("N"));
        // the tab in front last time is the selected chat again
        page.Find($"[data-conversation='{LunchId}']").ClassList.ShouldContain("mud-selected-item");

        await page.InvokeAsync(() => page.Instance.ShownPanels([Pages.Chat.ListPanel, Pages.Chat.PanelId(LunchId)]));
        await WaitUntilAsync(() => ChatApi.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IChatApi.MarkChatReadAsync) && (Guid)c.GetArguments()[0]! == LunchId));
        await ChatApi.DidNotReceive().MarkChatReadAsync(_bobChat, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_chat_the_address_names_wins_over_the_tab_in_front_of_the_restored_arrangement()
    {
        JSInterop.Setup<string?>("localStorage.getItem", $"coworkee.chat.page.panels.{Me:N}").SetResult(SavedPanels(_bobChat, LunchId));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/chat?c={_bobChat}");
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => Panel(page, Pages.Chat.PanelId(LunchId)).ShouldNotBeNull());

        // Lunch was in front last time; the address names Bob, who stays selected (and the dock brings his tab to the front once it runs)
        page.Find($"[data-conversation='{_bobChat}']").ClassList.ShouldContain("mud-selected-item");
        page.Find($"[data-conversation='{LunchId}']").ClassList.ShouldNotContain("mud-selected-item");
        Services.GetRequiredService<NavigationManager>().Uri.ShouldContain($"c={_bobChat}");
    }

    [Fact]
    public void The_chat_app_keeps_an_arrangement_of_its_own_and_a_window_with_one_chat_none()
    {
        JSInterop.Setup<string?>("localStorage.getItem", $"coworkee.chat.app.panels.{Me:N}").SetResult(SavedPanels(LunchId));
        var app = Render<Pages.ChatApp>();
        app.WaitForAssertion(() => app.FindComponents<MudExDockItem>().Any(i => i.Instance.Id == Pages.Chat.PanelId(LunchId)).ShouldBeTrue());

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/chat/app?c={_bobChat}&solo=1");
        var solo = Render<Pages.ChatApp>();
        solo.WaitForAssertion(() => solo.Find("[data-testid='chat-solo'] [data-testid='chat-title']").TextContent.ShouldBe("Bob Builder"));
        JSInterop.Invocations["localStorage.getItem"].Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_page_tells_the_other_windows_which_chats_it_shows()
    {
        var module = JSInterop.SetupModule(ChatModule);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        page.WaitForAssertion(() => module.Invocations["presenceStart"].Single().Arguments.ShouldBe([$"coworkee.chat.presence.{Me:N}"]));
        await OpenAsync(page, _bobChat);
        await OpenAsync(page, LunchId);

        // only the tabs in front count
        await page.InvokeAsync(() => page.Instance.ShownPanels([Pages.Chat.ListPanel, Pages.Chat.PanelId(LunchId)]));
        page.WaitForAssertion(() => ((IEnumerable<Guid>)module.Invocations["presenceShow"].Last().Arguments[0]!).ShouldBe([LunchId]));
        await page.InvokeAsync(() => page.Instance.ShownPanels([Pages.Chat.ListPanel, Pages.Chat.PanelId(LunchId), Pages.Chat.PanelId(_bobChat)]));
        page.WaitForAssertion(() => ((IEnumerable<Guid>)module.Invocations["presenceShow"].Last().Arguments[0]!).ShouldBe(new[] { LunchId, _bobChat }.Order()));

        // a page that goes shows nothing any more
        await DisposeComponentsAsync();
        await WaitUntilAsync(() => !((IEnumerable<Guid>)module.Invocations["presenceShow"].Last().Arguments[0]!).Any());
    }

    [Fact]
    public async Task An_open_mini_chat_counts_as_shown_a_minimized_one_does_not()
    {
        var module = JSInterop.SetupModule(ChatModule);
        var dock = Render<ChatDockHost>();
        var windows = Services.GetRequiredService<ChatDock>();
        var presence = Services.GetRequiredService<ChatPresence>();
        dock.WaitForAssertion(() => windows.Available.ShouldBeTrue());
        await dock.InvokeAsync(() => presence.StartAsync(Me));

        await dock.InvokeAsync(() => windows.OpenAsync(_bobChat));
        presence.IsShownHere(_bobChat).ShouldBeTrue();
        dock.WaitForAssertion(() => ((IEnumerable<Guid>)module.Invocations["presenceShow"].Last().Arguments[0]!).ShouldBe([_bobChat]));

        await dock.InvokeAsync(() => windows.ToggleAsync(_bobChat));
        presence.IsShownHere(_bobChat).ShouldBeFalse();
        dock.WaitForAssertion(() => ((IEnumerable<Guid>)module.Invocations["presenceShow"].Last().Arguments[0]!).ShouldBeEmpty());

        // another window of the user shows it
        module.Setup<bool>("presenceElsewhere", _bobChat).SetResult(true);
        (await presence.IsShownAsync(_bobChat)).ShouldBeTrue();
        (await presence.IsShownAsync(LunchId)).ShouldBeFalse();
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
