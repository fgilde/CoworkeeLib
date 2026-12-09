using System.Text.Json;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Coworkee.Widgets;

/// <summary>
/// Realtime of widgets on foreign pages: one connection to the app's hub with the signed-in user's token, opened by the first subscription. It
/// opens a WebSocket straight away: the negotiate request would be a cross-origin POST the hub's CORS policy does not grant widget sites, and the
/// browser sends a WebSocket's token in the query (<c>access_token</c>, which the API reads only on the hub's path). After a reconnect the topics
/// are subscribed again and every widget reloads once, since messages in between are lost.
/// </summary>
internal sealed class LoaderWidgetRealtime(IWidgetSession session, WidgetConfig config) : IWidgetRealtime, IAsyncDisposable
{
    private readonly Dictionary<string, List<Func<Task>>> _topics = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);

    internal HubConnection? Connection { get; private set; }

    internal static string HubUrl(string apiBase) => apiBase.TrimEnd('/') + RealtimeHubMethods.Path;

    public async Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed)
    {
        if (!session.IsSignedIn) return null;
        await _gate.WaitAsync();
        try
        {
            var connection = Connection ??= Build();
            if (connection.State == HubConnectionState.Disconnected) await connection.StartAsync();
            if (!_topics.TryGetValue(topic, out var handlers))
            {
                // while reconnecting the topic is subscribed by Resubscribe
                if (connection.State == HubConnectionState.Connected) await connection.InvokeAsync(RealtimeHubMethods.Subscribe, topic);
                _topics[topic] = handlers = [];
            }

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

    private HubConnection Build()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(HubUrl(config.ApiBase), options =>
            {
                options.SkipNegotiation = true;
                options.Transports = HttpTransportType.WebSockets;
                options.AccessTokenProvider = () => Task.FromResult(session.AccessToken);
            })
            .WithAutomaticReconnect(new Forever())
            .Build();
        connection.On<JsonElement>(RealtimeHubMethods.OnEvent, envelope => Dispatch(Topic(envelope), reconnected: false));
        connection.Reconnected += _ => ResubscribeAsync();
        return connection;
    }

    private static string? Topic(JsonElement envelope) =>
        envelope.ValueKind == JsonValueKind.Object && (envelope.TryGetProperty("topic", out var topic) || envelope.TryGetProperty("Topic", out topic))
            ? topic.GetString()
            : null;

    private async Task ResubscribeAsync()
    {
        foreach (var topic in Snapshot().Select(t => t.Key))
        {
            try
            {
                await Connection!.InvokeAsync(RealtimeHubMethods.Subscribe, topic);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // the next reconnect tries again
            }
        }

        Dispatch(null, reconnected: true);
    }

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
        if (Connection is not null) await Connection.DisposeAsync();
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

    // ponytail: retries for the life of the page, at most every 30 seconds (also while signed out, until a sign-in brings a token)
    private sealed class Forever : IRetryPolicy
    {
        private static readonly TimeSpan[] Delays = [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

        public TimeSpan? NextRetryDelay(RetryContext retryContext) => Delays[Math.Min(retryContext.PreviousRetryCount, Delays.Length - 1)];
    }
}
