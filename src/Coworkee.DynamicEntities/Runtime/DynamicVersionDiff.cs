using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>What changed. From <see cref="TitleChanged"/> on a change is cosmetic: it needs no new version.</summary>
public enum DynamicChangeKind
{
    Added,
    Removed,
    Renamed,
    Retyped,
    RequiredChanged,

    /// <summary>Everything else that changes what a value may be or where it shows: default, unique, range, length, pattern, choices, facet, search, index, permissions, and members this library does not know.</summary>
    RuleChanged,

    /// <summary>The target of a reference or its "belongs to".</summary>
    RelationChanged,
    FormulaChanged,
    TitleChanged,
    DescriptionChanged,
    OrderChanged,

    /// <summary>The group of a property, or a group itself (then without a property id, named by the group).</summary>
    GroupChanged,

    /// <summary>Whether the property is a column of the list.</summary>
    ListDefaultChanged,
    AiHintChanged,
}

/// <param name="PropertyId">Empty for a change of a group or of the definition itself.</param>
/// <param name="Name">The name the property has now (a removed one: had).</param>
/// <param name="From">What it was: a name, a type, or the JSON of the member; null: nothing.</param>
/// <param name="Cosmetic">Applies to the draft and the current version at once.</param>
public sealed record DynamicChange(DynamicChangeKind Kind, Guid PropertyId, string Name, string? From, string? To, bool Cosmetic);

public sealed record DynamicDiff(IReadOnlyList<DynamicChange> Changes)
{
    /// <summary>No change needs a new version (also: no change at all).</summary>
    public bool Cosmetic => Changes.All(change => change.Cosmetic);
}

/// <summary>Compares definitions. Never as records (their lists and texts compare by reference): member by member in their stored form, or the whole canonical text.</summary>
public static class DynamicVersionDiff
{
    /// <summary>
    /// The changes from one definition to the next, by property id; <paramref name="from"/> null: the first version. The place of a property in the
    /// list and the column a publish gave it are no change. Both have passed <see cref="DynamicDefinitionRules.Check"/>.
    /// </summary>
    public static DynamicDiff Compare(DynamicSchemaDefinition? from, DynamicSchemaDefinition to)
    {
        var changes = new List<DynamicChange>();
        var before = new Dictionary<Guid, DynamicPropertyDefinition>();
        foreach (var property in from?.Properties ?? [])
        {
            before.TryAdd(property.Id, property);
        }

        foreach (var property in to.Properties)
        {
            if (before.Remove(property.Id, out var old))
            {
                Members(old, property, changes);
            }
            else
            {
                changes.Add(Change(DynamicChangeKind.Added, property, null, property.Type.ToString()));
            }
        }

        changes.AddRange(before.Values.Select(gone => Change(DynamicChangeKind.Removed, gone, gone.Type.ToString(), null)));

        var (oldGroups, newGroups) = (Texts(from?.Groups.Select(g => (g.Name, Node(g)))), Texts(to.Groups.Select(g => (g.Name, Node(g)))));
        changes.AddRange(Differences(oldGroups, newGroups).Select(d => new DynamicChange(DynamicChangeKind.GroupChanged, Guid.Empty, d.Name, d.From, d.To, true)));
        // members of the definition itself this library does not know: it cannot tell what they mean
        var (oldExtra, newExtra) = (Texts(from?.Extra?.Select(e => (e.Key, Node(e.Value)))), Texts(to.Extra?.Select(e => (e.Key, Node(e.Value)))));
        changes.AddRange(Differences(oldExtra, newExtra).Select(d => new DynamicChange(DynamicChangeKind.RuleChanged, Guid.Empty, d.Name, d.From, d.To, false)));
        return new(changes);
    }

