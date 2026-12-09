using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;

namespace Coworkee.Widgets;

/// <summary>
/// Realtime of widgets on foreign pages: one connection to the app's hub with the signed-in user's token, opened by the first subscription. It
/// opens a WebSocket straight away: the negotiate request would be a cross-origin POST the hub's CORS policy does not grant widget sites, and the
/// browser sends a WebSocket's token in the query (<c>access_token</c>, which the API reads only on the hub's path). After a reconnect the topics
/// are subscribed again and every widget reloads once, since messages in between are lost.
/// <para>
/// The connection belongs to one user. Signing out closes it and drops the topics, and there are no reconnect attempts without a token. When
/// another user signs in, it closes and the topics are subscribed again with the new user's token, so the hub checks them for that user.
/// </para>
/// </summary>
internal sealed class LoaderWidgetRealtime : IWidgetRealtime, IAsyncDisposable
{
    private readonly Dictionary<string, List<Func<Task>>> _topics = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IWidgetSession _session;
    private readonly WidgetConfig _config;
    private string? _user;

    public LoaderWidgetRealtime(IWidgetSession session, WidgetConfig config)
    {
        (_session, _config) = (session, config);
        session.Changed += OnSessionChanged;
    }

    internal HubConnection? Connection { get; private set; }

    /// <summary>Tests only: opens the WebSocket (a test server's client) instead of the browser.</summary>
    internal Func<WebSocketConnectionContext, CancellationToken, ValueTask<WebSocket>>? WebSocketFactory { get; init; }

    /// <summary>The topics with at least one handler.</summary>
    internal IReadOnlyCollection<string> Topics => _topics.Keys;

    internal static string HubUrl(string apiBase) => apiBase.TrimEnd('/') + RealtimeHubMethods.Path;

    public async Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed)
    {
        if (!_session.IsSignedIn) return null;
        await _gate.WaitAsync();
        try
        {
            var first = !_topics.ContainsKey(topic);
            if (Connection is null || Connection.State == HubConnectionState.Disconnected || _user != UserOf(_session.AccessToken))
                await ConnectAsync(); // subscribes the topics there are
            // while reconnecting the topic is subscribed by Resubscribe
            if (first && Connection!.State == HubConnectionState.Connected) await Connection.InvokeAsync(RealtimeHubMethods.Subscribe, topic);
            if (!_topics.TryGetValue(topic, out var handlers)) _topics[topic] = handlers = [];
            handlers.Add(changed);
            return new Subscription(this, topic, changed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // ponytail: no background retry, the widget works without realtime until the next subscription tries again
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void OnSessionChanged() => _ = SessionChangedAsync();

    /// <summary>Signed out: closes and forgets the topics. Another user: closes and subscribes the topics again with the new token.</summary>
    internal async Task SessionChangedAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var user = _session.IsSignedIn ? UserOf(_session.AccessToken) : null;
            if (user is null) _topics.Clear();
            if (Connection is null || user == _user) return;
            await CloseAsync();
            if (user is not null && _topics.Count > 0) await ConnectAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // the hub is not reachable for the new user: the next subscription tries again
        }
        finally
        {
            _gate.Release();
        }
    }

    // under the gate
    private async Task ConnectAsync()
    {
        await CloseAsync();
        var connection = Build();
        var user = UserOf(_session.AccessToken);
        try
        {
            await connection.StartAsync();
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        (Connection, _user) = (connection, user);
        foreach (var topic in _topics.Keys.ToList()) await connection.InvokeAsync(RealtimeHubMethods.Subscribe, topic);
    }

    private async Task CloseAsync()
    {
        var connection = Connection;
        (Connection, _user) = (null, null);
        if (connection is not null) await connection.DisposeAsync();
    }

    /// <summary>The signed-in user of <paramref name="session"/> (see <see cref="UserOf(string?)"/>); null when signed out.</summary>
    internal static string? SignedInUser(IWidgetSession session) => session.IsSignedIn ? UserOf(session.AccessToken) : null;

    /// <summary>Who a token belongs to: its <c>sub</c>; the token itself when it cannot be read (then every new token counts as another user).</summary>
    internal static string? UserOf(string? token)
    {
        if (token?.Split('.') is not [_, var payload, ..]) return token;
        try
        {
            var base64 = payload.Replace('-', '+').Replace('_', '/');
            using var json = JsonDocument.Parse(Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=')));
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("sub", out var sub)
                && sub.ValueKind == JsonValueKind.String && sub.GetString() is { Length: > 0 } subject ? subject : token;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or DecoderFallbackException)
        {
            return token;
        }
    }

    private HubConnection Build()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(HubUrl(_config.ApiBase), options =>
            {
                options.SkipNegotiation = true;
                options.Transports = HttpTransportType.WebSockets;
                options.AccessTokenProvider = () => Task.FromResult(_session.AccessToken);
                if (WebSocketFactory is not null) options.WebSocketFactory = WebSocketFactory;
            })
            .WithAutomaticReconnect(new WhileSignedIn(_session))
            .Build();
        connection.On<JsonElement>(RealtimeHubMethods.OnEvent, envelope =>
        {
            if (Current(connection)) Dispatch(Topic(envelope), reconnected: false);
        });
        connection.Reconnected += _ => ResubscribeAsync(connection);
        return connection;
    }

    private static string? Topic(JsonElement envelope) =>
        envelope.ValueKind == JsonValueKind.Object && (envelope.TryGetProperty("topic", out var topic) || envelope.TryGetProperty("Topic", out topic))
            ? topic.GetString()
            : null;

    private async Task ResubscribeAsync(HubConnection connection)
    {
        foreach (var topic in Snapshot().Select(t => t.Key))
        {
            try
            {
                await connection.InvokeAsync(RealtimeHubMethods.Subscribe, topic);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // the next reconnect tries again
            }
        }

        if (Current(connection)) Dispatch(null, reconnected: true);
    }

    // a closed connection or one of the last user (another one signed in, the change is not handled yet) reaches no widget
    private bool Current(HubConnection connection) => ReferenceEquals(connection, Connection) && _user is not null && _user == SignedInUser(_session);

    private void Dispatch(string? topic, bool reconnected)
    {
        foreach (var (key, handlers) in Snapshot())
            if (reconnected || key == topic)
                foreach (var handler in handlers)
                    _ = handler();
    }

    private List<(string Key, Func<Task>[] Handlers)> Snapshot() => [.. _topics.Select(t => (t.Key, t.Value.ToArray()))];

    private async Task RemoveAsync(string topic, Func<Task> changed)
    {
        if (!_topics.TryGetValue(topic, out var handlers) || !handlers.Remove(changed) || handlers.Count > 0) return;
        _topics.Remove(topic);
        try
        {
            if (Connection is { State: HubConnectionState.Connected } connection) await connection.InvokeAsync(RealtimeHubMethods.Unsubscribe, topic);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // gone with the connection anyway
        }
    }

    public async ValueTask DisposeAsync()
    {
        _session.Changed -= OnSessionChanged;
        await CloseAsync();
        _gate.Dispose();
    }

    private sealed class Subscription(LoaderWidgetRealtime owner, string topic, Func<Task> changed) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) await owner.RemoveAsync(topic, changed);
        }
    }

    // ponytail: retries for the life of the page, at most every 30 seconds, and only with a token: signed out it stops
    private sealed class WhileSignedIn(IWidgetSession session) : IRetryPolicy
    {
        private static readonly TimeSpan[] Delays = [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            session.IsSignedIn ? Delays[Math.Min(retryContext.PreviousRetryCount, Delays.Length - 1)] : null;
    }
}
