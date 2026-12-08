using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Realtime;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.People;

/// <summary>
/// Who of the tenant is online and with which status, loaded once and kept live; <see cref="Changed"/> names the user whose status changed (also when a
/// chosen status ends). <see cref="StartAsync"/> follows the own status: the menu (<see cref="Mine"/>), the away state after idle time in all windows of
/// the browser, and the end of a chosen status.
/// </summary>
public sealed class Presence(ICoworkeeApi api, RealtimeClient realtime, IJSRuntime js) : IAsyncDisposable
{
    private readonly Dictionary<Guid, CancellationTokenSource> _ends = [];
    private Task<Dictionary<Guid, PresenceDto>>? _people;
    private Task<UserStatusSetupDto?>? _setup;
    private IAsyncDisposable? _subscription;
    private DotNetObjectReference<Presence>? _self;
    private IJSObjectReference? _module;
    private CancellationTokenSource? _mineEnds;
    private Guid _me;
    private bool? _idle;

    public event Action<Guid>? Changed;

    /// <summary>The own status changed (chosen here, in another window, or ended).</summary>
    public event Action? MineChanged;

    /// <summary>The own status as chosen, also while appearing offline; null until <see cref="StartAsync"/> loaded it.</summary>
    public PresenceDto? Mine { get; private set; }

    /// <summary>The own chosen status does not want to be disturbed right now: notifications arrive without a pop-up.</summary>
    public bool DoNotDisturb => Mine?.Chosen(DateTimeOffset.UtcNow) is { } key && _setup is { IsCompletedSuccessfully: true } setup
        && setup.Result?.Statuses.Any(s => s.Key == key && s.DoNotDisturb) == true;

    public async Task<bool> IsOnlineAsync(Guid userId) => (await (_people ??= LoadAsync())).GetValueOrDefault(userId)?.Online == true;

    /// <summary>The status to show for the user now: label, color and the text and end he gave.</summary>
    public async Task<UserStatusView> StatusAsync(Guid userId)
    {
        var people = await (_people ??= LoadAsync());
        var definitions = (await SetupAsync())?.Statuses ?? [];
        var presence = people.GetValueOrDefault(userId) ?? new PresenceDto(userId, false);
        var now = DateTimeOffset.UtcNow;
        var key = presence.Shown(now);
        return definitions.FirstOrDefault(d => d.Key == key) is { } chosen
            ? new UserStatusView(key, chosen.Label, chosen.Color, chosen.Icon, presence.Chosen(now) is null ? null : presence.Text, presence.Chosen(now) is null ? null : presence.Until)
            : key == UserStatusKeys.Offline ? UserStatusView.Offline
            : key == UserStatusKeys.Away ? UserStatusView.Away
            : UserStatusView.Online;
    }

    /// <summary>The statuses to choose from, the idle time and whether one may appear offline; null when the server offers no statuses.</summary>
    public Task<UserStatusSetupDto?> SetupAsync() => _setup ??= LoadSetupAsync();

    /// <summary>Follows the own status; once per window, later calls do nothing.</summary>
    public async Task StartAsync(Guid userId)
    {
        if (_me != Guid.Empty || userId == Guid.Empty)
        {
            return;
        }

        _me = userId;
        _people ??= LoadAsync();
        if (await SetupAsync() is not { } setup)
        {
            return;
        }

        SetMine(setup.Mine);
        if (setup.AwayAfter is { } awayAfter)
        {
            try
            {
                _self = DotNetObjectReference.Create(this);
                _module = await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
                await _module.InvokeVoidAsync("watchIdle", _self, (long)awayAfter.TotalMilliseconds);
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException)
            {
            }
        }
    }

    /// <summary>Chooses the own status; null or online goes back to the automatic states.</summary>
    public async Task SetAsync(string? status, string? text = null, DateTimeOffset? until = null)
    {
        var setup = await api.SetUserStatusAsync(new SetUserStatusRequest(status, text, until));
        _setup = Task.FromResult<UserStatusSetupDto?>(setup);
        SetMine(setup.Mine);
    }

