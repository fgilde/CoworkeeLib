using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// Two definitions compared by property (by id, so a renamed one is one change): added, removed, or changed with every member that differs, from and
/// to. Shows what is in the definitions; whether a change needed a version is the server's judgement (the publish preview).
/// </summary>
public partial class VersionDiffView
{
    public enum PropertyChange
    {
        Added,
        Removed,
        Changed,
    }

    public sealed record Member(string Name, string? From, string? To);

    public sealed record Change(PropertyChange Kind, string Name, IReadOnlyList<Member> Members);

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public DynamicSchemaDefinition? From { get; set; }

    [Parameter, EditorRequired] public DynamicSchemaDefinition To { get; set; } = DynamicSchemaDefinition.Empty;

    /// <summary>The properties of <paramref name="to"/> in their order, then those only <paramref name="from"/> has.</summary>
    public static IReadOnlyList<Change> Compare(DynamicSchemaDefinition? from, DynamicSchemaDefinition to)
    {
        var before = (from?.Properties ?? []).ToDictionary(p => p.Id);
        var changes = new List<Change>();
        foreach (var property in to.Properties.OrderBy(p => p.Group, StringComparer.Ordinal).ThenBy(p => p.Order))
        {
            if (!before.Remove(property.Id, out var old))
            {
                changes.Add(new(PropertyChange.Added, property.Name, []));
            }
            else if (Members(old, property) is { Count: > 0 } members)
            {
                changes.Add(new(PropertyChange.Changed, property.Name, members));
            }
        }

        return [.. changes, .. before.Values.Select(p => new Change(PropertyChange.Removed, p.Name, []))];
    }

    // by the JSON of the two: every member the definition has, also those a newer library wrote
    private static List<Member> Members(DynamicPropertyDefinition from, DynamicPropertyDefinition to)
    {
        var (a, b) = (Json(from), Json(to));
        return [.. a.Keys.Union(b.Keys).Order(StringComparer.Ordinal)
            .Select(name => new Member(name, a.GetValueOrDefault(name), b.GetValueOrDefault(name))).Where(m => m.From != m.To)];

        static Dictionary<string, string?> Json(DynamicPropertyDefinition property) => JsonSerializer.SerializeToElement(property, CoworkeeJson.Web).EnumerateObject()
            .Where(member => member.Value.ValueKind != JsonValueKind.Null)
            .ToDictionary(member => member.Name, member => member.Value.ValueKind == JsonValueKind.String ? member.Value.GetString() : member.Value.GetRawText());
    }
}
