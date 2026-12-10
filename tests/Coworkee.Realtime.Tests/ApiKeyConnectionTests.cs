using System.Security.Claims;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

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

    // the recheck runs in the background: it must not take the context of the request that signalled it. A key without the ticket permission
    // signalling there used to stand in for every connection (HttpCurrentUser reads the request's key first) and drop their ticket topics
    [Fact]
    public async Task A_recheck_signalled_from_a_keys_request_keeps_the_topics_of_other_connections()
    {
        await using var admin = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await admin.SubscribeAsync("type:Ticket");

        var accessor = app.App.Services.GetRequiredService<IHttpContextAccessor>();
        var request = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", _setup.AdminUserId.ToString()), new Claim("tenant", _setup.TenantId.ToString()), new Claim(ApiKeyDefaults.IdClaim, Guid.NewGuid().ToString()),
                new Claim(ApiKeyDefaults.ScopeClaim, IdentityPermissions.Users.View),
            ], ApiKeyDefaults.Scheme)),
        };
        accessor.HttpContext = request;
        try
        {
            // the request lives on while the recheck runs (clearing the accessor would clear it for every flow that captured it)
            await app.App.Services.GetRequiredService<RealtimeAccessSignal>().PublishAsync(_setup.TenantId);
            await Task.Delay(RealtimeAccessSignal.Settle * 3, TestContext.Current.CancellationToken);
        }
        finally
        {
            accessor.HttpContext = null;
        }

        await app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            db.Add(new Ticket { Title = "Still heard" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        await admin.NextAsync(e => e.Topic == "type:Ticket");
    }
}
