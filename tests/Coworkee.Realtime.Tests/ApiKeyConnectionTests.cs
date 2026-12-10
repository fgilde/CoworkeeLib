using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;

namespace Coworkee.Realtime.Tests;

// over long polling and server-sent events the hub method runs without the request that carried the key: the topic check must still apply the
// key's scopes, not its owner's full permissions (the owner here is the administrator, who holds every permission)
public sealed class ApiKeyConnectionTests(RealtimeApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<Listener> ConnectAsync(HttpTransportType transport, ApiKeyKind kind, string scope) =>
        app.ConnectAsync(_setup.AdminUserId, _setup.TenantId, transport: transport,
            claims: [$"{ApiKeyDefaults.IdClaim}={Guid.NewGuid()}", $"{ApiKeyDefaults.KindClaim}={kind}", $"{ApiKeyDefaults.ScopeClaim}={scope}"]);

    [Theory]
    [InlineData(HttpTransportType.LongPolling, ApiKeyKind.Publishable)]
    [InlineData(HttpTransportType.ServerSentEvents, ApiKeyKind.Publishable)]
    [InlineData(HttpTransportType.LongPolling, ApiKeyKind.Personal)]
    [InlineData(HttpTransportType.ServerSentEvents, ApiKeyKind.Personal)]
    public async Task A_keys_connection_follows_topics_within_the_keys_scopes(HttpTransportType transport, ApiKeyKind kind)
    {
        await using var outside = await ConnectAsync(transport, kind, IdentityPermissions.Users.View);
        await Should.ThrowAsync<HubException>(() => outside.SubscribeAsync("type:Ticket"));
        await Should.ThrowAsync<HubException>(() => outside.SubscribeAsync($"entity:Ticket:{Guid.CreateVersion7()}"));

        await using var inside = await ConnectAsync(transport, kind, Ticket.ViewPermission);
        await inside.SubscribeAsync("type:Ticket");
    }
}
