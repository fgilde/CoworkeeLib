using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Chat;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// All chats of the user: direct chats, free group chats and the chats of his groups with unread counts, one open with its members, search and
/// group settings. A new message updates the list in place; renamed or changed chats and changed group memberships reload it.
/// </summary>
public partial class Chat : IAsyncDisposable
{
    /// <summary>How long the list waits for more membership changes (a group import sends many) before it reloads.</summary>
    internal static TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(1);

    private List<ChatConversationDto> _chats = [];
    private ChatConversationDto? _chat;
    private string? _filter;
    private string? _search;
    private bool _searching;
    private bool _mayCreateGroups;
    private Guid _me;
    private IAsyncDisposable? _subscription;
    private IAsyncDisposable? _groups;
    private CancellationTokenSource? _pending;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private ChatDock Dock { get; set; } = null!;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    /// <summary>The chat to open, e.g. from a notification.</summary>
    [SupplyParameterFromQuery(Name = "c")] public Guid? Conversation { get; set; }

    /// <summary>The person whose direct chat to open; it is created on first use.</summary>
    [SupplyParameterFromQuery(Name = "with")] public Guid? With { get; set; }

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    private List<ChatConversationDto> Chats =>
        string.IsNullOrWhiteSpace(_filter) ? _chats : [.. _chats.Where(c => c.Name.Contains(_filter, StringComparison.CurrentCultureIgnoreCase))];

    private bool IsOwner => _chat is { GroupId: null, IsGroup: true } && _chat.Members.Any(m => m.UserId == _me && m.IsOwner);

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (ClientUser.From(user).TryGetUserId(out _me))
        {
            _subscription = await Realtime.SubscribeAsync(RealtimeTopics.User(_me), envelope => InvokeAsync(() => ReceiveAsync(envelope)));
            // joining or leaving a group, a renamed or moved group and the sub-group setting change which chats of groups the user is in
            _groups = await Realtime.SubscribeAsync(RealtimeTopics.TenantPermissions, _ => InvokeAsync(ReloadSoon));
        }

        _mayCreateGroups = await Permissions.HasAsync(ChatPermissions.CreateGroups);
        await Snackbar.RunAsync(LoadAsync);
    }

    protected override async Task OnParametersSetAsync()
    {
        if (With is { } with && Partner(_chat) != with)
        {
            await Snackbar.RunAsync(async () => await ShowAsync(await Api.OpenDirectAsync(with)));
        }
        else if (Conversation is { } id && _chat?.Id != id)
        {
            await Snackbar.RunAsync(async () => await ShowAsync(_chats.FirstOrDefault(c => c.Id == id) ?? await Api.GetChatAsync(id)));
        }
    }

    public async ValueTask DisposeAsync()
    {
        _pending?.Cancel();
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }

        if (_groups is not null)
        {
            await _groups.DisposeAsync();
        }
    }

    private Guid? Partner(ChatConversationDto? chat) => chat is { IsGroup: false } ? chat.Members.FirstOrDefault(m => m.UserId != _me)?.UserId : null;

    // the chat of a group lists no members (they follow the group): the user is in it as long as the server sends it
    private bool IsIn(ChatConversationDto chat) => chat.GroupId is not null || chat.Members.Any(m => m.UserId == _me);

    private async Task LoadAsync()
    {
        _chats = [.. await Api.GetChatsAsync()];
        _chat = _chat is null ? null : _chats.FirstOrDefault(c => c.Id == _chat.Id) ?? _chat;
    }

    private Task SelectAsync(ChatConversationDto chat)
    {
        Nav.NavigateTo(Nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["c"] = chat.Id, ["with"] = null }), replace: true);
        return ShowAsync(chat);
    }

    private void Back()
    {
        _chat = null;
        Nav.NavigateTo(Nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["c"] = null, ["with"] = null }), replace: true);
    }

    private async Task ShowAsync(ChatConversationDto chat)
    {
        _chat = chat;
        _search = null;
        _searching = false;
        if (_chats.All(c => c.Id != chat.Id))
        {
            await LoadAsync();
        }

        StateHasChanged();
    }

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

    private async Task RenameAsync()
    {
        var name = await Dialogs.PromptAsync(L["Rename"], L["Group name"], _chat!.Name, L["Save"], L["Cancel"], canConfirm: n => !string.IsNullOrWhiteSpace(n));
        if (!string.IsNullOrWhiteSpace(name))
        {
            await Snackbar.RunAsync(async () => _chat = await Api.RenameAsync(_chat.Id, name.Trim()));
        }
    }

    private async Task AddMembersAsync()
    {
        if (await Dialogs.PickPeopleAsync(L["Add people"], multiple: true, exclude: [.. _chat!.Members.Select(m => m.UserId)]) is { } pick)
        {
            await Snackbar.RunAsync(async () => _chat = await Api.AddMembersAsync(_chat.Id, pick.UserIds));
        }
    }

    private Task MembersAsync() => Dialogs.ShowChatMembersAsync(_chat!.Name, _chat, _me);

    private async Task LeaveAsync()
    {
        if (await Dialogs.ConfirmAsync(L["Leave group"], L["Leave {0}? You will no longer see its messages.", _chat!.Name], L["Leave"], L["Cancel"], Icons.Material.Outlined.Logout)
            && await Snackbar.RunAsync(() => Api.RemoveMemberAsync(_chat.Id, _me)))
        {
            _chat = null;
            await Snackbar.RunAsync(LoadAsync);
        }
    }

    // a direct chat comes back with the next message, the chat of a group when someone mentions the user; both when he opens it again
    private async Task HideAsync()
    {
        var chat = _chat!;
        if (await Snackbar.RunAsync(() => Api.HideAsync(chat.Id)))
        {
            Drop(chat.Id);
            Snackbar.Add(chat.IsGroup ? L["Hidden until someone mentions you."] : L["Hidden until the next message."], Severity.Info);
        }
    }

    // the chat left the list: hidden here or in another tab
    private void Drop(Guid conversationId)
    {
        _chats.RemoveAll(c => c.Id == conversationId);
        if (_chat?.Id == conversationId)
        {
            Back();
        }
    }

    private void ToggleSearch()
    {
        _searching = !_searching;
        _search = null;
    }

    private void SearchAsync(string? text) => _search = text;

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
                // the user left the group whose chat is open
                if (_chat is { GroupId: not null } && _chats.All(c => c.Id != _chat.Id))
                {
                    _chat = null;
                    StateHasChanged();
                }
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

    // a message of a listed chat moves it up in place: in the chat of a big group every member gets every message, so no reload per message
    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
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
                if (changed.Id == _chat?.Id)
                {
                    _chat = IsIn(changed) ? changed : null;
                }

                await ReloadAsync();
                break;
            case ChatEvents.Hidden when envelope.Payload.Deserialize<ChatHiddenDto>(JsonSerializerOptions.Web) is { } hidden:
                Drop(hidden.ConversationId);
                StateHasChanged();
                break;
            case ChatEvents.Message or ChatEvents.Read:
                // a chat the list does not show yet
                await ReloadAsync();
                break;
        }
    }
}
