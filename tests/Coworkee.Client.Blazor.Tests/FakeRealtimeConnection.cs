using System.Text.Json;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Realtime;

namespace Coworkee.Client.Blazor.Tests;

public sealed class FakeRealtimeConnection : IRealtimeConnection
{
    private Action<RealtimeEnvelope>? _handler;

    public List<(string Method, string Topic)> Invocations { get; } = [];

    public event Func<Task>? Reconnected;

    public int FailStarts { get; set; }

    /// <summary>What a start waits for, e.g. a hub that does not answer yet.</summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>How often a start was tried (a signed-out visitor has none: the hub takes signed-in users only).</summary>
    public int Starts { get; private set; }

    public Task StartAsync()
    {
        Starts++;
        return FailStarts-- > 0 ? throw new HttpRequestException("offline") : Gate;
    }

    public Task InvokeAsync(string method, string topic)
    {
        Invocations.Add((method, topic));
        return Task.CompletedTask;
    }

    public void OnEvent(Action<RealtimeEnvelope> handler) => _handler = handler;

    public Task ReconnectAsync() => Reconnected?.Invoke() ?? Task.CompletedTask;

    public void Push(string topic) => _handler?.Invoke(new RealtimeEnvelope(topic, RealtimeEventTypes.EntityChanged, JsonSerializer.SerializeToElement(new { })));

    public void Push(string topic, string type, object payload) => _handler?.Invoke(new RealtimeEnvelope(topic, type, JsonSerializer.SerializeToElement(payload, JsonSerializerOptions.Web)));

    public void Push(RealtimeEnvelope envelope) => _handler?.Invoke(envelope);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
