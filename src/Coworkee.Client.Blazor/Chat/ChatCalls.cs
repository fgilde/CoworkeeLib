using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Realtime;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Chat;

/// <summary>
/// The calls of the user in this window: which chats have a call running (from <see cref="ChatEvents.Call"/>, over what the lists loaded), the call
/// ringing for him, and the one call this window is in (LiveKit in <c>calls.js</c>). <see cref="Components.Chat.ChatCallHost"/> shows the ring and the
/// stage; the chat page, its panels and the mini chats show and join running calls.
/// </summary>
public sealed class ChatCalls(IChatCallApi api, IChatApi chats, RealtimeClient realtime, IJSRuntime js) : IAsyncDisposable
{
    /// <summary>
    /// How long a call rings, and how long the one who started it waits for an answer before it ends as missed; the server's
    /// <see cref="ChatCallStatusDto.RingTimeout"/> once known (the server ends it then too, also with the caller's window closed).
    /// </summary>
    public static TimeSpan RingFor { get; set; } = TimeSpan.FromSeconds(45);

    private TimeSpan? _ringTimeout;

    private TimeSpan Ring => _ringTimeout ?? RingFor;

    private readonly Dictionary<Guid, ChatCallDto> _calls = [];
    // when this window first heard of each call, by its own clock: the ring lasts RingFor from there, whatever the server's clock says
    private readonly Dictionary<Guid, DateTimeOffset> _heard = [];
    private Task? _starting;
    private IAsyncDisposable? _subscription;
    private Task<bool>? _available;
    private DotNetObjectReference<ChatCalls>? _self;
    private IJSObjectReference? _module;
    private IJSObjectReference? _call;
    private CancellationTokenSource? _unanswered;
    private Guid _me;

    /// <summary>Something changed: a call started, changed or ended, the ring, or the call of this window.</summary>
    public event Action? Changed;

    /// <summary>The call of this window, while it is in one.</summary>
    public ChatCallSession? Active { get; private set; }

    /// <summary>What LiveKit says of the call of this window: connection, own devices, the participants and who speaks.</summary>
    public ChatCallMedia? Media { get; private set; }

    /// <summary>The call ringing for the user (someone else started it, he is not in it and did not decline), at most one.</summary>
    public ChatCallDto? Ringing { get; private set; }

    /// <summary>A problem to show once (device refused, call lost, moved to another window); the host clears it after showing it.</summary>
    public string? Problem { get; set; }

    /// <summary>A call this window started ended without an answer: nobody answered, the other one declined or does not want to be disturbed.</summary>
    public ChatCallOutcome? Outcome { get; private set; }

    private ChatCallSession? _closedUnanswered;

    /// <summary>Closes <see cref="Outcome"/>.</summary>
    public void DismissOutcome()
    {
        Outcome = null;
        Changed?.Invoke();
    }

    /// <summary>Follows the calls of the user; once per window, later calls (also those while the first still runs) wait for the first.</summary>
    public Task StartAsync(Guid userId) => userId == Guid.Empty ? Task.CompletedTask : _starting ??= FollowAsync(userId);

    private async Task FollowAsync(Guid userId)
    {
        _me = userId;
        _subscription = await realtime.SubscribeAsync(RealtimeTopics.User(userId), envelope =>
        {
            if (envelope.Type == ChatEvents.Call && envelope.Payload.Deserialize<ChatCallDto>(JsonSerializerOptions.Web) is { } call)
            {
                Receive(call);
            }

            return Task.CompletedTask;
        });

        // a call that rings or runs already when the window opens (events of it came before): what the chats say, unless an event was faster
        try
        {
            foreach (var running in (await chats.GetChatsAsync() ?? []).Select(c => c.Call).OfType<ChatCallDto>().Where(c => !_calls.ContainsKey(c.ConversationId)))
            {
                // loaded, not live: it started when the server says, so a call running for minutes does not ring as new
                _heard.TryAdd(running.Id, running.StartedAt);
                Receive(running);
            }
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
        }
    }

    /// <summary>Calls can be started here (asked once per window).</summary>
    public async Task<bool> AvailableAsync()
    {
        try
        {
            return await (_available ??= LoadAvailableAsync());
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            _available = null;
            return false;
        }
    }

    private async Task<bool> LoadAvailableAsync()
    {
        var status = await api.GetStatusAsync();
        _ringTimeout = status.RingTimeout;
        return status.Available;
    }

