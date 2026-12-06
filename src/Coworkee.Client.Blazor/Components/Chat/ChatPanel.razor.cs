using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// One open chat with its head and messages: members, search, rename and add people (admins of a free group chat), leave or hide, as mini chat
/// or in a window of its own. The chat page keeps <see cref="Chat"/> current and takes the chat away on <see cref="Gone"/>.
/// </summary>
public partial class ChatPanel
{
    private string? _search;
    private bool _searching;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private ChatDock Dock { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public ChatConversationDto Chat { get; set; } = null!;

    [Parameter] public Guid Me { get; set; }

    /// <summary>False while the chat is in a tab behind another: it marks nothing read until it shows.</summary>
    [Parameter] public bool Visible { get; set; } = true;

    /// <summary>Offers <i>Open as mini chat</i>; off where no mini chats are (the chat on its own).</summary>
    [Parameter] public bool ShowMiniChat { get; set; } = true;

    /// <summary>Shows the back arrow (one chat at a time on a phone).</summary>
    [Parameter] public EventCallback Back { get; set; }

    /// <summary>The chat opened in a window of its own; offered only when set.</summary>
    [Parameter] public EventCallback<Guid> PoppedOut { get; set; }

    /// <summary>The chat changed here (renamed, people added).</summary>
    [Parameter] public EventCallback<ChatConversationDto> Changed { get; set; }

    /// <summary>The user left or hid the chat.</summary>
    [Parameter] public EventCallback<Guid> Gone { get; set; }

    private bool IsOwner => Chat is { GroupId: null, IsGroup: true } && Chat.Members.Any(m => m.UserId == Me && m.IsOwner);

    private async Task PopOutAsync()
    {
        if (await Dock.PopOutAsync(Chat.Id))
        {
            await PoppedOut.InvokeAsync(Chat.Id);
        }
        else
        {
            Snackbar.Add(L["The window could not be opened. Allow pop-ups for this site."], Severity.Warning);
        }
    }

    private async Task RenameAsync()
    {
        var name = await Dialogs.PromptAsync(L["Rename"], L["Group name"], Chat.Name, L["Save"], L["Cancel"], canConfirm: n => !string.IsNullOrWhiteSpace(n));
        if (!string.IsNullOrWhiteSpace(name))
        {
            await Snackbar.RunAsync(async () => await Changed.InvokeAsync(await Api.RenameAsync(Chat.Id, name.Trim())));
        }
    }

    private async Task AddMembersAsync()
    {
        if (await Dialogs.PickPeopleAsync(L["Add people"], multiple: true, exclude: [.. Chat.Members.Select(m => m.UserId)]) is { } pick)
        {
            await Snackbar.RunAsync(async () => await Changed.InvokeAsync(await Api.AddMembersAsync(Chat.Id, pick.UserIds)));
        }
    }

    private Task MembersAsync() => Dialogs.ShowChatMembersAsync(Chat.Name, Chat, Me);

    private async Task LeaveAsync()
    {
        var chat = Chat;
        if (await Dialogs.ConfirmAsync(L["Leave group"], L["Leave {0}? You will no longer see its messages.", chat.Name], L["Leave"], L["Cancel"], Icons.Material.Outlined.Logout)
            && await Snackbar.RunAsync(() => Api.RemoveMemberAsync(chat.Id, Me)))
        {
            await Gone.InvokeAsync(chat.Id);
        }
    }

    // a direct chat comes back with the next message, the chat of a group when someone mentions the user; both when he opens it again
    private async Task HideAsync()
    {
        var chat = Chat;
        if (await Snackbar.RunAsync(() => Api.HideAsync(chat.Id)))
        {
            await Gone.InvokeAsync(chat.Id);
            Snackbar.Add(chat.IsGroup ? L["Hidden until someone mentions you."] : L["Hidden until the next message."], Severity.Info);
        }
    }

    private void ToggleSearch()
    {
        _searching = !_searching;
        _search = null;
    }

    private void Search(string? text) => _search = text;
}