    /// <summary>
    /// The text every equal definition has: <c>Serialize(Parse(text))</c>. A definition of a newer library fails with <see cref="DynamicDefinitionRules.Newer"/>
    /// (it is never compared, so never changed), a text that is none with <see cref="DynamicDefinitionRules.DefinitionInvalid"/>.
    /// </summary>
    public static Result<string> Canonical(string text)
    {
        try
        {
            return DynamicDefinitionJson.Serialize(DynamicDefinitionJson.Parse(text));
        }
        catch (DynamicDefinitionNewerException)
        {
            return DynamicDefinitionRules.Newer;
        }
        catch (JsonException e)
        {
            return new Error(DynamicDefinitionRules.DefinitionInvalid, $"The text is no definition of a schema: {e.Message}", ErrorKind.Validation);
        }
    }

    /// <summary>Whether two stored or imported texts are the same definition: their canonical texts are equal.</summary>
    public static Result<bool> Same(string left, string right) => IsPrefix([left], [right]);

    /// <summary>
    /// R17: whether the versions an installation has are the start of the incoming ones, version by version in their canonical text. Then an import
    /// appends the rest; else the incoming current definition becomes the draft.
    /// </summary>
    public static Result<bool> IsPrefix(IReadOnlyList<string> existing, IReadOnlyList<string> incoming)
    {
        var texts = new List<string>(existing.Count + incoming.Count);
        foreach (var text in existing.Concat(incoming))
        {
            var canonical = Canonical(text);
            if (!canonical.IsSuccess)
            {
                return canonical.Error;
            }

            texts.Add(canonical.Value);
        }

        return existing.Count <= incoming.Count && texts.Take(existing.Count).SequenceEqual(texts.Skip(existing.Count).Take(existing.Count), StringComparer.Ordinal);
    }

    private static void Members(DynamicPropertyDefinition old, DynamicPropertyDefinition now, List<DynamicChange> changes)
    {
        var (before, after) = (Texts(Node(old)!.AsObject().Select(m => (m.Key, m.Value))), Texts(Node(now)!.AsObject().Select(m => (m.Key, m.Value))));
        changes.AddRange(Differences(before, after).Where(d => d.Name != "columnId").Select(d => Change(KindOf(d.Name), now, d.From, d.To)));
    }

    /// <summary>By the name of the member in the stored text. A member that is not listed is not cosmetic: a new one needs a publish until it is put here.</summary>
    private static DynamicChangeKind KindOf(string member) => member switch
    {
        "name" => DynamicChangeKind.Renamed,
        "type" => DynamicChangeKind.Retyped,
        "required" => DynamicChangeKind.RequiredChanged,
        "reference" => DynamicChangeKind.RelationChanged,
        "formula" => DynamicChangeKind.FormulaChanged,
        "titles" => DynamicChangeKind.TitleChanged,
        "descriptions" => DynamicChangeKind.DescriptionChanged,
        "order" => DynamicChangeKind.OrderChanged,
        "group" => DynamicChangeKind.GroupChanged,
        "showInList" => DynamicChangeKind.ListDefaultChanged,
        "ai" => DynamicChangeKind.AiHintChanged,
        _ => DynamicChangeKind.RuleChanged,
    };

    private static DynamicChange Change(DynamicChangeKind kind, DynamicPropertyDefinition property, string? from, string? to) =>
        new(kind, property.Id, property.Name, from, to, kind >= DynamicChangeKind.TitleChanged);

    private static JsonNode? Node<T>(T value) => JsonSerializer.SerializeToNode(value, DynamicDefinitionJson.Options);

    /// <summary>A text as it is, everything else as its JSON.</summary>
    private static Dictionary<string, string> Texts(IEnumerable<(string Name, JsonNode? Value)>? members)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in members ?? [])
        {
            if (value is not null)
            {
                texts.TryAdd(name, value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString());
            }
        }

        return texts;
    }

    private static IEnumerable<(string Name, string? From, string? To)> Differences(Dictionary<string, string> before, Dictionary<string, string> after) =>
        before.Keys.Union(after.Keys).Select(name => (Name: name, From: before.GetValueOrDefault(name), To: after.GetValueOrDefault(name))).Where(d => !string.Equals(d.From, d.To, StringComparison.Ordinal));
}
