using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Chat;

/// <summary>
/// Which chats the user sees right now, in this window and in his other windows of the same browser (chat page, mini chats, windows of their own,
/// the chat app). The windows tell each other over a <c>BroadcastChannel</c> per user; a window that is hidden (minimised, tab in the background)
/// or closed counts as showing nothing. <see cref="Components.ChatNotifier"/> stays quiet for a chat that is on screen somewhere.
/// </summary>
public sealed class ChatPresence(IJSRuntime js, ChatDock dock) : IAsyncDisposable
{
    private Task<IJSObjectReference?>? _module;
    private HashSet<Guid> _page = [];
    private string? _published;

    /// <summary>Joins the windows of this user; once per window, later calls do nothing.</summary>
    public async Task StartAsync(Guid userId)
    {
        if (_module is not null)
        {
            await _module;
            return;
        }

        _module = ImportAsync($"coworkee.chat.presence.{userId:N}");
        dock.Changed += Changed;
        await PublishAsync();
    }

    /// <summary>The chats the chat page shows in this window (its panels in front, or the one chat on a phone or in a window of its own).</summary>
    public Task ShowAsync(IEnumerable<Guid> conversationIds)
    {
        _page = [.. conversationIds];
        return PublishAsync();
    }

    /// <summary>The chat is on screen in this window: on the chat page or as an open mini chat.</summary>
    public bool IsShownHere(Guid conversationId) => _page.Contains(conversationId) || (dock.Available && dock.IsOpen(conversationId));

    /// <summary>The chat is on screen here or in another visible window of the user.</summary>
    public async Task<bool> IsShownAsync(Guid conversationId)
    {
        if (IsShownHere(conversationId))
        {
            return true;
        }

        try
        {
            return _module is not null && await _module is { } module && await module.InvokeAsync<bool>("presenceElsewhere", conversationId);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        dock.Changed -= Changed;
        if (_module is not null && await _module is { } module)
        {
            try
            {
                await module.InvokeVoidAsync("presenceStop");
                await module.DisposeAsync();
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException)
            {
            }
        }
    }

    private void Changed() => _ = PublishAsync();

    private async Task<IJSObjectReference?> ImportAsync(string channel)
    {
        try
        {
            if (await js.InvokeAsync<IJSObjectReference?>("import", "./_content/Coworkee.Client.Blazor/chat.js") is not { } module)
            {
                return null;
            }

            await module.InvokeAsync<bool>("presenceStart", channel);
            return module;
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException)
        {
            return null;
        }
    }

    // only what changed goes out: the page reports after every render
    private async Task PublishAsync()
    {
        if (_module is null || await _module is not { } module)
        {
            return;
        }

        var shown = _page.Concat(dock.Available ? dock.Windows.Where(w => !w.Minimized).Select(w => w.ConversationId) : []).Distinct().Order().ToList();
        var key = string.Join('|', shown);
        if (key == _published)
        {
            return;
        }

        _published = key;
        try
        {
            await module.InvokeVoidAsync("presenceShow", shown);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
        }
    }
}
