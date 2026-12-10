using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Realtime;

/// <summary>
/// The hub connections of this instance and the topics each follows, so the server can end a user's sessions and take back topics
/// a user may no longer follow: every instance handles its own connections, behind a Redis backplane each one hears of it through
/// its own channel (the session signal of the identity module, <see cref="RealtimeAccessSignal"/>).
/// </summary>
public sealed class RealtimeConnections(IHubContext<RealtimeHub> hub, IServiceScopeFactory scopes, RealtimePresence presence)
{
    /// <summary>Time the client gets to receive <see cref="RealtimeEventTypes.SessionRevoked"/> before its connection closes.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(1);

    private readonly ConcurrentDictionary<string, HubCallerContext> _connections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _topics = new(StringComparer.Ordinal);

    /// <summary>Open connections of this instance.</summary>
    public int Count => _connections.Count;

    /// <summary>Signed-in users with an open connection to this instance.</summary>
    public int Users => _connections.Values.Where(c => !IsPublishableKey(c.User)).Select(c => Identity(c.User).UserId).OfType<Guid>().Distinct().Count();

    // a publishable key's connection is a visitor's page on another site, not its owner at work: it never shows him online
    internal void Add(HubCallerContext context)
    {
        _connections[context.ConnectionId] = context;
        if (!IsPublishableKey(context.User))
        {
            presence.Connected(Identity(context.User));
        }
    }

    internal void Remove(string connectionId)
    {
        _topics.TryRemove(connectionId, out _);
        if (_connections.TryRemove(connectionId, out var context) && !IsPublishableKey(context.User))
        {
            presence.Disconnected(Identity(context.User));
        }
    }

    internal static bool IsPublishableKey(ClaimsPrincipal? user) => user?.FindFirstValue(ApiKeyDefaults.KindClaim) == nameof(ApiKeyKind.Publishable);

    /// <summary>
    /// The connection's user for topic checks, read from its principal: an API key keeps its id, scopes and kind, so the authorizers apply the key's
    /// scopes and not its owner's full permissions. The request that carried the key is gone over long polling and server-sent events (and in
    /// <see cref="RecheckAsync"/>), so nothing else would tell.
    /// </summary>
    internal static ICurrentUser Actor(ClaimsPrincipal? user)
    {
        var (userId, tenantId) = Identity(user);
        // a key without scopes grants nothing, never everything
        return Guid.TryParse(user?.FindFirstValue(ApiKeyDefaults.IdClaim), out var key)
            ? new ConnectionUser(userId, tenantId, key, [.. user!.FindAll(ApiKeyDefaults.ScopeClaim).Select(c => c.Value)], IsPublishableKey(user))
            : new ImpersonatedUser(userId, tenantId);
    }

    private sealed record ConnectionUser(Guid? UserId, Guid? TenantId, Guid? ApiKeyId, IReadOnlyCollection<string>? PermissionScopes, bool IsPublishableKey) : ICurrentUser
    {
        public bool IsAuthenticated => UserId is not null;

        public IReadOnlyCollection<string> Roles => [];
    }

    internal void Follow(string connectionId, string topic) =>
        _topics.GetOrAdd(connectionId, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal))[topic] = 0;

    internal void Unfollow(string connectionId, string topic)
    {
        if (_topics.TryGetValue(connectionId, out var topics))
        {
            topics.TryRemove(topic, out _);
        }
    }

    /// <summary>The topics of an entity type ("type:X", "entity:X:id") the connections of this instance follow, with the organisation of each.</summary>
    // shortcut: scans every connection of the instance on each watch round; an index per topic when an instance holds many thousands
    internal IReadOnlyCollection<(Guid? TenantId, string Topic)> Following(string entityType)
    {
        var type = RealtimeTopics.Type(entityType);
        var entity = $"entity:{entityType}:";
        var following = new HashSet<(Guid?, string)>();
        foreach (var (connectionId, topics) in _topics)
        {
            if (!_connections.TryGetValue(connectionId, out var context))
            {
                continue;
            }

            foreach (var topic in topics.Keys.Where(t => t == type || t.StartsWith(entity, StringComparison.Ordinal)))
            {
                following.Add((Identity(context.User).TenantId, topic));
            }
        }

        return following;
    }

    internal static (Guid? UserId, Guid? TenantId) Identity(ClaimsPrincipal? user) =>
        (Guid.TryParse(user?.FindFirstValue("sub"), out var id) ? id : null, Guid.TryParse(user?.FindFirstValue("tenant"), out var tenant) ? tenant : null);

    /// <summary>Sends <see cref="RealtimeEventTypes.SessionRevoked"/> to the user's connections <paramref name="keep"/> refuses and closes them.</summary>
    // ponytail: scans every connection of the instance; an index per user when an instance holds many thousands
    public async Task EndAsync(
        Guid userId, Func<ClaimsPrincipal, Task<bool>> keep, string reason, CancellationToken cancellationToken, string? keptSessionId = null, string? endedSessionId = null)
    {
        var subject = userId.ToString();
        var ended = new List<HubCallerContext>();
        foreach (var connection in _connections.Values.Where(c => c.User?.FindFirstValue("sub") == subject))
        {
            if (!await keep(connection.User!))
            {
                ended.Add(connection);
            }
        }

        if (ended.Count == 0)
        {
            return;
        }

        var envelope = new RealtimeEnvelope(RealtimeTopics.User(userId), RealtimeEventTypes.SessionRevoked,
            JsonSerializer.SerializeToElement(new SessionRevokedPayload(reason, keptSessionId, endedSessionId), JsonSerializerOptions.Web));
        await hub.Clients.Clients(ended.Select(c => c.ConnectionId).ToList()).SendAsync(RealtimeHubMethods.OnEvent, envelope, cancellationToken);
        _ = Task.Delay(Grace, CancellationToken.None).ContinueWith(_ => ended.ForEach(c => c.Abort()), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>
    /// Asks the topic authorizers again for every topic the connections of <paramref name="tenantId"/> (all, when null) follow, and
    /// takes the connection out of the groups it may no longer join, e.g. after a role was taken away or another role became active.
    /// </summary>
    // ponytail: one scope and one authorization per followed topic of every affected connection; batch per user when that gets expensive
    public async Task RecheckAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        foreach (var (connectionId, context) in _connections)
        {
            var tenant = Identity(context.User).TenantId;
            if ((tenantId is not null && tenant != tenantId) || !_topics.TryGetValue(connectionId, out var followed))
            {
                continue;
            }

            using var actor = CurrentUserScope.Begin(Actor(context.User));
            await using var scope = scopes.CreateAsyncScope();
            var authorizers = scope.ServiceProvider.GetServices<IRealtimeTopicAuthorizer>().ToList();
            foreach (var topic in followed.Keys)
            {
                if (!await RealtimeHub.IsAllowedAsync(authorizers, context.User, topic, cancellationToken))
                {
                    followed.TryRemove(topic, out _);
                    await hub.Groups.RemoveFromGroupAsync(connectionId, RealtimeGroups.For(tenant, topic), cancellationToken);
                }
            }
        }
    }
}
