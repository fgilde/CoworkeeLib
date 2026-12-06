using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// The assistant window: conversations on the left, the open one (<see cref="AssistantConversation"/>) on the right. Conversations live on the server,
/// so other tabs follow along through the realtime hub.
/// </summary>
public partial class AssistantWindow : IAsyncDisposable
{
    private static readonly (AssistantSize Size, string Icon, string Title)[] Sizes =
    [
        (AssistantSize.Small, Icons.Material.Outlined.CropPortrait, "Small"),
        (AssistantSize.Large, Icons.Material.Outlined.CropLandscape, "Large"),
        (AssistantSize.Full, Icons.Material.Outlined.Fullscreen, "Full screen"),
    ];

    private readonly CancellationTokenSource _closed = new();
    private IReadOnlyList<AiSessionDto> _sessions = [];
    private AiSessionDto? _session;
    private AssistantConversation? _conversation;
    private string? _search;
    private string? _draft;
    private bool _busy;
    private bool _showSessions;
    private IAsyncDisposable? _subscription;

    [Inject] private IAssistantApi Api { get; set; } = null!;

    [Inject] private AssistantState State { get; set; } = null!;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    // the small window shows the list over the chat when asked for, the larger ones beside it unless hidden
    private bool SessionsVisible => State.Size == AssistantSize.Small ? _showSessions : !_showSessions;

    protected override async Task OnInitializedAsync()
    {
        _draft = State.TakeDraft();
        State.Changed += TakeDraft;
        await LoadSessionsAsync();
        if (_sessions.Count > 0)
        {
            _session = _sessions[0];
        }

        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (ClientUser.From(user).TryGetUserId(out var me))
        {
            _subscription = await Realtime.SubscribeAsync(RealtimeTopics.User(me), envelope => InvokeAsync(() => ReceiveAsync(envelope)));
        }
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (_draft is { } draft && _conversation is not null)
        {
            _draft = null;
            _conversation.SetInput(draft);
        }
    }

    public async ValueTask DisposeAsync()
    {
        State.Changed -= TakeDraft;
        await _closed.CancelAsync();
        _closed.Dispose();
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }
    }

    // the window may already be open when the palette hands over a question
    private void TakeDraft()
    {
        if (State.TakeDraft() is { } draft)
        {
            _draft = draft;
            InvokeAsync(StateHasChanged);
        }
    }

    private void Key(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            State.Close();
        }
    }

    // the conversation follows its own changes; the list follows every conversation, and a deleted one closes here
    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
        if (EntityChangedPayload.From(envelope) is not { EntityType: "AiChatSession" } change || _busy)
        {
            return;
        }

        await LoadSessionsAsync();
        if (change.IsDeleted && _session?.Id.ToString() == change.EntityId)
        {
            NewSession();
        }

        StateHasChanged();
    }

    private void NewSession()
    {
        _session = null;
        _showSessions = State.Size != AssistantSize.Small && _showSessions;
    }

    private async Task SessionChangedAsync(AiSessionDto session)
    {
        _session = session;
        await LoadSessionsAsync();
    }

    private async Task SearchAsync(string? search)
    {
        _search = search;
        await LoadSessionsAsync();
    }

    private async Task LoadSessionsAsync()
    {
        await Snackbar.RunAsync(async () => _sessions = await Api.GetSessionsAsync(_search, _closed.Token));
    }

    private void Select(AiSessionDto session)
    {
        _session = session;
        if (State.Size == AssistantSize.Small)
        {
            _showSessions = false;
        }
    }

    private async Task RenameAsync((AiSessionDto Session, string Title) rename)
    {
        if (await Snackbar.RunAsync(() => Api.RenameSessionAsync(rename.Session.Id, rename.Title, _closed.Token)))
        {
            _session = _session?.Id == rename.Session.Id ? _session with { Title = rename.Title } : _session;
            await LoadSessionsAsync();
        }
    }

    private async Task DeleteAsync(AiSessionDto session)
    {
        if (!await Dialogs.ConfirmAsync(L["Delete conversation"], L["Delete {0}? This cannot be undone.", session.Title], L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever))
        {
            return;
        }

        if (await Snackbar.RunAsync(() => Api.DeleteSessionAsync(session.Id, _closed.Token)))
        {
            if (_session?.Id == session.Id)
            {
                NewSession();
            }

            await LoadSessionsAsync();
        }
    }
}
