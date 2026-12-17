using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.OData.Transfer;

/// <summary>
/// Columns of an entity that are no properties of its own, e.g. the values of the user fields stored in one JSON column: exports write one column per
/// entry, imports read them into a member of the import's row. Register implementations scoped.
/// </summary>
public interface IODataDynamicColumns
{
    Type EntityType { get; }

    /// <summary>The entity's properties these columns stand for; exports leave them out.</summary>
    IReadOnlyList<string> Replaces { get; }

    Task<IReadOnlyList<ODataDynamicColumn>> ColumnsAsync(CancellationToken cancellationToken);
}

/// <summary>A column of <see cref="IODataDynamicColumns"/>.</summary>
/// <param name="Name">The column's name in exports (<c>columns=</c>) and the key in <paramref name="ImportMember"/>.</param>
/// <param name="Label">The name for people: documents and the import's column matching.</param>
/// <param name="Type">The CLR type an import turns a cell into (the culture and typed Excel cells as for any column).</param>
/// <param name="Export">The value of an entity.</param>
/// <param name="ImportMember">The JSON object member of the import's row the values go to.</param>
/// <param name="Import">The stored value of a converted cell, or the error; <see cref="ODataDynamicColumns.Leave"/> writes nothing.</param>
public sealed record ODataDynamicColumn(
    string Name, string Label, Type Type, Func<object, object?> Export, string ImportMember, Func<object?, (JsonNode? Value, string? Error)> Import);

public static class ODataDynamicColumns
{
    /// <summary>What <see cref="ODataDynamicColumn.Import"/> answers for a cell that leaves the stored value as it is.</summary>
    public static JsonNode Leave { get; } = JsonValue.Create("coworkee:leave");

    /// <summary>The columns of every source registered for <paramref name="entityType"/>.</summary>
    public static async Task<IReadOnlyList<ODataDynamicColumn>> ForAsync(IServiceProvider services, Type entityType, CancellationToken cancellationToken)
    {
        var columns = new List<ODataDynamicColumn>();
        foreach (var source in Sources(services, entityType))
        {
            columns.AddRange(await source.ColumnsAsync(cancellationToken));
        }

        return columns;
    }

    /// <summary>The properties of <paramref name="entityType"/> its dynamic columns stand for.</summary>
    public static IReadOnlyList<string> Replaced(IServiceProvider services, Type entityType) => [.. Sources(services, entityType).SelectMany(s => s.Replaces).Distinct()];

    /// <summary><paramref name="columns"/> without those named like a regular column, which win.</summary>
    internal static IReadOnlyList<ODataDynamicColumn> Without(IServiceProvider services, IReadOnlyList<ODataDynamicColumn> columns, IEnumerable<string> regular, Type entityType)
    {
        var names = regular.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(ODataDynamicColumns));
        return
        [
            .. columns.Where(c =>
            {
                if (!names.Contains(c.Name))
                {
                    return true;
                }

                logger?.LogWarning("The dynamic column {Column} of {Entity} has the name of a regular column and is left out.", c.Name, entityType.Name);
                return false;
            }),
        ];
    }

    private static IEnumerable<IODataDynamicColumns> Sources(IServiceProvider services, Type entityType) =>
        services.GetServices<IODataDynamicColumns>().Where(s => s.EntityType == entityType);
}
