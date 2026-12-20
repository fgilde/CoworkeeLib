using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;

namespace Coworkee.DynamicEntities.Api;

/// <summary>
/// The records of the published schemas in code of the app (scoped). Everything acts as the current user (<c>ICurrentUser</c>): reads see the rows
/// the user may see, writes go through the record commands with their validation, permissions, audit trail and realtime messages.
/// </summary>
public interface IDynamicEntities
{
    /// <param name="name">The entity set (<c>Moves</c>) or the key of the schema (<c>Move</c>), without regard to case.</param>
    IDynamicSet Set(string name);

    /// <summary>The records as <typeparamref name="T"/>, a type the developer owns: mapped by property name when it is first used.</summary>
    IDynamicSet<T> Set<T>(string name)
        where T : class;

    /// <summary>The schema as this host serves it, all its properties; null when no published schema has that key or set.</summary>
    DynamicSchemaDescriptionDto? Schema(string keyOrSet);
}

/// <summary>The records of one set, read and written by the names of the properties.</summary>
public interface IDynamicSet
{
    string Name { get; }

    /// <summary>The record, if the user may see it; null otherwise.</summary>
    Task<IDynamicRecord?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>A new record of the current version (<see cref="DynamicRecords.From"/> reads <paramref name="values"/>); its key.</summary>
    /// <exception cref="DynamicRecordException">The command refused it.</exception>
    Task<Guid> CreateAsync(object values, CancellationToken cancellationToken = default);

    /// <summary>Saves what <paramref name="change"/> sets on the record (only the values that changed are sent).</summary>
    /// <exception cref="DynamicRecordException">No such record, or the command refused it.</exception>
    Task UpdateAsync(Guid id, Action<IDynamicRecord> change, CancellationToken cancellationToken = default);

    /// <exception cref="DynamicRecordException">No such record, or the command refused it.</exception>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    IDynamicQuery Query();
}

/// <summary>
/// A query in the syntax of System.Linq.Dynamic.Core over the members of the record type: <c>Where("Status == @0 and Volume &gt; @1", "Open", 5)</c>.
/// A reference is its key member (<c>CustomerId</c>); a property named like a word of that syntax (<c>Parent</c>, <c>It</c>, <c>Root</c>) is written <c>it.Parent</c>.
/// </summary>
public interface IDynamicQuery
{
    IDynamicQuery Where(string predicate, params object?[] args);

    /// <param name="ordering">e.g. <c>"Number desc, Volume"</c>.</param>
    IDynamicQuery OrderBy(string ordering);

    IDynamicQuery Take(int count);

    Task<IReadOnlyList<IDynamicRecord>> ToListAsync(CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The records of a set as <typeparamref name="T"/>: its settable properties, or the parameters of its constructor, by name (an <c>Id</c> is
/// optional; a reference is its key, <c>Guid?</c>). The first use throws <see cref="InvalidOperationException"/> naming every property the schema
/// lacks or whose type does not fit.
/// </summary>
public interface IDynamicSet<T>
    where T : class
{
    /// <summary>A projection of the record type: <c>Where</c> and <c>OrderBy</c> on <typeparamref name="T"/> become SQL.</summary>
    IQueryable<T> Query();

    Task<T?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>A new record from the values of <typeparamref name="T"/> that are not null (<c>Id</c> left out).</summary>
    Task<Guid> CreateAsync(T values, CancellationToken cancellationToken = default);
}

/// <summary>A write of the developer API was refused: the errors of the command (code, message, and per property in <see cref="Error.Details"/>).</summary>
public sealed class DynamicRecordException(IReadOnlyList<Error> errors)
    : Exception(string.Join(" ", errors.Select(e => $"{e.Code}: {e.Message}{Details(e)}")))
{
    public IReadOnlyList<Error> Errors { get; } = errors;

    private static string Details(Error error) =>
        error.Details is { Count: > 0 } details ? " (" + string.Join("; ", details.Select(d => $"{d.Key}: {string.Join(" ", d.Value)}")) + ")" : string.Empty;
}