    /// <summary>
    /// The call running in the chat: the latest event wins over <paramref name="loaded"/>, which a list or panel loaded before, unless that is a
    /// newer call (loaded after the last event).
    /// </summary>
    public ChatCallDto? Running(Guid conversationId, ChatCallDto? loaded)
    {
        var latest = _calls.TryGetValue(conversationId, out var known) && (loaded is null || known.StartedAt >= loaded.StartedAt) ? known : loaded;
        return latest?.EndedAt is null ? latest : null;
    }

    /// <summary>This window is in the call of the chat.</summary>
    public bool IsIn(Guid conversationId) => Active?.ConversationId == conversationId;

    /// <summary>The user is in <paramref name="call"/>, but in another window (or one he reloaded): joining here moves the call here.</summary>
    public bool IsInElsewhere(ChatCallDto call) => !IsIn(call.ConversationId) && call.Participants.Contains(_me);

    /// <summary>
    /// Starts the call of the chat or joins the running one, in this window; a call of another chat is left first. A call this window starts and that
    /// rings ends as missed when nobody answers within <see cref="RingFor"/>; <see cref="Outcome"/> tells why (<paramref name="direct"/>: a direct chat,
    /// whose other member is named there).
    /// </summary>
    public async Task JoinAsync(Guid conversationId, string title, bool video, bool direct)
    {
        if (IsIn(conversationId))
        {
            return;
        }

        if (Active is not null)
        {
            await LeaveAsync();
        }

        Outcome = null;
        var token = await api.JoinAsync(conversationId, video);
        Receive(token.Call);
        // over at once: the other one does not want to be disturbed
        if (token.Call.EndedAt is not null)
        {
            Outcome = Ended(token.Call, title, direct);
            Changed?.Invoke();
            return;
        }

        Active = new ChatCallSession(conversationId, title, token.Call.StartedBy == _me && token.Call.Rings) { Direct = direct, Video = video };
        Media = null;
        Changed?.Invoke();
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/calls.js");
            _self ??= DotNetObjectReference.Create(this);
            _call = await _module.InvokeAsync<IJSObjectReference>("join", null, _self, token.Url, token.Token, video);
        }
        catch (JSException)
        {
            Active = null;
            await TryAsync(() => api.LeaveAsync(conversationId));
            Changed?.Invoke();
            throw;
        }

