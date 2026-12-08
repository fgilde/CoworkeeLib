using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>Turns processed outbox messages into one queued delivery per endpoint that wants the event, with the data its owner may read.</summary>
internal sealed class WebhookRelay(
    CoworkeeDbContext db, IServiceScopeFactory scopes, IOptions<WebhookOptions> options, ODataEntityRegistry registry, ITenantDirectory tenants, TimeProvider clock)
    : IOutboxRelay
{
    public async Task RelayAsync(OutboxMessage message, object payload, CancellationToken cancellationToken)
    {
        // tenants are the host's: their changes go to the endpoints of the system tenant, whoever saved them (a new tenant saves under its own id)
        var tenantOfEvent = payload is WebhookEntityChanged change && Set(change.EntityType)?.EntityType == typeof(Identity.Domain.Tenant)
            ? await tenants.GetSystemTenantIdAsync(cancellationToken)
            : message.TenantId;
        if (tenantOfEvent is not { } tenantId || Describe(payload, message.OccurredAt) is not { } webhook)
        {
            return;
        }

        var subscriptions = (await db.Set<WebhookSubscription>().AsNoTracking().Where(s => s.TenantId == tenantId && s.IsActive).ToListAsync(cancellationToken))
            .Where(s => s.Wants(webhook.Type)).ToList();
        // a retried message must not queue twice
        var done = await db.Set<WebhookDelivery>().Where(d => d.EventId == message.Id).Select(d => d.SubscriptionId).ToListAsync(cancellationToken);
        // stored filters always apply: switching filters off stops new ones, it never widens what an endpoint gets
        foreach (var subscription in subscriptions.Where(s => !done.Contains(s.Id)))
        {
            var filter = webhook.EntitySet is { } entitySet && subscription.FilterOf(entitySet) is { } query ? new WebhookRowFilter(query, subscription.FilterMode) : null;
            if (await DataForAsync(subscription, (services, ct) => webhook.Data(services, filter, ct), cancellationToken) is { } data)
            {
                var body = WebhookBody.Create(message.Id, webhook.Type, message.OccurredAt, tenantId, data);
                db.Add(WebhookDelivery.Queue(tenantId, subscription.Id, message.Id, webhook.Type, body, clock.GetUtcNow()));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    // the data per endpoint; an entity event names its set, whose filter of the endpoint applies
    private (string Type, string? EntitySet, Func<IServiceProvider, WebhookRowFilter?, CancellationToken, Task<JsonNode?>> Data)? Describe(object payload, DateTimeOffset occurredAt) => payload switch
    {
        WebhookAppEvent app => (app.Type, null, (_, _, _) => Task.FromResult(JsonSerializer.SerializeToNode(app.Data))),
        WebhookEntityChanged change when Set(change.EntityType) is { } set =>
            (WebhookNames.EventType(set.EntitySet, change.Action), set.EntitySet, (services, filter, ct) => WebhookEntityData.ReadAsync(services, set, change, filter, occurredAt, ct)),
        WebhookLinkChanged link when Set(link.EntitySet) is { } set && Set(link.LinkedSet) is { } linked =>
            (WebhookNames.EventType(set.EntitySet, link.Action), set.EntitySet, (services, filter, ct) => WebhookEntityData.ReadLinkAsync(services, set, linked, link, filter, occurredAt, ct)),
        _ when options.Value.DomainEvents.TryGetValue(payload.GetType().Name, out var type) => (type, null, (services, _, ct) => DomainEventDataAsync(services, payload, ct)),
        _ => null,
    };

    private ODataEntityRegistration? Set(string entitySet) => registry.Entities.FirstOrDefault(e => e.EntitySet == entitySet);

    // the data is read as the endpoint's owner, so nothing leaves that he could not read himself
    private async Task<JsonNode?> DataForAsync(WebhookSubscription subscription, Func<IServiceProvider, CancellationToken, Task<JsonNode?>> data, CancellationToken cancellationToken)
    {
        using var owner = CurrentUserScope.Begin(new ImpersonatedUser(subscription.OwnerId, subscription.TenantId));
        await using var scope = scopes.CreateAsyncScope();
        return await data(scope.ServiceProvider, cancellationToken);
    }

    // a domain event about an entity of an OData set (EntityType + EntityId) goes only to owners who see that entity; one that shows values of the row
    // (IEntityRowEvent) goes without them to owners who may not read every field it names, and when the row is gone only if it says so, without them
    private async Task<JsonNode?> DomainEventDataAsync(IServiceProvider services, object payload, CancellationToken cancellationToken)
    {
        var entityType = payload.GetType().GetProperty("EntityType")?.GetValue(payload) as string;
        var entityId = payload.GetType().GetProperty("EntityId")?.GetValue(payload)?.ToString();
        var set = registry.Entities.FirstOrDefault(e => e.EntityType.Name == entityType || e.EntitySet == entityType);
        if (set is null || entityId is null)
        {
            return Serialize(payload);
        }

        if (await WebhookEntityData.ReadAsync(services, set, new WebhookEntityChanged(set.EntitySet, entityId, WebhookNames.Updated), null, clock.GetUtcNow(), cancellationToken) is not null)
        {
            return payload is IEntityRowEvent row && await EntityQueryRules.UnreadableAsync(services, set, row.Fields, cancellationToken) is not null
                ? Serialize(row.WithoutFieldValues())
                : Serialize(payload);
        }

        // not readable: either hidden from the owner (nothing goes) or gone; a gone row is told without its values to owners who may read the set
        return payload is IEntityRowEvent { WhenRowIsGone: true } gone && await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken)
            && !await WebhookEntityData.ExistsAsync(services, set, entityId, cancellationToken)
            ? Serialize(gone.WithoutFieldValues())
            : null;
    }

    private static JsonNode? Serialize(object payload) => JsonSerializer.SerializeToNode(payload, payload.GetType(), JsonSerializerOptions.Web);
}
