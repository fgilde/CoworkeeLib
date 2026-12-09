using System.Text.Json.Nodes;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Application.Privacy;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Coworkee.Contracts.Webhooks;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

internal sealed class WebhookHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, WebhookSecrets secrets, IOptions<WebhookOptions> options, WebhookSettings settings, WebhookEntities entities,
    ODataEntityRegistry registry, IServiceProvider services, TimeProvider clock, IPermissionChecker permissions, IUserDirectory users, ITenantDirectory tenants)
    : IHandler<GetWebhooksQuery, Result<IReadOnlyList<WebhookSubscriptionDto>>>,
      IHandler<GetWebhookInfoQuery, Result<WebhookInfoDto>>,
      IHandler<GetWebhookFilterFieldsQuery, Result<IReadOnlyList<DataFilterFieldDto>>>,
      IHandler<GetWebhookEventTypesQuery, Result<IReadOnlyList<WebhookEventTypeDto>>>,
      IHandler<CreateWebhookCommand, Result<WebhookSecretDto>>,
      IHandler<UpdateWebhookCommand, Result>,
      IHandler<DeleteWebhookCommand, Result>,
      IHandler<GetWebhookSecretQuery, Result<WebhookSecretDto>>,
      IHandler<RotateWebhookSecretCommand, Result<WebhookSecretDto>>,
      IHandler<SendWebhookTestCommand, Result<Guid>>,
      IHandler<GetWebhookDeliveriesQuery, Result<IReadOnlyList<WebhookDeliveryDto>>>,
      IHandler<GetWebhookDeliveryQuery, Result<WebhookDeliveryDto>>,
      IHandler<RedeliverWebhookCommand, Result<Guid>>
{
    private static readonly Error NotFound = Error.NotFound("webhooks.not_found", "There is no such webhook endpoint.");

    private Guid Me => currentUser.UserId ?? throw new InvalidOperationException("Webhooks are managed by signed-in users.");

    public async Task<Result<IReadOnlyList<WebhookSubscriptionDto>>> HandleAsync(GetWebhooksQuery query, CancellationToken cancellationToken)
    {
        var list = await (await EndpointsAsync(cancellationToken)).AsNoTracking().OrderBy(s => s.CreatedAt).ToListAsync(cancellationToken);
        var owners = await users.GetDisplayNamesAsync([.. list.Select(s => s.OwnerId).Distinct()], cancellationToken);
        return list.Select(s => ToDto(s) with { Owner = owners.GetValueOrDefault(s.OwnerId) }).ToList();
    }

    public async Task<Result<WebhookInfoDto>> HandleAsync(GetWebhookInfoQuery query, CancellationToken cancellationToken) =>
        new WebhookInfoDto((await settings.CurrentAsync(cancellationToken)).Filters, options.Value.AdminUI, WebhookMidway.CaptureUrl(services),
            await permissions.IsGrantedAsync(WebhookPermissions.ManageAll, cancellationToken));

    public async Task<Result<IReadOnlyList<DataFilterFieldDto>>> HandleAsync(GetWebhookFilterFieldsQuery query, CancellationToken cancellationToken)
    {
        if (registry.Find(query.EntitySet) is not { } set || !entities.Types.Contains(set.EntityType))
        {
            return Error.Validation("entitySet", $"'{query.EntitySet}' sends no webhook events.");
        }

        if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
        {
            return Error.Forbidden("webhooks.set_forbidden", $"You may not read {set.EntitySet}.");
        }

        // a filter may name only what its owner reads: protected properties he lacks the permission for are left out
        var fields = new List<DataFilterFieldDto>();
        foreach (var field in await EntityQueryRules.FieldsAsync(services, set, query.Paths, cancellationToken))
        {
            if (await EntityQueryRules.UnreadableAsync(services, set, [field.Name], cancellationToken) is null)
            {
                fields.Add(field);
            }
        }

        return fields;
    }

    // watched sets only find created and updated rows: a row deleted by the other system is simply gone; a system set is offered to who may read it
    public async Task<Result<IReadOnlyList<WebhookEventTypeDto>>> HandleAsync(GetWebhookEventTypesQuery query, CancellationToken cancellationToken)
    {
        var offered = new HashSet<Type>();
        foreach (var type in entities.Types)
        {
            if (!WebhookEntities.SystemTypes.Contains(type) || await MayReadAsync(type, cancellationToken))
            {
                offered.Add(type);
            }
        }

        WebhookEventTypeDto Entity(Type type, string action, bool watched = false)
        {
            var set = WebhookNames.EntitySet(registry, type);
            var name = WebhookNames.EventType(set, action);
            return new WebhookEventTypeDto(name, WebhookEntities.SystemTexts.GetValueOrDefault(name))
            {
                Kind = WebhookEventKind.Entity, EntitySet = set, SetTitle = registry.Find(type)?.Title, Action = action, Watched = watched,
                System = WebhookEntities.SystemTypes.Contains(type),
            };
        }

        var entityEvents = offered.SelectMany(type =>
        {
            var watched = entities.Watched.Contains(type);
            string[] actions = watched ? [WebhookNames.Created, WebhookNames.Updated] : [WebhookNames.Created, WebhookNames.Updated, WebhookNames.Deleted];
            return actions.Select(action => Entity(type, action, watched));
        });
        var links = entities.Links.Values.Where(l => offered.Contains(l.Entity) && offered.Contains(l.Linked)).SelectMany(l => new[] { Entity(l.Entity, l.Added), Entity(l.Entity, l.Removed) });
        var apps = options.Value.AppEvents.Select(e => new WebhookEventTypeDto(e.Key, e.Value) { Kind = WebhookEventKind.App });
        var domain = options.Value.DomainEvents.Values.Select(type => new WebhookEventTypeDto(type, null) { Kind = WebhookEventKind.Domain });
        return entityEvents.Concat(links).Concat(apps).Concat(domain).DistinctBy(e => e.Name).OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
    }

    // its events go only to owners who may read the set; tenants are read in the system tenant only
    private async Task<bool> MayReadAsync(Type type, CancellationToken cancellationToken) =>
        await ODataEntityAccess.IsGrantedAsync(services, type, cancellationToken)
        && (type != typeof(Identity.Domain.Tenant) || (currentUser.TenantId is { } tenant && await tenants.IsSystemTenantAsync(tenant, cancellationToken)));

    public Task<Result<WebhookSecretDto>> HandleAsync(CreateWebhookCommand command, CancellationToken cancellationToken)
    {
        var secret = command.Request.Secret ?? WebhookSignature.NewSecret();
        var subscription = new WebhookSubscription { TenantId = currentUser.TenantId!.Value, Url = command.Request.Url, ProtectedSecret = secrets.Protect(secret), OwnerId = Me };
        Apply(subscription, command.Request);
        db.Add(subscription);
        return Task.FromResult<Result<WebhookSecretDto>>(new WebhookSecretDto(subscription.Id, secret));
    }

    public async Task<Result> HandleAsync(UpdateWebhookCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } subscription)
        {
            return NotFound;
        }

        Apply(subscription, command.Request);
        if (RelatedRulesWhileStarting(subscription) is { } error)
        {
            return error;
        }

        // the endpoint of an erased user has no owner to read as: whoever saves it takes it over
        if (subscription.OwnerId == PersonalDataSubject.ErasedUserId)
        {
            subscription.OwnerId = Me;
        }

        if (command.Request.Secret is { } secret)
        {
            subscription.ProtectedSecret = secrets.Protect(secret);
            (subscription.PreviousProtectedSecret, subscription.PreviousSecretUntil) = (null, null);
        }

        return Result.Success();
    }

    public async Task<Result> HandleAsync(DeleteWebhookCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } subscription)
        {
            return NotFound;
        }

        db.Remove(subscription);
        await db.Set<WebhookDelivery>().Where(d => d.SubscriptionId == command.Id).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }

    // the old secret keeps signing for the grace period, so receivers can switch without missing deliveries
    public async Task<Result<WebhookSecretDto>> HandleAsync(RotateWebhookSecretCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } subscription)
        {
            return NotFound;
        }

        var secret = WebhookSignature.NewSecret();
        subscription.PreviousProtectedSecret = subscription.ProtectedSecret;
        subscription.PreviousSecretUntil = clock.GetUtcNow() + (await settings.CurrentAsync(cancellationToken)).SecretGracePeriod;
        subscription.ProtectedSecret = secrets.Protect(secret);
        return new WebhookSecretDto(subscription.Id, secret);
    }

    public async Task<Result<WebhookSecretDto>> HandleAsync(GetWebhookSecretQuery query, CancellationToken cancellationToken) =>
        await (await EndpointsAsync(cancellationToken)).AsNoTracking().FirstOrDefaultAsync(s => s.Id == query.Id, cancellationToken) is { } subscription
            ? new WebhookSecretDto(subscription.Id, secrets.Unprotect(subscription.ProtectedSecret))
            : NotFound;

    public async Task<Result<Guid>> HandleAsync(SendWebhookTestCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.Id, cancellationToken) is not { } subscription)
        {
            return NotFound;
        }

        var now = clock.GetUtcNow();
        var eventId = Guid.CreateVersion7();
        var data = new JsonObject { ["message"] = "This is a test event.", ["subscriptionId"] = subscription.Id };
        var delivery = WebhookDelivery.Queue(subscription.TenantId, subscription.Id, eventId, WebhookEventTypes.Test,
            WebhookBody.Create(eventId, WebhookEventTypes.Test, now, subscription.TenantId, data), now);
        db.Add(delivery);
        return delivery.Id;
    }

    public async Task<Result<IReadOnlyList<WebhookDeliveryDto>>> HandleAsync(GetWebhookDeliveriesQuery query, CancellationToken cancellationToken) =>
        await Deliveries((await DeliveriesAsync(cancellationToken)).AsNoTracking()
            .Where(d => query.SubscriptionId == null || d.SubscriptionId == query.SubscriptionId)
            .OrderByDescending(d => d.CreatedAt).Take(query.Take))
            .ToListAsync(cancellationToken);

    public async Task<Result<WebhookDeliveryDto>> HandleAsync(GetWebhookDeliveryQuery query, CancellationToken cancellationToken) =>
        await Deliveries((await DeliveriesAsync(cancellationToken)).AsNoTracking().Where(d => d.Id == query.Id)).FirstOrDefaultAsync(cancellationToken) is { } delivery
            ? delivery
            : Error.NotFound("webhooks.delivery_not_found", "There is no such delivery.");

    private static IQueryable<WebhookDeliveryDto> Deliveries(IQueryable<WebhookDelivery> deliveries) =>
        deliveries.Select(d => new WebhookDeliveryDto(d.Id, d.SubscriptionId, d.EventId, d.EventType, d.Status, d.Attempts, d.CreatedAt, d.LastAttemptAt, d.NextAttemptAt,
            d.ResponseStatus, d.DurationMs, d.Error, d.Request, d.Response));

    public async Task<Result<Guid>> HandleAsync(RedeliverWebhookCommand command, CancellationToken cancellationToken)
    {
        if (await (await DeliveriesAsync(cancellationToken)).AsNoTracking().FirstOrDefaultAsync(d => d.Id == command.DeliveryId, cancellationToken) is not { } delivery)
        {
            return Error.NotFound("webhooks.delivery_not_found", "There is no such delivery.");
        }

        var again = delivery.Redeliver(clock.GetUtcNow());
        db.Add(again);
        return again.Id;
    }

    private async Task<WebhookSubscription?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await (await EndpointsAsync(cancellationToken)).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    // the endpoints the user manages: his own, every one of the tenant with Webhooks.ManageAll; someone else's endpoint is not found, its deliveries neither
    private async Task<IQueryable<WebhookSubscription>> EndpointsAsync(CancellationToken cancellationToken)
    {
        var me = Me;
        return await permissions.IsGrantedAsync(WebhookPermissions.ManageAll, cancellationToken)
            ? db.Set<WebhookSubscription>()
            : db.Set<WebhookSubscription>().Where(s => s.OwnerId == me);
    }

    private async Task<IQueryable<WebhookDelivery>> DeliveriesAsync(CancellationToken cancellationToken)
    {
        var endpoints = await EndpointsAsync(cancellationToken);
        return db.Set<WebhookDelivery>().Where(d => endpoints.Any(s => s.Id == d.SubscriptionId));
    }

    // the creator owns the endpoint (set on create, kept on changes): the data it receives is what he may read
    private void Apply(WebhookSubscription subscription, WebhookRequest request)
    {
        subscription.Url = request.Url.Trim();
        subscription.Description = request.Description;
        subscription.Events = [.. request.Events.Select(e => e.Trim()).Distinct(StringComparer.Ordinal)];
        // stored as the editor writes them; a filter without a complete rule takes everything, so it is not kept; null keeps the stored ones
        if (request.Filters is { } filters)
        {
            subscription.Filters = new Dictionary<string, string>(
                filters
                    .Where(f => !string.IsNullOrWhiteSpace(f.Value) && QueryJson.Deserialize(f.Value) is { IsEmpty: false } && registry.Find(f.Key) is not null)
                    .Select(f => KeyValuePair.Create(registry.Find(f.Key)!.EntitySet, EntityQueryRules.Normalize(services, registry.Find(f.Key)!, f.Value))),
                StringComparer.OrdinalIgnoreCase);
        }
        subscription.FilterMode = request.FilterMode ?? subscription.FilterMode;
        if (request.IsActive && !subscription.IsActive)
        {
            subscription.ConsecutiveFailures = 0;
            subscription.DisabledAt = null;
        }

        subscription.IsActive = request.IsActive;
    }

    // the kept mode (a change that leaves FilterMode out) with new rules: the validator only sees the request
    private static Error? RelatedRulesWhileStarting(WebhookSubscription subscription) =>
        subscription.FilterMode == WebhookFilterMode.StartsToMatch && subscription.Filters.Values.SelectMany(EntityQueryRules.FieldsOf).Any(f => f.IndexOfAny(['.', '/']) >= 0)
            ? Error.Validation("filters", "'Only when a row starts to match' takes no rules on related rows; use the row's own properties or 'every change of matching rows'.")
            : null;

    private static WebhookSubscriptionDto ToDto(WebhookSubscription s) =>
        new(s.Id, s.Url, s.Description, s.Events, s.IsActive, s.ConsecutiveFailures, s.DisabledAt, s.CreatedAt)
        {
            PreviousSecretUntil = s.PreviousSecretUntil, Filters = s.Filters, FilterMode = s.FilterMode, OwnerId = s.OwnerId,
        };
}