        if (Active.Unanswered)
        {
            WaitForAnswer(conversationId);
        }
    }

    /// <summary><see cref="JoinAsync"/> for a button: a refusal of the server or a failed connection shows as snackbar.</summary>
    public static async Task<bool> TryJoinAsync(ChatCalls calls, MudBlazor.ISnackbar snackbar, Localization.CoworkeeLocalizer l, Guid conversationId, string title, bool video, bool direct)
    {
        try
        {
            await calls.JoinAsync(conversationId, title, video, direct);
            return true;
        }
        catch (ApiException exception)
        {
            snackbar.Add(SnackbarApiExtensions.Describe(exception), MudBlazor.Severity.Error);
        }
        catch (Exception exception) when (exception is JSException or HttpRequestException)
        {
            snackbar.Add(l["The call could not be connected."], MudBlazor.Severity.Error);
        }

        return false;
    }

    /// <summary>Leaves the call of this window.</summary>
    public async Task LeaveAsync()
    {
        if (Active is not { } active)
        {
            return;
        }

        Active = null;
        Media = null;
        _unanswered?.Cancel();
        Changed?.Invoke();
        if (_call is { } call)
        {
            _call = null;
            await TryJsAsync(() => call.InvokeVoidAsync("leave").AsTask());
            await TryJsAsync(() => call.DisposeAsync().AsTask());
        }

        await TryAsync(() => api.LeaveAsync(active.ConversationId));
    }

    /// <summary>Declines the ring: it stops in every window of the user.</summary>
    public async Task DeclineAsync()
    {
        if (Ringing is not { } call)
        {
            return;
        }

        Ringing = null;
        Changed?.Invoke();
        await TryAsync(() => api.DeclineAsync(call.ConversationId));
    }

    /// <summary>Stops ringing here without declining (the ring timed out, or the user only closed it).</summary>
    public void Dismiss()
    {
        Ringing = null;
        Changed?.Invoke();
    }

    /// <summary>Microphone, camera or screen sharing (<c>microphone</c>, <c>camera</c>, <c>screen</c>) of the call of this window on or off.</summary>
    public Task SetAsync(string source, bool on) => _call is { } call ? TryJsAsync(() => call.InvokeVoidAsync("set", source, on).AsTask()) : Task.CompletedTask;

    /// <summary>The microphones, cameras and speakers of the browser, the active ones marked.</summary>
    public async Task<IReadOnlyList<ChatCallDevice>> DevicesAsync() =>
        _call is { } call ? await call.InvokeAsync<ChatCallDevice[]>("devices") : [];

    public Task SwitchDeviceAsync(string kind, string id) => _call is { } call ? TryJsAsync(() => call.InvokeVoidAsync("switchDevice", kind, id).AsTask()) : Task.CompletedTask;

    /// <summary>Starts the others' audio where the browser waited for a click.</summary>
    public Task StartAudioAsync() => _call is { } call ? TryJsAsync(() => call.InvokeVoidAsync("startAudio").AsTask()) : Task.CompletedTask;

    /// <summary>Puts every video into its tile; the stage calls it after each render.</summary>
    public Task SyncAsync() => _call is { } call ? TryJsAsync(() => call.InvokeVoidAsync("sync").AsTask()) : Task.CompletedTask;

    /// <summary>The ring tone on or off.</summary>
    public async Task RingAsync(bool on)
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/calls.js");
            await _module.InvokeVoidAsync("ring", on);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException)
        {
        }
    }

    /// <summary>A short falling tone: a call this window started ended unanswered.</summary>
    public async Task EndToneAsync()
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/calls.js");
            await _module.InvokeVoidAsync("endTone");
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException)
        {
        }
    }

    public async Task FullscreenAsync(Microsoft.AspNetCore.Components.ElementReference element, bool on)
    {
        if (_module is { } module)
        {
            await TryJsAsync(() => module.InvokeVoidAsync("fullscreen", element, on).AsTask());
        }
    }

    [JSInvokable]
    public void CallChanged(ChatCallMedia media)
    {
        if (Active is null)
        {
            return;
        }

        Media = media;
        Changed?.Invoke();
    }

    /// <param name="why"><c>elsewhere</c> (the user joined in another window), <c>removed</c> (the server took him out), <c>left</c> or <c>lost</c>.</param>
    [JSInvokable]
    public async Task CallEnded(string why)
    {
        if (Active is not { } active)
        {
            return;
        }

        _call = null;
        Active = null;
        Media = null;
        _unanswered?.Cancel();
        // the room closes when the server ends the call, often before its message arrives: that message still tells the caller why
        _closedUnanswered = active.Unanswered ? active : null;
        Problem = why switch
        {
            "elsewhere" => "The call continues in another window.",
            "removed" => "You are no longer in this call.",
            "lost" => "The connection to the call was lost.",
            _ => null,
        };
        Changed?.Invoke();
        // the other window is in the call now: telling the server would take him out; who was removed is out already
        if (why is not ("elsewhere" or "removed"))
        {
            await TryAsync(() => api.LeaveAsync(active.ConversationId));
        }
    }

    [JSInvokable]
    public void CallProblem(string source, string error)
    {
        Problem = (source, error) switch
        {
            ("microphone" or "audioinput", "NotAllowedError") => "The browser does not allow the microphone. Allow it in the address bar.",
            ("camera" or "videoinput", "NotAllowedError") => "The browser does not allow the camera. Allow it in the address bar.",
            ("microphone" or "audioinput", "NotFoundError") => "No microphone found.",
            ("camera" or "videoinput", "NotFoundError") => "No camera found.",
            ("screen", _) => "The screen could not be shared.",
            _ => "The device could not be used.",
        };
        Changed?.Invoke();
    }

    private void Receive(ChatCallDto call)
    {
        _calls[call.ConversationId] = call;
        var now = DateTimeOffset.UtcNow;
        var heard = _heard.TryAdd(call.Id, now) ? now : _heard[call.Id];
        var left = Ring - (now - heard);
        var ringsMe = call is { Rings: true, EndedAt: null } && call.StartedBy != _me && !call.Participants.Contains(_me) && !call.Declined.Contains(_me)
                      && call.Busy?.Contains(_me) != true && left > TimeSpan.Zero && !IsIn(call.ConversationId);
        if (ringsMe)
        {
            if (Ringing?.Id != call.Id)
            {
                StopRingingLater(call.Id, left);
            }

            Ringing = call;
        }
        else if (Ringing?.ConversationId == call.ConversationId)
        {
            Ringing = null;
        }

        if (call.EndedAt is not null && _closedUnanswered is { } closed && closed.ConversationId == call.ConversationId)
        {
            _closedUnanswered = null;
            if (!call.Answered)
            {
                Outcome = Ended(call, closed.Title, closed.Direct);
            }
        }

        // the other side declined or hung up before answering, or nobody answered in time: the call is over here too
        if (call.EndedAt is not null && Active is { } active && active.ConversationId == call.ConversationId)
        {
            if (active.Unanswered && !call.Answered)
            {
                Outcome = Ended(call, active.Title, active.Direct);
            }

            _ = LeaveAsync();
        }

        Changed?.Invoke();
    }

    private void StopRingingLater(Guid callId, TimeSpan after) =>
        _ = Task.Delay(after).ContinueWith(_ =>
        {
            if (Ringing?.Id == callId)
            {
                Dismiss();
            }
        }, TaskScheduler.Default);

    // a call nobody answers ends as missed: on time here while the window is open (the server's job may come up to a poll later)
    private void WaitForAnswer(Guid conversationId)
    {
        _unanswered?.Cancel();
        var waiting = _unanswered = new CancellationTokenSource();
        _ = Task.Delay(Ring, waiting.Token).ContinueWith(async _ =>
        {
            if (!waiting.IsCancellationRequested && Active is { } active && active.ConversationId == conversationId && Running(conversationId, null) is { Answered: false } call)
            {
                Outcome = Ended(call, active.Title, active.Direct);
                await LeaveAsync();
            }
        }, TaskScheduler.Default);
    }

    // why a call this window started ended unanswered; in a direct chat the other member is named
    private ChatCallOutcome Ended(ChatCallDto call, string title, bool direct)
    {
        var reason = !direct ? ChatCallOutcomeReason.NoAnswer
            : call.Busy?.Any(id => id != _me) == true ? ChatCallOutcomeReason.Busy
            : call.Declined.Any(id => id != _me) ? ChatCallOutcomeReason.Declined
            : ChatCallOutcomeReason.NoAnswer;
        return new ChatCallOutcome(call.ConversationId, title, call.Video, direct, reason);
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
        }
    }

    private static async Task TryJsAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or ObjectDisposedException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _unanswered?.Cancel();
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }

        if (_call is not null)
        {
            await TryJsAsync(() => _call.InvokeVoidAsync("leave").AsTask());
        }

        _self?.Dispose();
    }
}

