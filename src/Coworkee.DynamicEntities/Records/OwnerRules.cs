using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Records;

/// <summary>
/// "Belongs to": a record under another one. The owner pins, when it is created, the version of each schema whose records belong to it
/// (<see cref="DynamicRecord.ChildVersions"/>); a new record under it takes that version, whatever was published since, until the owner is
/// raised. A record stays with its owner, and leaves with it.
/// </summary>
internal static class OwnerRules
{
    /// <summary>The property of a version by which its records belong to another record.</summary>
    public static DynamicPropertyDefinition? Belongs(DynamicSchemaDefinition definition) => definition.Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true });

    /// <summary>The schemas whose records belong to those of <paramref name="key"/>; what a schema belongs to never changes once it is published.</summary>
    public static IEnumerable<DynamicSetModel> Children(DynamicModelSnapshot snapshot, string key) =>
        snapshot.Sets.Where(s => Belongs(s.Definition(s.Schema.CurrentVersion))?.Reference!.Target == key);

    /// <summary>What a record of <paramref name="key"/> pins now: the current version of each schema under it; null when there is none.</summary>
    public static string? Pin(DynamicModelSnapshot snapshot, string key) =>
        Children(snapshot, key).OrderBy(c => c.Schema.Key, StringComparer.Ordinal).ToDictionary(c => c.Schema.Key, c => c.Schema.CurrentVersion) is { Count: > 0 } pins
            ? JsonSerializer.Serialize(pins)
            : null;

    /// <summary>The pins of a record; a text that is none pins nothing.</summary>
    public static IReadOnlyDictionary<string, int> Pins(string? childVersions)
    {
        try
        {
            return childVersions is null ? [] : JsonSerializer.Deserialize<Dictionary<string, int>>(childVersions) ?? [];
        }
        catch (JsonException)
        {
            return new Dictionary<string, int>();
        }
    }

    /// <summary>
    /// The version a record of <paramref name="child"/> under <paramref name="owner"/> has: the one the owner pinned, when the host knows it.
    /// An owner older than the schema pinned nothing: the current version.
    /// </summary>
    public static int VersionUnder(DynamicRecord owner, DynamicSetModel child) =>
        Pins(owner.ChildVersions).TryGetValue(child.Schema.Key, out var pinned) && child.Definitions.ContainsKey(pinned) ? pinned : child.Schema.CurrentVersion;
}