    /// <summary>The idle state of the windows of this browser changed (<c>coworkee.js</c>).</summary>
    [JSInvokable]
    public async Task IdleChanged(bool away)
    {
        _idle = away;
        try
        {
            await api.SetUserAwayAsync(away);
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var end in _ends.Values.Append(_mineEnds).OfType<CancellationTokenSource>())
        {
            await end.CancelAsync();
        }

        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }

        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("unwatchIdle");
                await _module.DisposeAsync();
            }
            catch (Exception exception) when (exception is JSException or JSDisconnectedException)
            {
            }
        }

        _self?.Dispose();
    }

    // subscribes before it asks, so nobody who comes meanwhile is missed
    private async Task<Dictionary<Guid, PresenceDto>> LoadAsync()
    {
        _subscription = await realtime.SubscribeAsync(PresenceEvents.Topic, ReceiveAsync);
        try
        {
            var people = (await api.GetPresenceAsync() ?? []).ToDictionary(p => p.UserId);
            foreach (var person in people.Values)
            {
                EndLater(person);
            }

            return people;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            return [];
        }
    }

    private async Task<UserStatusSetupDto?> LoadSetupAsync()
    {
        try
        {
            return await api.GetUserStatusAsync();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            _setup = null;
            return null;
        }
    }

    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
        if (envelope.Type != PresenceEvents.Changed || envelope.Payload.Deserialize<PresenceDto>(JsonSerializerOptions.Web) is not { } change || _people is null)
        {
            return;
        }

        var people = await _people;
        if (people.GetValueOrDefault(change.UserId) == change)
        {
            return;
        }

        if (change.Online)
        {
            people[change.UserId] = change;
        }
        else
        {
            people.Remove(change.UserId);
        }

        EndLater(change);
        Changed?.Invoke(change.UserId);
        // chosen in another window: the menu and the quiet notifications follow
        if (change.UserId == _me && _me != Guid.Empty)
        {
            _setup = null;
            if (await SetupAsync() is { } setup)
            {
                SetMine(setup.Mine);
                // an idle window on another device turned the user away while he works here: the active window wins
                if (setup.Mine.Away && _idle == false)
                {
                    await IdleChanged(false);
                }
            }
        }
    }

    private void SetMine(PresenceDto mine)
    {
        Mine = mine;
        _mineEnds?.Cancel();
        // the server does not end a status by itself: this window takes it back at its end, so the others see it too
        if (mine.Chosen(DateTimeOffset.UtcNow) is not null && mine.Until is { } until)
        {
            var ends = _mineEnds = new CancellationTokenSource();
            _ = Task.Delay(Wait(until), ends.Token).ContinueWith(async _ =>
            {
                if (!ends.IsCancellationRequested && Mine?.Until == until)
                {
                    try
                    {
                        await SetAsync(null);
                    }
                    catch (Exception exception) when (exception is ApiException or HttpRequestException)
                    {
                        // another window took it back first, or the server is away: the status counts as ended anyway
                    }
                }
            }, TaskScheduler.Default);
        }

        MineChanged?.Invoke();
    }

    // a chosen status that ends shows the automatic state from then on
    private void EndLater(PresenceDto presence)
    {
        if (_ends.Remove(presence.UserId, out var previous))
        {
            previous.Cancel();
        }

        if (presence.Chosen(DateTimeOffset.UtcNow) is null || presence.Until is not { } until)
        {
            return;
        }

        var ends = _ends[presence.UserId] = new CancellationTokenSource();
        _ = Task.Delay(Wait(until), ends.Token).ContinueWith(_ =>
        {
            if (!ends.IsCancellationRequested)
            {
                Changed?.Invoke(presence.UserId);
            }
        }, TaskScheduler.Default);
    }

    // Task.Delay takes at most about 24 days
    private static TimeSpan Wait(DateTimeOffset until) =>
        TimeSpan.FromMilliseconds(Math.Clamp((until - DateTimeOffset.UtcNow).TotalMilliseconds + 500, 0, int.MaxValue - 1));
}

/// <summary>A status as shown: <see cref="Color"/> is a theme color name or a CSS color, <see cref="Label"/> English (translate it with <c>L[...]</c>).</summary>
public sealed record UserStatusView(string Key, string Label, string Color, string? Icon = null, string? Text = null, DateTimeOffset? Until = null)
{
    public static readonly UserStatusView Online = new(UserStatusKeys.Online, "Online", "success");
    public static readonly UserStatusView Away = new(UserStatusKeys.Away, "Away", "warning");
    public static readonly UserStatusView Offline = new(UserStatusKeys.Offline, "Offline", "grey");

    public bool IsOffline => Key == UserStatusKeys.Offline;

    /// <summary>The CSS color: <c>var(--mud-palette-error)</c> for a theme color name, else the color as given.</summary>
    public string Css => CssColor(Color);

    public static string CssColor(string color) =>
        color == "grey" ? "var(--mud-palette-text-disabled)"
        : color.All(c => char.IsAsciiLetterLower(c) || c == '-') ? $"var(--mud-palette-{color})"
        : color;
}
