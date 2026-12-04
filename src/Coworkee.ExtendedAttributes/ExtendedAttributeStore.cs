using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.ExtendedAttributes;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.DependencyInjection;
using Nextended.Core.Attributes;

namespace Coworkee.ExtendedAttributes;

[RegisterAs(typeof(IExtendedAttributes), ServiceLifetime = ServiceLifetime.Scoped)]
internal sealed class ExtendedAttributeStore(CoworkeeDbContext db, IEnumerable<ExtendedAttributeRegistration> registrations) : IExtendedAttributes
{
    private const int KeyLength = 100;

    public async Task<T?> GetAsync<T>(Type entityType, Guid entityId, string key, CancellationToken cancellationToken = default)
    {
        var name = NameOf(entityType);
        key = Checked(key);
        return (await EntriesAsync(name, entityId, cancellationToken)).FirstOrDefault(e => e.State != EntityState.Deleted && SameKey(e.Entity, key)) is { } entry
            ? Read<T>(entry.Entity.Type, entry.Entity.Text, entry.Entity.Decimal, entry.Entity.DateTime, entry.Entity.Json)
            : default;
    }

    public async Task<IReadOnlyDictionary<string, ExtendedAttributeDto>> GetAllAsync(Type entityType, Guid entityId, CancellationToken cancellationToken = default) =>
        (await EntriesAsync(NameOf(entityType), entityId, cancellationToken)).Where(e => e.State != EntityState.Deleted)
        .ToDictionary(e => e.Entity.Key, e => ExtendedAttributeHandlers.ToDto(e.Entity), StringComparer.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<Guid, T?>> GetManyAsync<T>(Type entityType, IEnumerable<Guid> entityIds, string key, CancellationToken cancellationToken = default)
    {
        var name = NameOf(entityType);
        var lower = Checked(key).ToLower(CultureInfo.InvariantCulture);
        var ids = entityIds.Distinct().ToList();
        var result = new Dictionary<Guid, T?>();
        if (ids.Count == 0)
        {
            return result;
        }

        // saved values only: one query for the whole list, without the change tracker
        var rows = await db.Set<ExtendedAttribute>().AsNoTracking()
            .Where(a => a.EntityType == name && ids.Contains(a.EntityId) && a.Key.ToLower() == lower)
            .ToListAsync(cancellationToken);
        foreach (var a in rows)
        {
            result.TryAdd(a.EntityId, Read<T>(a.Type, a.Text, a.Decimal, a.DateTime, a.Json));
        }

        return result;
    }

    public async Task SetAsync<T>(Type entityType, Guid entityId, string key, T? value, CancellationToken cancellationToken = default)
    {
        if (value is null)
        {
            await RemoveAsync(entityType, entityId, key, cancellationToken);
            return;
        }

        var name = NameOf(entityType);
        key = Checked(key);
        var entries = await EntriesAsync(name, entityId, cancellationToken);
        var entry = entries.FirstOrDefault(e => e.State != EntityState.Deleted && SameKey(e.Entity, key)) ?? entries.FirstOrDefault(e => SameKey(e.Entity, key));
        var attribute = entry?.Entity;
        if (attribute is null)
        {
            // the tenant is set on save from the current user (MultiTenantInterceptor)
            attribute = new ExtendedAttribute { EntityType = name, EntityId = entityId, Key = key };
            db.Add(attribute);
        }
        else if (entry!.State == EntityState.Deleted)
        {
            // removed earlier in this unit of work: update the row instead of a delete plus an insert of the same unique key
            entry.State = EntityState.Modified;
        }

        Write(attribute, value);
    }

    public async Task<bool> RemoveAsync(Type entityType, Guid entityId, string key, CancellationToken cancellationToken = default)
    {
        var name = NameOf(entityType);
        key = Checked(key);
        if ((await EntriesAsync(name, entityId, cancellationToken)).FirstOrDefault(e => e.State != EntityState.Deleted && SameKey(e.Entity, key)) is not { } entry)
        {
            return false;
        }

        db.Remove(entry.Entity);
        return true;
    }

    internal static T? Read<T>(ExtendedAttributeType type, string? text, decimal? number, DateTimeOffset? date, string? json)
    {
        if (type == ExtendedAttributeType.Json)
        {
            return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);
        }

        object? value = type switch
        {
            ExtendedAttributeType.Decimal => ExtendedAttributeHandlers.Trimmed(number),
            ExtendedAttributeType.DateTime => date,
            _ => text,
        };
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return value switch
        {
            null => default,
            _ when target.IsInstanceOfType(value) => (T)value,
            DateTimeOffset d when target == typeof(DateTime) => (T)(object)d.UtcDateTime,
            DateTimeOffset d when target == typeof(DateOnly) => (T)(object)DateOnly.FromDateTime(d.UtcDateTime),
            _ => (T)Convert.ChangeType(value, target, CultureInfo.InvariantCulture),
        };
    }

    private static void Write(ExtendedAttribute attribute, object value)
    {
        attribute.Text = null;
        attribute.Decimal = null;
        attribute.DateTime = null;
        attribute.Json = null;
        switch (value)
        {
            case string text:
                attribute.Type = ExtendedAttributeType.Text;
                attribute.Text = text;
                break;
            case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                attribute.Type = ExtendedAttributeType.Decimal;
                attribute.Decimal = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                break;
            case DateTimeOffset date:
                attribute.Type = ExtendedAttributeType.DateTime;
                attribute.DateTime = date.ToUniversalTime();
                break;
            case DateTime date:
                // a date without a kind counts as UTC, not as the server's local time
                attribute.Type = ExtendedAttributeType.DateTime;
                attribute.DateTime = new DateTimeOffset(date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date.ToUniversalTime());
                break;
            case DateOnly date:
                attribute.Type = ExtendedAttributeType.DateTime;
                attribute.DateTime = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                break;
            default:
                attribute.Type = ExtendedAttributeType.Json;
                attribute.Json = JsonSerializer.Serialize(value, value.GetType(), JsonSerializerOptions.Web);
                break;
        }
    }

    private static bool SameKey(ExtendedAttribute attribute, string key) => string.Equals(attribute.Key, key, StringComparison.OrdinalIgnoreCase);

    private static string Checked(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        key = key.Trim();
        return key.Length <= KeyLength ? key : throw new ArgumentException($"A key has at most {KeyLength} characters.", nameof(key));
    }

    private string NameOf(Type entityType) =>
        (registrations.FirstOrDefault(r => r.ClrType == entityType) ?? registrations.FirstOrDefault(r => r.ClrType?.IsAssignableFrom(entityType) == true))?.EntityType
        ?? throw new InvalidOperationException(
            $"{entityType.Name} carries no extended attributes; register it with services.AddExtendedAttributes<{entityType.Name}>(...).");

    // tracked, so what this unit of work set or removed before saving counts
    private async Task<List<EntityEntry<ExtendedAttribute>>> EntriesAsync(string name, Guid entityId, CancellationToken cancellationToken)
    {
        await db.Set<ExtendedAttribute>().Where(a => a.EntityType == name && a.EntityId == entityId).LoadAsync(cancellationToken);
        return db.ChangeTracker.Entries<ExtendedAttribute>().Where(e => e.Entity.EntityType == name && e.Entity.EntityId == entityId).ToList();
    }
}
