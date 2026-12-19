using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Formulas;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.ValueLists;

/// <summary>A schema with all its definitions (versions and draft) as far as this library reads them, and its display template.</summary>
internal sealed record SchemaUses(string Key, IReadOnlyList<DynamicSchemaDefinition> Definitions, string? DisplayTemplate)
{
    public IEnumerable<Formula> Formulas => Definitions.SelectMany(d => d.Properties).Select(p => p.Formula).OfType<string>()
        .Select(text => Formula.TryParse(text, out var formula, out _) ? formula : null).OfType<Formula>();
}

/// <summary>
/// Who uses a value list or a constant, over every version and draft of every schema: what may not be removed, and which schemas a change has to be
/// computed again for. Errs on the side of "used": an attribute counts as read when a path ends in it behind a property of the list's name.
/// </summary>
internal static class FormulaUses
{
    public static async Task<IReadOnlyList<SchemaUses>> LoadAsync(CoworkeeDbContext db, CancellationToken cancellationToken)
    {
        var schemas = await db.Set<DynamicSchema>().AsNoTracking().Select(s => new { s.Id, s.Key, s.Draft, s.DisplayTemplate }).ToListAsync(cancellationToken);
        var versions = (await db.Set<DynamicSchemaVersion>().AsNoTracking().Select(v => new { v.SchemaId, v.Definition }).ToListAsync(cancellationToken)).ToLookup(v => v.SchemaId, v => v.Definition);
        return [.. schemas.Select(s => new SchemaUses(s.Key, [.. versions[s.Id].Append(s.Draft).OfType<string>().Select(Read).OfType<DynamicSchemaDefinition>()], s.DisplayTemplate))];
    }

    /// <summary>Whether a property of any version or draft names the list.</summary>
    public static bool Names(IReadOnlyList<SchemaUses> schemas, string list) => schemas.Any(s => Properties(s, list).Any());

    /// <summary>The attributes of the list formulas read (by name, without regard to case).</summary>
    public static IReadOnlySet<string> Attributes(IReadOnlyList<SchemaUses> schemas, string list)
    {
        var names = schemas.SelectMany(s => Properties(s, list)).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return schemas.SelectMany(s => s.Formulas).SelectMany(f => f.Paths).Where(p => p.Segments.Count > 1 && names.Contains(p.Segments[^2]))
            .Select(p => p.Segments[^1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The schemas whose records change when the list changes: they name it and have formulas or a display, or their formulas read a property of its name.</summary>
    public static IEnumerable<string> Reading(IReadOnlyList<SchemaUses> schemas, string list)
    {
        var names = schemas.SelectMany(s => Properties(s, list)).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return schemas.Where(s => (Properties(s, list).Any() && (s.Formulas.Any() || s.DisplayTemplate is { Length: > 0 }))
                                  || s.Formulas.SelectMany(f => f.Paths).Any(p => p.Segments.Any(names.Contains)))
            .Select(s => s.Key);
    }

    /// <summary>The schemas whose formulas read the constant.</summary>
    public static IEnumerable<string> ReadingConstant(IReadOnlyList<SchemaUses> schemas, string name) =>
        schemas.Where(s => s.Formulas.Any(f => f.Constants.Contains(name, StringComparer.OrdinalIgnoreCase))).Select(s => s.Key);

    private static IEnumerable<DynamicPropertyDefinition> Properties(SchemaUses schema, string list) =>
        schema.Definitions.SelectMany(d => d.Properties).Where(p => p.Type == DynamicPropertyType.ValueList && string.Equals(p.ValueList, list, StringComparison.OrdinalIgnoreCase));

    private static DynamicSchemaDefinition? Read(string text)
    {
        try
        {
            return DynamicDefinitionJson.Parse(text);
        }
        catch (JsonException)
        {
            // a definition this library cannot read names nothing it could know of
            return null;
        }
    }
}
