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
        var types = entities.Types;
        if (types.Count == 0)
        {
            return;
        }

        var messages = new List<OutboxMessage>();
        foreach (var entry in changes.Select(c => c.Entry))
        {
            var type = entry.Metadata.GetRootType().ClrType;
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) || !types.Contains(type) || entities.Watched.Contains(type)
                || (entry.State == EntityState.Modified && !entry.Properties.Any(p => p.IsModified)))
            {
                continue;
            }

            var set = WebhookNames.EntitySet(registry, type);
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
