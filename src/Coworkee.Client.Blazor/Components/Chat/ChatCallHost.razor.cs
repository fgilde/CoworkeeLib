using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.People;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// Shows the ring of an incoming call (accept, accept with video, decline; a soft tone while it rings) and the stage of the call this window is in.
/// <see cref="CoworkeeLayout"/> renders it on every page, the chat app included; an own layout places it once, e.g. next to <c>ChatDockHost</c>.
/// Renders nothing for users who cannot call.
/// </summary>
public partial class ChatCallHost : IDisposable
{
    private bool _enabled;
    private bool _ringing;
    private Guid? _ringFor;
    private string? _caller;
    private ChatConversationDto? _ringChat;

    [Inject] private ChatCalls Calls { get; set; } = null!;

    [Inject] private IChatApi Chats { get; set; } = null!;

    [Inject] private UserCards Cards { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (!ClientUser.From(user).TryGetUserId(out var me) || !await Calls.AvailableAsync())
        {
            return;
        }

        _enabled = true;
        Calls.Changed += Refresh;
        await Calls.StartAsync(me);
    }

    public void Dispose()
    {
        Calls.Changed -= Refresh;
        // the host goes (sign-out, another layout) while it rings: the tone must not go on without its card
        if (_ringing)
        {
            _ringing = false;
            _ = Calls.RingAsync(false);
        }
    }

    private void Refresh() => _ = InvokeAsync(async () =>
    {
        if (Calls.Problem is { } problem)
        {
            Calls.Problem = null;
            Snackbar.Add(L[problem], Severity.Warning);
        }

        await LoadRingAsync();
        StateHasChanged();
    });

    // who calls and in which chat: the chat's name for a group, the caller's for a direct chat
    private async Task LoadRingAsync()
    {
        if (Calls.Ringing is not { } ring || _ringFor == ring.ConversationId)
        {
            return;
        }

        _ringFor = ring.ConversationId;
        (_caller, _ringChat) = (null, null);
        _caller = (await Cards.GetAsync(ring.StartedBy))?.Name ?? L["Someone"];
        try
        {
            _ringChat = await Chats.GetChatAsync(ring.ConversationId);
        }
        catch (Exception exception) when (exception is Api.ApiException or HttpRequestException)
        {
        }
    }

    private string RingText(ChatCallDto ring) =>
        _ringChat is { IsGroup: true } chat ? L["Call in {0}", chat.Name]
        : ring.Video ? L["Incoming video call"] : L["Incoming call"];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var ringing = _enabled && Calls.Ringing is not null;
        if (ringing != _ringing)
        {
            _ringing = ringing;
            if (!ringing)
            {
                _ringFor = null;
            }

            await Calls.RingAsync(ringing);
        }
    }

    private async Task AcceptAsync(ChatCallDto ring, bool video)
    {
        var title = _ringChat?.Name ?? _caller ?? L["Call"];
        var direct = _ringChat is null or { IsGroup: false };
        Calls.Dismiss();
        await ChatCalls.TryJoinAsync(Calls, Snackbar, L, ring.ConversationId, title, video, direct);
    }

    private Task DeclineAsync() => Calls.DeclineAsync();
}