/// <summary>The call of this window: its chat, the title to show and whether this window started it and it rings (it waits for an answer).</summary>
public sealed record ChatCallSession(Guid ConversationId, string Title, bool Unanswered)
{
    /// <summary>The chat is a direct one.</summary>
    public bool Direct { get; init; }

    /// <summary>Joined with the camera on.</summary>
    public bool Video { get; init; }
}

/// <summary>A call this window started that ended without an answer: what the caller is shown (call again, write a message).</summary>
/// <param name="Title">The chat's title: the other member's name in a direct chat.</param>
public sealed record ChatCallOutcome(Guid ConversationId, string Title, bool Video, bool Direct, ChatCallOutcomeReason Reason);

public enum ChatCallOutcomeReason
{
    /// <summary>Nobody answered within the ring timeout.</summary>
    NoAnswer,

    /// <summary>The other member of a direct chat declined.</summary>
    Declined,

    /// <summary>The other member of a direct chat does not want to be disturbed: it did not ring.</summary>
    Busy,
}

/// <summary>What LiveKit reports of the call of this window.</summary>
/// <param name="Connection">LiveKit's connection state: <c>connecting</c>, <c>connected</c>, <c>reconnecting</c>, ...</param>
/// <param name="CanPlayAudio">False while the browser waits for a click before it plays the others.</param>
public sealed record ChatCallMedia(string Connection, bool CanPlayAudio, bool Microphone, bool Camera, bool Screen, IReadOnlyList<ChatCallPeer> Participants);

/// <summary>Someone in the call as LiveKit sees him; <see cref="Identity"/> is his user id.</summary>
public sealed record ChatCallPeer(string Identity, string Name, bool Local, bool Microphone, bool Camera, bool Screen, bool Speaking, string? Quality)
{
    public Guid? UserId => Guid.TryParse(Identity, out var id) ? id : null;
}

/// <param name="Kind"><c>audioinput</c>, <c>videoinput</c> or <c>audiooutput</c>.</param>
public sealed record ChatCallDevice(string Kind, string Id, string Label, bool Active);
