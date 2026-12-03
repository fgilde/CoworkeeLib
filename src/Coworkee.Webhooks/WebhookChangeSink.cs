using System.Text.Json;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Outbox;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>Writes an outbox message per change of an opted-in entity, in the same save, so a change and its webhook commit together.</summary>
// ponytail: one outbox row per change even when no endpoint listens; check the endpoints here (cached) if the opted-in sets change a lot
internal sealed class WebhookChangeSink(IOptions<WebhookOptions> options, WebhookEntities entities, ODataEntityRegistry registry, ICurrentUser currentUser, TimeProvider clock)
    : IEntityChangeSink
{
    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes)
    {
        var types = entities.Types;
        if (types.Count == 0)
        {
            return;
        }

        var filters = options.Value.Filters;
        var messages = changes.Select(c => c.Entry)
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && types.Contains(e.Metadata.GetRootType().ClrType))
            .Where(e => e.State != EntityState.Modified || e.Properties.Any(p => p.IsModified))
            .Select(e => WebhookOutbox.Message(
                new WebhookEntityChanged(WebhookNames.EntitySet(registry, e.Metadata.GetRootType().ClrType), Key(e), Action(e)) { Before = filters ? Before(e) : null, After = filters ? After(e) : null },
                TenantOf(e) ?? currentUser.TenantId, currentUser, clock, e.Entity is IAnonymous))
            .ToList();
        context.Set<OutboxMessage>().AddRange(messages);
    }

    // what a filter needs of the old state: the changed properties of an update (the rest is still in the row), everything of a hard delete
    private static Dictionary<string, JsonElement>? Before(EntityEntry entry) => entry.State is EntityState.Modified or EntityState.Deleted
        ? entry.Properties
            .Where(p => p.Metadata.PropertyInfo is not null && (entry.State == EntityState.Deleted || p.IsModified))
            .ToDictionary(p => p.Metadata.Name, p => JsonSerializer.SerializeToElement(p.OriginalValue, p.Metadata.ClrType, JsonSerializerOptions.Web))
        : null;

    // the state the change left, every property: by the time the event is relayed the row may have changed again
    // ponytail: every column of every changed row while filters are on; only the properties the endpoints' filters name if the outbox grows too big
    private static Dictionary<string, JsonElement>? After(EntityEntry entry) => entry.State is EntityState.Modified or EntityState.Added
        ? entry.Properties
            .Where(p => p.Metadata.PropertyInfo is not null)
            .ToDictionary(p => p.Metadata.Name, p => JsonSerializer.SerializeToElement(p.CurrentValue, p.Metadata.ClrType, JsonSerializerOptions.Web))
        : null;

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
