namespace Coworkee.OData;

/// <summary>Something that names an entity set: its kind (e.g. <c>api-binding</c>, for the texts of the UI) and its name for people.</summary>
public sealed record EntitySetUse(string Kind, string Name);

/// <summary>
/// What of a module still names an entity set (a binding, a rule). A set that goes for good, e.g. the records of a dynamic schema deleted for good,
/// waits until nothing names it: a module that keeps the name of a set registers one (scoped).
/// </summary>
public interface IEntitySetUsage
{
    /// <summary>What names <paramref name="entitySet"/>, in all tenants; empty when nothing does.</summary>
    Task<IReadOnlyList<EntitySetUse>> UsesAsync(string entitySet, CancellationToken cancellationToken);
}
