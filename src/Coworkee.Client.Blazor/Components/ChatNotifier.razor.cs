using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.People;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// A new chat message shows a snackbar that opens the chat as mini chat, unless that chat is on screen already, in this window or in another
/// visible window of the user (<see cref="ChatPresence"/>) or the user does not want to be disturbed (<see cref="Presence.DoNotDisturb"/>); the
/// navigation shows the unread count on "/chat", live in every tab.
/// </summary>
public partial class ChatNotifier : IAsyncDisposable
{
    private const int Preview = 80;
    private const string ChatHref = "/chat";
    private IAsyncDisposable? _subscription;
    private IAsyncDisposable? _groups;
    private CancellationTokenSource? _pending;
    private Guid _me;
    private int _unread;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private UserCards Cards { get; set; } = null!;

    [Inject] private IChatApi Chat { get; set; } = null!;

    [Inject] private Navigation.NavigationBadges Badges { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private ChatDock Dock { get; set; } = null!;

    [Inject] private ChatPresence Presence { get; set; } = null!;

    [Inject] private Presence Status { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (ClientUser.From(user).TryGetUserId(out _me) && await Permissions.HasAsync(ChatPermissions.Use))
        {
            _subscription = await Realtime.SubscribeAsync(RealtimeTopics.User(_me), envelope => InvokeAsync(() => ReceiveAsync(envelope)));
            // joining or leaving a group brings or takes the unread messages of its chat
            _groups = await Realtime.SubscribeAsync(RealtimeTopics.TenantPermissions, _ => InvokeAsync(CountSoon));
            await CountAsync();
            await Presence.StartAsync(_me);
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

    private void CountSoon()
    {
        _pending?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        _ = InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(Pages.Chat.Settle, pending.Token);
                await CountAsync();
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private async Task CountAsync()
    {
        try
        {
            Show(await Chat.GetUnreadCountAsync());
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
        }
    }

    private void Show(int unread)
    {
        _unread = unread;
        Badges.Set(Links.Href(ChatHref)!, unread);
    }

    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
        // hiding a chat marks it read
        if ((envelope.Type == ChatEvents.Read && envelope.Payload.Deserialize<ChatReadDto>(JsonSerializerOptions.Web)?.ReaderId == _me) || envelope.Type == ChatEvents.Hidden)
        {
            await CountAsync();
            return;
        }

        if (envelope.Type != ChatEvents.Message || envelope.Payload.Deserialize<ChatMessageDto>(JsonSerializerOptions.Web) is not { } message || message.FromUserId == _me)
        {
            return;
        }

        // a new message counts up here, not with a request: in the chat of a big group every member gets every message; a deletion asks again
        if (message.Deleted)
        {
            await CountAsync();
            return;
        }

        // a new message, not an edit or reaction of an older one
        if (message.EditedAt is not null || message.Reactions.Count > 0)
        {
            return;
        }

        Show(_unread + 1);
        // do not disturb: counted, no pop-up
        if (Status.DoNotDisturb || DateTimeOffset.UtcNow - message.SentAt > TimeSpan.FromMinutes(1) || IsOpenHere(message.ConversationId)
            || await Presence.IsShownAsync(message.ConversationId))
        {
            return;
        }

        var name = message.FromUserId == ChatAi.UserId ? L["Assistant"] : (await Cards.GetAsync(message.FromUserId))?.Name ?? L["Someone"];
        var text = message.Call is { } call ? ChatCallText.Of(call, L) : message.Text.Length > Preview ? message.Text[..Preview] + "…" : message.Text;
        Snackbar.Add(L["{0}: {1}", name, text], Severity.Info, options =>
        {
            options.Action = L["Open chat"];
            options.ActionColor = Color.Primary;
            options.OnClick = _ => Dock.OpenAsync(message.ConversationId);
        });
    }

    // the chat page reports what it shows once it rendered; its address already names the chat in front
    private bool IsOpenHere(Guid conversationId)
    {
        var uri = new Uri(Nav.Uri);
        return Dock.IsOpen(conversationId) || (uri.AbsolutePath.TrimEnd('/').EndsWith("/chat", StringComparison.OrdinalIgnoreCase)
            && uri.Query.Contains($"c={conversationId}", StringComparison.OrdinalIgnoreCase));
    }
}
