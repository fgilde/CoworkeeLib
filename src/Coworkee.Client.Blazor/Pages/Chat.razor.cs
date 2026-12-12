using System.Text.Json;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Chat;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Extensions;
using MudBlazor.Extensions.Components;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// All chats of the user: direct chats, free group chats and the chats of his groups with unread counts. On wide screens the list and every open
/// chat are panels of a dock (side by side, as tabs, each also in a window of its own); on phones the list or one chat. A new message updates the
/// list in place; renamed or changed chats and changed group memberships reload it. <see cref="Standalone"/> is the chat on its own (/chat/app),
/// with <c>?solo=1</c> only the chat of <c>?c=</c>.
/// </summary>
public partial class Chat : IAsyncDisposable
{
    internal const string ListPanel = "chat-list";
    internal const int ListWidth = 340;
    internal const string EmptyPanel = "chat-none";
    private const string PanelPrefix = "chat-";
    // AI chats share the prefix of chats: chat.js keeps every arrangement with a chat in it
    private const string AiPanelPrefix = "chat-ai-";

    /// <summary>How long the list waits for more membership changes (a group import sends many) before it reloads.</summary>
    internal static TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How long the open chats wait for the dock's script before they show without it.</summary>
    internal static TimeSpan DockWait { get; set; } = TimeSpan.FromSeconds(10);

    private readonly Guid _viewport = Guid.NewGuid();
    private readonly List<Guid> _open = [];
    private readonly Dictionary<Guid, ChatConversationDto> _details = [];
    private readonly Dictionary<Guid, string> _titles = [];
    private readonly Dictionary<Guid, AiSessionDto> _aiDetails = [];
    private List<ChatConversationDto> _chats = [];
    private List<AiSessionDto> _aiChats = [];
    // the AI chat opened with "New AI chat" before its first message creates it (with this id); it is on no list
    private Guid? _aiDraft;
    private bool _aiAvailable;
    private Guid? _active;
    private string? _filter;
    private bool _mayCreateGroups;
    private bool _loading = true;
    private Guid _me;
    private IAsyncDisposable? _subscription;
    private IAsyncDisposable? _groups;
    private CancellationTokenSource? _pending;

