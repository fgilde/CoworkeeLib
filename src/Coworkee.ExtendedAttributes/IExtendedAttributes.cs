using Coworkee.Contracts.ExtendedAttributes;

namespace Coworkee.ExtendedAttributes;

/// <summary>
/// Reads and writes extended attributes from the app's own backend code, one key at a time. No permission check (it is the app's code, not a user's
/// request); the tenant comes from the current user like everywhere else. Writes go through the change tracker of the scope's DbContext and are saved
/// with it: inside a command handler the pipeline saves, elsewhere call <c>SaveChangesAsync</c> yourself. The entity class must be registered with
/// <c>AddExtendedAttributes&lt;T&gt;</c>; extension methods taking the entity itself are in <see cref="ExtendedAttributesExtensions"/>.
/// </summary>
public interface IExtendedAttributes
{
    /// <summary>The value of <paramref name="key"/> (case does not count) converted to <typeparamref name="T"/>, or <c>default</c> when there is none.</summary>
    Task<T?> GetAsync<T>(Type entityType, Guid entityId, string key, CancellationToken cancellationToken = default);

    /// <summary>All attributes of the entity by key (case does not count), with group, description and whether they are active.</summary>
    Task<IReadOnlyDictionary<string, ExtendedAttributeDto>> GetAllAsync(Type entityType, Guid entityId, CancellationToken cancellationToken = default);

    /// <summary>The value of <paramref name="key"/> for many entities in one query, e.g. for a list; entities without it are missing from the result.</summary>
    Task<IReadOnlyDictionary<Guid, T?>> GetManyAsync<T>(Type entityType, IEnumerable<Guid> entityIds, string key, CancellationToken cancellationToken = default);

    /// <summary>Adds or replaces <paramref name="key"/>; the entity's other attributes stay. <c>null</c> removes the key.</summary>
    Task SetAsync<T>(Type entityType, Guid entityId, string key, T? value, CancellationToken cancellationToken = default);

    /// <summary>Removes <paramref name="key"/>; <c>false</c> when there was none.</summary>
    Task<bool> RemoveAsync(Type entityType, Guid entityId, string key, CancellationToken cancellationToken = default);
}

/// <summary><see cref="IExtendedAttributes"/> with the entity itself instead of its type and id, and the typed value of a loaded attribute.</summary>
public static class ExtendedAttributesExtensions
{
    public static Task<T?> GetAsync<T>(this IExtendedAttributes attributes, object entity, string key, CancellationToken cancellationToken = default) =>
        attributes.GetAsync<T>(entity.GetType(), IdOf(entity), key, cancellationToken);

    public static Task<IReadOnlyDictionary<string, ExtendedAttributeDto>> GetAllAsync(this IExtendedAttributes attributes, object entity, CancellationToken cancellationToken = default) =>
        attributes.GetAllAsync(entity.GetType(), IdOf(entity), cancellationToken);

    public static Task SetAsync<T>(this IExtendedAttributes attributes, object entity, string key, T? value, CancellationToken cancellationToken = default) =>
        attributes.SetAsync(entity.GetType(), IdOf(entity), key, value, cancellationToken);

    public static Task<bool> RemoveAsync(this IExtendedAttributes attributes, object entity, string key, CancellationToken cancellationToken = default) =>
        attributes.RemoveAsync(entity.GetType(), IdOf(entity), key, cancellationToken);

    /// <summary>The attribute's value converted to <typeparamref name="T"/> like <see cref="IExtendedAttributes.GetAsync{T}"/> does.</summary>
    public static T? GetValue<T>(this ExtendedAttributeDto attribute) =>
        ExtendedAttributeStore.Read<T>(attribute.Type, attribute.Text, attribute.Decimal, attribute.DateTime, attribute.Json);

    private static Guid IdOf(object entity) =>
        entity.GetType().GetProperty("Id")?.GetValue(entity) as Guid?
        ?? throw new ArgumentException($"{entity.GetType().Name} has no Guid Id.", nameof(entity));
}
