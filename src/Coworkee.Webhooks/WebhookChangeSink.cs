using System.Text.Json;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Outbox;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Coworkee.Webhooks;

/// <summary>
/// Writes an outbox message per change of an opted-in entity, in the same save, so a change and its webhook commit together. Sets a watch reads
/// (AddRealtimeWatch) are left to the watch, so a row saved by the app is not sent twice. When an endpoint of the tenant filters the set, the message
/// carries the values of the properties those filters name, before and after the change, and nothing else.
/// </summary>
// ponytail: one outbox row per change even when no endpoint listens; check the endpoints here (cached) if the opted-in sets change a lot
internal sealed class WebhookChangeSink(WebhookEntities entities, WebhookEndpoints endpoints, ODataEntityRegistry registry, ICurrentUser currentUser, TimeProvider clock)
    : IEntityChangeSink
{
    private bool _endpointsChanged;

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes)
    {
        _endpointsChanged |= changes.Any(c => c.Entry.Entity is WebhookSubscription);
        var sets = entities.Current;
        var types = sets.Types;
        if (types.Count == 0)
        {
            return;
        }

        var messages = new List<OutboxMessage>();
        foreach (var entry in changes.Select(c => c.Entry))
        {
            var type = entry.Metadata.GetRootType().ClrType;
            if (sets.Links.TryGetValue(type, out var link))
            {
                if (Linked(context, entry, link) is { } linked)
                {
                    messages.Add(linked);
                }

                continue;
            }

            // a row of the type a set had before it was replaced counts as a row of that set, as long as the set is there
            var registration = entities.SetOf(type);
            var source = registration?.EntityType ?? type;
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) || !types.Contains(source) || sets.Watched.Contains(source))
            {
                continue;
            }

            if (registration is null)
            {
                // a type named with Entity<T> whose set was removed while the app runs has no events any more; one that never was a set: the app
                // is told at its first save
                if (registry.Find(type) is not null)
                {
                    continue;
                }

                throw new InvalidOperationException(WebhookNames.NoSet(type));
            }

            var set = registration.EntitySet;
            // an update of nothing the event shows (a sign-in renewing the security stamp of a user) is no event
            if (entry.State == EntityState.Modified && !entry.Properties.Any(p => p.IsModified && !Unshown(registration, p.Metadata.Name)))
            {
                continue;
            }

            var tenant = TenantOf(entry) ?? currentUser.TenantId;
            var named = tenant is { } id ? endpoints.Current.FilteredProperties(id, set) : new HashSet<string>();
            var change = new WebhookEntityChanged(set, Key(entry), Action(entry))
            {
                Before = entry.State is EntityState.Modified or EntityState.Deleted ? Values(entry, named, original: true) : null,
                After = entry.State is EntityState.Modified or EntityState.Added ? Values(entry, named, original: false) : null,
            };
            messages.Add(WebhookOutbox.Message(change, tenant, currentUser, clock, entry.Entity is IAnonymous));
        }

        context.Set<OutboxMessage>().AddRange(messages);
    }

    // a link row added or removed, in the tenant of its rows; changing a link row (a member becoming owner) is no event
    private OutboxMessage? Linked(DbContext context, EntityEntry entry, WebhookLink link)
    {
        if (entry.State is not (EntityState.Added or EntityState.Deleted))
        {
            return null;
        }

        var key = (Guid)entry.Property(link.EntityKey).CurrentValue!;
        var linkedKey = (Guid)entry.Property(link.LinkedKey).CurrentValue!;
        var tenant = TenantOf(context, link.Entity, key) ?? TenantOf(context, link.Linked, linkedKey) ?? currentUser.TenantId;
        var change = new WebhookLinkChanged(WebhookNames.EntitySet(registry, link.Entity), key.ToString(), link.EntityName,
            WebhookNames.EntitySet(registry, link.Linked), linkedKey.ToString(), link.LinkedName, entry.State == EntityState.Added ? link.Added : link.Removed);
        return WebhookOutbox.Message(change, tenant, currentUser, clock);
    }

    // ponytail: only a row tracked in this save names the tenant (a user registering with his groups); otherwise the actor's tenant, as for
    // rows without a TenantId: a link changed from another tenant is read there and, its rows hidden from that tenant, goes nowhere
    private static Guid? TenantOf(DbContext context, Type type, Guid id) =>
        context.ChangeTracker.Entries().FirstOrDefault(e => e.Metadata.ClrType == type && Equals(e.Property("Id").CurrentValue, id)) is { } entry ? TenantOf(entry) : null;

    // the audit and concurrency columns and what the set hides: changed alone they show nothing new
    // a sign-in (LastLoginAt) or a failed one (AccessFailedCount) touches the user on every attempt: bookkeeping, no change worth an event
    private static bool Unshown(ODataEntityRegistration set, string property) =>
        property is nameof(IAuditable.ModifiedAt) or nameof(IAuditable.ModifiedBy) or nameof(IHasConcurrencyToken.Version) or "LastLoginAt" or "AccessFailedCount"
        || set.HiddenProperties.Contains(property);

    public Task CommittedAsync(CancellationToken cancellationToken)
    {
        if (_endpointsChanged)
        {
            _endpointsChanged = false;
            endpoints.Changed();
        }

        return Task.CompletedTask;
    }

    public void Discarded() => _endpointsChanged = false;

    /// <summary>
    /// The values of the properties the filters name, as they were (<paramref name="original"/>) or as the change left them: by the time the event is
    /// relayed the row may have changed again. Null when no filter names a property of the set. A value that cannot be written as JSON is left out (a
    /// filter naming it then lets the change through for nobody) and never breaks the app's save.
    /// </summary>
    private static Dictionary<string, JsonElement>? Values(EntityEntry entry, IReadOnlySet<string> named, bool original)
    {
        if (named.Count == 0)
        {
            return null;
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in entry.Properties.Where(p => p.Metadata.PropertyInfo is not null && named.Contains(p.Metadata.Name)))
        {
            try
            {
                values[property.Metadata.Name] = JsonSerializer.SerializeToElement(original ? property.OriginalValue : property.CurrentValue, property.Metadata.ClrType, JsonSerializerOptions.Web);
            }
            catch (Exception exception) when (exception is NotSupportedException or JsonException or InvalidOperationException or ArgumentException)
            {
                // geometry, cycles and the like: left out
            }
        }

        return values;
    }

    private static string Key(EntityEntry entry) =>
        string.Join(",", entry.Metadata.FindPrimaryKey()!.Properties.Select(p => entry.Property(p.Name).CurrentValue));

    private static Guid? TenantOf(EntityEntry entry) =>
        entry.Metadata.FindProperty(nameof(IMultiTenant.TenantId)) is { } property ? entry.Property(property.Name).CurrentValue as Guid? : null;

    // a soft delete arrives here as an update that sets IsDeleted
    private static string Action(EntityEntry entry) => entry.State switch
    {
        EntityState.Added => WebhookNames.Created,
        EntityState.Deleted => WebhookNames.Deleted,
        _ when entry.Entity is ISoftDelete { IsDeleted: true } && entry.Property(nameof(ISoftDelete.IsDeleted)).IsModified => WebhookNames.Deleted,
        _ => WebhookNames.Updated,
    };
}