    // the dock: shown on wide screens, ready once dockview runs (chats added before would land beside it), the panel a new chat joins as tab
    private bool _wide = true;
    private bool _settled;
    private bool _dockReady;
    private ChatPanelLayout? _restore;
    private readonly HashSet<Guid> _restored = [];
    private bool _placeholder = true;
    private string? _stackWith;
    private HashSet<string>? _shown;
    private MudExDockLayout? _layout;
    private MudExDockLayout? _watched;
    private IJSObjectReference? _module;
    private DotNetObjectReference<Chat>? _self;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private ChatDock Dock { get; set; } = null!;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IBrowserViewportService Viewport { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private PwaService Pwa { get; set; } = null!;

    [Inject] private ChatPresence Presence { get; set; } = null!;

    [Inject] private ChatCalls Calls { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private Ai.AssistantSurface Surface { get; set; } = null!;

    private IDisposable? _record;

    // read_page knows "this one": the chat in front (an AI chat is a session of the assistant, no chat record)
    protected override void OnInitialized() => _record = Surface.ShowRecord("Chats", () => AiChat(_active) is null ? _active?.ToString() : null);

    /// <summary>The chat to open, e.g. from a notification.</summary>
    [SupplyParameterFromQuery(Name = "c")]
    [System.ComponentModel.Description("Id of the conversation to open")]
    public Guid? Conversation { get; set; }

    /// <summary>The person whose direct chat to open; it is created on first use.</summary>
    [SupplyParameterFromQuery(Name = "with")]
    [System.ComponentModel.Description("Id of the user whose direct chat to open; it is created on first use")]
    public Guid? With { get; set; }

    /// <summary>The AI chat (a conversation of the assistant) to open.</summary>
    [SupplyParameterFromQuery(Name = "ai")]
    [System.ComponentModel.Description("Id of the AI chat to open")]
    public Guid? AiConversation { get; set; }

    /// <summary>"1": only the chat of <see cref="Conversation"/>, in a window of its own (needs <see cref="Standalone"/>).</summary>
    [SupplyParameterFromQuery(Name = "solo")] public string? SoloQuery { get; set; }

    /// <summary>The chat on its own without page header (the layout leaves out its navigation): fills the window, offers installing it as an app.</summary>
    [Parameter] public bool Standalone { get; set; }

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    private bool Solo => Standalone && SoloQuery == "1" && (Conversation is not null || With is not null || AiConversation is not null);

    private string StandaloneTitle => !Solo ? L["Chat"] : AiChat(_active) is { } ai ? ChatAiPanel.TitleOf(ai, L) : Details(_active)?.Name ?? L["Chat"];

    private List<ChatConversationDto> Chats =>
        string.IsNullOrWhiteSpace(_filter) ? _chats : [.. _chats.Where(c => c.Name.Contains(_filter, StringComparison.CurrentCultureIgnoreCase))];

    // chats and AI chats in one list, the latest first
    private List<ChatListEntry> Entries =>
    [
        .. Chats.Select(c => new ChatListEntry(c, null, c.LastAt))
            .Concat(_aiChats.Where(a => string.IsNullOrWhiteSpace(_filter) || ChatAiPanel.TitleOf(a, L).Contains(_filter, StringComparison.CurrentCultureIgnoreCase))
                .Select(a => new ChatListEntry(null, a, a.UpdatedAt)))
            .OrderByDescending(e => e.At ?? DateTimeOffset.MinValue),
    ];

    /// <summary>One line of the list: a chat or an AI chat.</summary>
    public sealed record ChatListEntry(ChatConversationDto? Chat, AiSessionDto? Ai, DateTimeOffset? At);

    internal static string PanelId(Guid conversationId) => PanelPrefix + conversationId.ToString("N");

    internal static string AiPanelId(Guid sessionId) => AiPanelPrefix + sessionId.ToString("N");

    // the panel of an open chat or AI chat
    private string PanelOf(Guid id) => _aiDetails.ContainsKey(id) ? AiPanelId(id) : PanelId(id);

    private static Guid? ConversationOf(string? panelId) =>
        panelId is not null && panelId.StartsWith(PanelPrefix, StringComparison.Ordinal) && Guid.TryParseExact(panelId[PanelPrefix.Length..], "N", out var id) ? id : null;

    private static Guid? AiOf(string? panelId) =>
        panelId is not null && panelId.StartsWith(AiPanelPrefix, StringComparison.Ordinal) && Guid.TryParseExact(panelId[AiPanelPrefix.Length..], "N", out var id) ? id : null;

    // an AI chat that is open or on the list
    private AiSessionDto? AiChat(Guid? id) => id is { } key ? _aiChats.FirstOrDefault(a => a.Id == key) ?? _aiDetails.GetValueOrDefault(key) : null;

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (ClientUser.From(user).TryGetUserId(out _me))
        {
            _subscription = await Realtime.SubscribeAsync(RealtimeTopics.User(_me), envelope => InvokeAsync(() => ReceiveAsync(envelope)));
            // joining or leaving a group, a renamed or moved group and the sub-group setting change which chats of groups the user is in
            _groups = await Realtime.SubscribeAsync(RealtimeTopics.TenantPermissions, _ => InvokeAsync(ReloadSoon));
        }

        Pwa.Changed += Refresh;
        // the list shows which chats have a call running
        Calls.Changed += Refresh;
        await Calls.StartAsync(_me);
        _mayCreateGroups = await Permissions.HasAsync(ChatPermissions.CreateGroups);
        await Snackbar.RunAsync(LoadAsync);
        // the AI chats are there when the assistant is configured and the user may use it
        if (Services.GetService<IAssistantApi>() is { } ai)
        {
            try
            {
                _aiAvailable = (await ai.GetStatusAsync())?.Available == true;
                await LoadAiAsync();
            }
            catch (Exception exception) when (exception is ApiException or HttpRequestException)
            {
                _aiAvailable = false;
            }
        }

        // the arrangement belongs to the dock; a phone starts with the list
        if (!Solo && _wide)
        {
            await RestoreAsync();
        }

        // the dock starts once it knows its saved arrangement: dockview builds it from the chats rendered with it
        _settled = true;
        if (_me != Guid.Empty)
        {
            await Presence.StartAsync(_me);
        }
    }

    // the panels of the last visit, without the chats the user cannot see any more (hidden, left, taken out): they are not on the list
    private async Task RestoreAsync()
    {
        string? json = null;
        try
        {
            json = await JS.InvokeAsync<string?>("localStorage.getItem", LayoutKey);
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
        }

        if (ChatPanelLayout.Restore(json, ListPanel, id => (AiOf(id) is { } ai && _aiChats.Any(a => a.Id == ai)) || (ConversationOf(id) is { } chat && _chats.Any(c => c.Id == chat)))
            is not { } layout)
        {
            return;
        }

        _restore = layout;
        foreach (var panel in layout.Panels)
        {
            if (AiOf(panel) is { } ai)
            {
                _aiDetails[ai] = _aiChats.First(a => a.Id == ai);
            }
            else if (ConversationOf(panel) is { } chat)
            {
                _details[chat] = _chats.First(c => c.Id == chat);
            }
            else
            {
                continue;
            }

            var id = AiOf(panel) ?? ConversationOf(panel)!.Value;
            _open.Add(id);
            _restored.Add(id);
            // the saved tab titles are old (unread counts): the first look at the dock sets them again
            _titles[id] = string.Empty;
        }

        _placeholder = false;
        // nothing counts as in front (and is marked read) before the dock says which tabs are
        _shown = [];
        _active = (AiOf(layout.Active) ?? ConversationOf(layout.Active)) is { } active && _open.Contains(active) ? active : _open[^1];
    }

    protected override async Task OnParametersSetAsync()
    {
        if (With is { } with && Partner(Details(_active)) != with)
        {
            await Snackbar.RunAsync(async () => await ShowAsync(await Api.OpenDirectAsync(with)));
        }
        else if (Conversation is { } id && _active != id)
        {
            await Snackbar.RunAsync(async () => await ShowAsync(_chats.FirstOrDefault(c => c.Id == id) ?? await Api.GetChatAsync(id)));
        }
        else if (AiConversation is { } ai && _active != ai && AiChat(ai) is { } session)
        {
            await ShowAiAsync(session);
        }

        _loading = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && !Solo)
        {
            await Viewport.SubscribeAsync(_viewport, FollowViewport, new MudBlazor.Services.ResizeOptions { NotifyOnBreakpointOnly = true }, fireImmediately: true);
        }

        if (_layout is { } layout && layout != _watched)
        {
            _watched = layout;
            _ = WatchAsync(layout);
        }

        await RetitleAsync();
        await Presence.ShowAsync(OnScreen());
    }

    public async ValueTask DisposeAsync()
    {
        _record?.Dispose();
        _pending?.Cancel();
        Pwa.Changed -= Refresh;
        Calls.Changed -= Refresh;
        await Presence.ShowAsync([]);
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }

        if (_groups is not null)
        {
            await _groups.DisposeAsync();
        }

        try
        {
            await Viewport.UnsubscribeAsync(_viewport);
            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }

        _self?.Dispose();
    }

    /// <summary>Called by chat.js with the panels on screen: the front tab of every group of the dock.</summary>
    [JSInvokable]
    public Task ShownPanels(string[] ids) => InvokeAsync(() =>
    {
        _shown = [.. ids];
        StateHasChanged();
    });

    private Guid? Partner(ChatConversationDto? chat) => chat is { IsGroup: false } ? chat.Members.FirstOrDefault(m => m.UserId != _me)?.UserId : null;

    // the chat of a group lists no members (they follow the group): the user is in it as long as the server sends it
    private bool IsIn(ChatConversationDto chat) => chat.GroupId is not null || chat.Members.Any(m => m.UserId == _me);

    // the list knows the latest name; a chat opened by a link may not be on it (hidden)
    private ChatConversationDto? Details(Guid? id) => id is { } key ? _chats.FirstOrDefault(c => c.Id == key) ?? _details.GetValueOrDefault(key) : null;

    private bool IsShown(Guid id) => _shown is null || _shown.Contains(PanelOf(id));

    // a chat joins the dock once dockview runs, a saved one with it
    private bool InDock(Guid id) => _dockReady || _restored.Contains(id);

    // the chats this window shows: the panels in front, or the one chat on a phone and in a window of its own
    private IEnumerable<Guid> OnScreen() =>
        Solo || !_wide ? Details(_active) is { } chat ? [chat.Id] : [] : _open.Where(id => InDock(id) && IsShown(id) && Details(id) is not null);

    // the page and the chat app keep their own arrangement: their windows differ in size
    private string LayoutKey => $"coworkee.chat.{(Standalone ? "app" : "page")}.panels.{_me:N}";

    private string TabTitle(ChatConversationDto chat) =>
        _chats.FirstOrDefault(c => c.Id == chat.Id)?.Unread is > 0 and var unread ? $"{chat.Name} ({unread})" : chat.Name;

    // the tab of an open chat or AI chat
    private string TitleOf(Guid id) => AiChat(id) is { } ai ? "✨ " + ChatAiPanel.TitleOf(ai, L) : Details(id) is { } chat ? TabTitle(chat) : string.Empty;

    private void Refresh() => InvokeAsync(StateHasChanged);

    private void FollowViewport(BrowserViewportEventArgs args)
    {
        // an unknown window size (no browser to measure) counts as wide
        var wide = args.Breakpoint is not (Breakpoint.Xs or Breakpoint.Sm) || !(args.BrowserWindowSize?.Width > 0);
        if (wide == _wide)
        {
            return;
        }

        _wide = wide;
        if (wide)
        {
            // a new dock: it shows the chats once its script runs
            _dockReady = false;
            _placeholder = true;
            _shown = null;
            _titles.Clear();
            _restore = null;
            _restored.Clear();
        }
        else if (_active is { } active && (_restore is null || Conversation == active))
        {
            // one chat at a time: the one in front (a phone starts with the list, not with the front tab of a saved arrangement)
            _open.RemoveAll(id => id != active);
        }
        else
        {
            _open.Clear();
            _active = null;
        }

        InvokeAsync(StateHasChanged);
    }

    // dockview loads on its own after the layout rendered; chats added before it runs would not join the tab of the placeholder
    private async Task WatchAsync(MudExDockLayout layout)
    {
        var watched = false;
        try
        {
            var created = layout.WaitReferenceCreatedAsync();
            if (await Task.WhenAny(created, Task.Delay(DockWait)) == created && await created is { } reference)
            {
                _module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/chat.js");
                _self ??= DotNetObjectReference.Create(this);
                if (await _module.InvokeAsync<bool>("watchDock", reference, _self, ListPanel, ListWidth, LayoutKey, _restore is not null))
                {
                    // the address names the chat to show, also when the saved arrangement had another one in front
                    if (_restore is not null && _active is { } active && _open.Contains(active))
                    {
                        await layout.ActivatePanelAsync(PanelOf(active));
                    }

                    watched = true;
                }
            }
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or TaskCanceledException)
        {
        }

        if (layout == _layout)
        {
            _dockReady = true;
            if (!watched && _shown is { Count: 0 })
            {
                // nobody tells which tabs of the saved arrangement are in front: the one the page has in front is
                _shown = _active is { } front ? [PanelOf(front)] : null;
            }

            await InvokeAsync(StateHasChanged);
        }
    }

    // dockview takes a tab's title once; a renamed chat or new unread messages change it there
    private async Task RetitleAsync()
    {
        if (!_dockReady || _module is null || _layout?.JsReference is not { } reference)
        {
            return;
        }

        foreach (var id in _open)
        {
            var title = TitleOf(id);
            if (title.Length == 0)
            {
                continue;
            }

            // a panel seen for the first time may already carry an older title (an AI chat named by its first answer): set it, once dockview has it
            if (!_titles.TryGetValue(id, out var shown) || shown != title)
            {
                try
                {
                    if (!await _module.InvokeAsync<bool>("retitle", reference, PanelOf(id), title))
                    {
                        continue;
                    }
                }
                catch (JSException)
                {
                }
            }

            _titles[id] = title;
        }
    }

    private async Task LoadAsync() => _chats = [.. await Api.GetChatsAsync()];

    private async Task LoadAiAsync()
    {
        if (_aiAvailable && Services.GetService<IAssistantApi>() is { } ai)
        {
            _aiChats = [.. await ai.GetSessionsAsync(null)];
        }
    }

    private Task SelectAsync(ChatConversationDto chat)
    {
        Navigate(chat.Id);
        return ShowAsync(chat);
    }

    private void Navigate(Guid? conversationId) =>
        Nav.NavigateTo(Nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["c"] = conversationId, ["with"] = null, ["ai"] = null }), replace: true);

    private void NavigateAi(Guid sessionId) =>
        Nav.NavigateTo(Nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["c"] = null, ["with"] = null, ["ai"] = sessionId }), replace: true);

    private Task SelectAiAsync(AiSessionDto session)
    {
        NavigateAi(session.Id);
        return ShowAiAsync(session);
    }

    // as ShowAsync, for an AI chat
    private async Task ShowAiAsync(AiSessionDto session)
    {
        _aiDetails[session.Id] = session;
        if (!_wide || Solo)
        {
            _open.Clear();
        }

        if (!_open.Contains(session.Id))
        {
            _stackWith = _placeholder ? EmptyPanel : _active is { } active && _open.Contains(active) ? PanelOf(active) : null;
            _open.Add(session.Id);
        }
        else if (_wide && _dockReady && _layout?.JsReference is not null)
        {
            await _layout.ActivatePanelAsync(AiPanelId(session.Id));
        }

        _active = session.Id;
        StateHasChanged();
    }

    private async Task NewAiChatAsync()
    {
        if (Services.GetService<IAssistantApi>() is null)
        {
            return;
        }

        // one draft at a time: "New AI chat" again brings it to the front
        var draft = AiChat(_aiDraft) ?? new AiSessionDto(Guid.CreateVersion7(), ChatAiPanel.NewTitle, DateTimeOffset.Now);
        _aiDraft = draft.Id;
        await ShowAiAsync(draft);
    }

    // renamed here, or a new title after the first answer
    private void UpdateAi(AiSessionDto session)
    {
        // the first message created the draft
        if (_aiDraft == session.Id)
        {
            _aiDraft = null;
        }

        _aiDetails[session.Id] = session;
        var index = _aiChats.FindIndex(a => a.Id == session.Id);
        if (index >= 0)
        {
            _aiChats[index] = session;
        }
        else
        {
            _aiChats.Insert(0, session);
        }
    }

    // deleted here or in another tab
    private async Task DropAi(Guid sessionId)
    {
        var solo = Solo;
        _aiChats.RemoveAll(a => a.Id == sessionId);
        _aiDetails.Remove(sessionId);
        Remove(sessionId);
        if (solo)
        {
            await CloseWindowAsync();
        }
    }

    private void Back()
    {
        if (_active is { } active)
        {
            _open.Remove(active);
            if (_aiDraft == active)
            {
                _aiDraft = null;
                _aiDetails.Remove(active);
            }
        }

        _active = null;
        Navigate(null);
    }

    // opens the chat as panel (a tab beside the chat in front) or brings its panel to the front; on a phone it replaces the open one
    private async Task ShowAsync(ChatConversationDto chat)
    {
        _details[chat.Id] = chat;
        if (_chats.All(c => c.Id != chat.Id))
        {
            await LoadAsync();
        }

        if (!_wide || Solo)
        {
            _open.Clear();
        }

        if (!_open.Contains(chat.Id))
        {
            _stackWith = _placeholder ? EmptyPanel : _active is { } active && _open.Contains(active) ? PanelOf(active) : null;
            _open.Add(chat.Id);
        }
        else if (_wide && _dockReady && _layout?.JsReference is not null)
        {
            await _layout.ActivatePanelAsync(PanelId(chat.Id));
        }

        _active = chat.Id;
        StateHasChanged();
    }

    private Task PanelAdded(string id)
    {
        // the first chat joined the placeholder's tab, which may go now without the dock giving its room to the list
        if (_placeholder && (ConversationOf(id) is not null || AiOf(id) is not null))
        {
            _placeholder = false;
        }

        return Task.CompletedTask;
    }

    // a tab closed in the dock
    private void PanelRemoved(string id)
    {
        if ((AiOf(id) ?? ConversationOf(id)) is { } conversation)
        {
            Remove(conversation);
        }
    }

    private void PanelActivated(string? id)
    {
        // a restored arrangement brings its own front tab while it builds; the address wins (the dock is told once it runs)
        if (_dockReady && AiOf(id) is { } ai && ai != _active && _open.Contains(ai))
        {
            _active = ai;
            NavigateAi(ai);
        }
        else if (_dockReady && ConversationOf(id) is { } conversation && conversation != _active && _open.Contains(conversation))
        {
            _active = conversation;
            Navigate(conversation);
        }
    }

    // the chat moved to a window of its own
    private void Close(Guid conversationId) => Remove(conversationId);

    private void Remove(Guid conversationId)
    {
        // a draft closed before its first message is gone
        if (_aiDraft == conversationId)
        {
            _aiDraft = null;
            _aiDetails.Remove(conversationId);
        }

        _titles.Remove(conversationId);
        if (_open.Remove(conversationId) && _open.Count == 0)
        {
            _placeholder = true;
        }

        if (_active == conversationId)
        {
            // the dock brings another tab to the front and says so; a window of its own keeps its address
            _active = null;
            if (!Solo)
            {
                Navigate(null);
            }
        }
    }

    private void Update(ChatConversationDto chat)
    {
        _details[chat.Id] = chat;
        var index = _chats.FindIndex(c => c.Id == chat.Id);
        if (index >= 0)
        {
            _chats[index] = chat;
        }
    }

    private async Task PopOutAllAsync()
    {
        if (!await Dock.PopOutAsync())
        {
            Snackbar.Add(L["The window could not be opened. Allow pop-ups for this site."], Severity.Warning);
        }
    }

    private Task InstallAsync() => Pwa.InstallAsync();

    private async Task NewChatAsync()
    {
        if (await Dialogs.PickPeopleAsync(L["Chat with…"]) is { UserIds: [var userId] })
        {
            await Snackbar.RunAsync(async () => await SelectAsync(await Api.OpenDirectAsync(userId)));
        }
    }

    private async Task GroupChatAsync()
    {
        if (await Dialogs.PickChatGroupAsync(L["Chat of a group"]) is { } group)
        {
            await Snackbar.RunAsync(async () => await SelectAsync(await Api.OpenGroupChatAsync(group.GroupId)));
        }
    }

    private async Task NewGroupAsync()
    {
        if (await Dialogs.PickPeopleAsync(L["New group"], multiple: true, askName: true) is { Name: { Length: > 0 } name } pick)
        {
            await Snackbar.RunAsync(async () => await SelectAsync(await Api.CreateGroupAsync(name, pick.UserIds)));
        }
    }

    // the chat left the list: left or hidden here or in another tab; a window of its own has nothing left to show and closes
    private async Task Drop(Guid conversationId)
    {
        var solo = Solo;
        _chats.RemoveAll(c => c.Id == conversationId);
        _details.Remove(conversationId);
        Remove(conversationId);
        if (solo)
        {
            await CloseWindowAsync();
        }
    }

    private async Task CloseWindowAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("close");
        }
        catch (JSException)
        {
        }
    }

    private void ReloadSoon()
    {
        _pending?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        _ = InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(Settle, pending.Token);
                await ReloadAsync();
                // the user left groups whose chats are open
                foreach (var id in _open.Where(id => _details.GetValueOrDefault(id) is { GroupId: not null } && _chats.All(c => c.Id != id)).ToList())
                {
                    _details.Remove(id);
                    Remove(id);
                }

                StateHasChanged();
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private async Task ReloadAsync()
    {
        try
        {
            await LoadAsync();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
        }

        StateHasChanged();
    }

    private async Task ReceiveAiAsync(EntityChangedPayload change)
    {
        try
        {
            await LoadAiAsync();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            return;
        }

        // the draft's first message created it (in this tab or, with the same id, nowhere else)
        if (_aiDraft is { } draft && _aiChats.Any(a => a.Id == draft))
        {
            _aiDraft = null;
        }

        if (Guid.TryParse(change.EntityId, out var id) && _aiDetails.ContainsKey(id))
        {
            if (_aiChats.FirstOrDefault(a => a.Id == id) is { } session)
            {
                _aiDetails[id] = session;
            }
            else if (change.IsDeleted)
            {
                await DropAi(id);
            }
        }

        StateHasChanged();
    }

    // a message of a listed chat moves it up in place: in the chat of a big group every member gets every message, so no reload per message
    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
        // an AI chat started, answered, renamed or deleted here or in another tab
        if (EntityChangedPayload.From(envelope) is { EntityType: "AiChatSession" } change)
        {
            await ReceiveAiAsync(change);
            return;
        }

        switch (envelope.Type)
        {
            case ChatEvents.Message when envelope.Payload.Deserialize<ChatMessageDto>(JsonSerializerOptions.Web) is { } message
                                         && _chats.FindIndex(c => c.Id == message.ConversationId) is var index and >= 0:
                var chat = _chats[index];
                var fresh = message.EditedAt is null && !message.Deleted && message.Reactions.Count == 0 && message.SentAt >= (chat.LastAt ?? DateTimeOffset.MinValue);
                if (fresh)
                {
                    _chats.RemoveAt(index);
                    _chats.Insert(0, chat with
                    {
                        LastMessage = message.Text,
                        LastCall = message.Call,
                        LastAt = message.SentAt,
                        Unread = message.FromUserId == _me ? 0 : chat.Unread + 1,
                    });
                }
                else if (message.Deleted && chat.LastAt == message.SentAt)
                {
                    await ReloadAsync();
                    return;
                }

                StateHasChanged();
                break;
            case ChatEvents.Read when envelope.Payload.Deserialize<ChatReadDto>(JsonSerializerOptions.Web) is { } read
                                      && _chats.FindIndex(c => c.Id == read.ConversationId) is var position and >= 0:
                if (read.ReaderId == _me)
                {
                    _chats[position] = _chats[position] with { Unread = 0 };
                    StateHasChanged();
                }

                break;
            case ChatEvents.Conversation when envelope.Payload.Deserialize<ChatConversationDto>(JsonSerializerOptions.Web) is { } changed:
                if (_details.ContainsKey(changed.Id))
                {
                    if (IsIn(changed))
                    {
                        _details[changed.Id] = changed;
                    }
                    else
                    {
                        // taken out of the chat
                        _details.Remove(changed.Id);
                        Remove(changed.Id);
                    }
                }

                await ReloadAsync();
                break;
            case ChatEvents.Hidden when envelope.Payload.Deserialize<ChatHiddenDto>(JsonSerializerOptions.Web) is { } hidden:
                await Drop(hidden.ConversationId);
                StateHasChanged();
                break;
            case ChatEvents.Message or ChatEvents.Read:
                // a chat the list does not show yet
                await ReloadAsync();
                break;
        }
    }
}
