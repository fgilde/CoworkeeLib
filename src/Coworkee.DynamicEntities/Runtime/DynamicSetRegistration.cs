using System.Reflection;
using System.Text.Json;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Domain;
using Coworkee.OData;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// A published schema as an entity set of the library: what <see cref="ODataEntityRegistry.AddOrReplace"/> gets for it. This is the one place a
/// set is described for the library; what else follows the sets (files, history, search, webhooks, alerts, reports, data transfer) reads the
/// registry or is registered next to the call in <see cref="DynamicRuntime"/>.
/// </summary>
internal sealed class DynamicSetRegistration
{
    private readonly List<(string Member, FacetMode Mode, string? Display)> _facets = [];
    private readonly List<string> _search = [];

    /// <param name="served">Whether the schema of this key is an entity set: nothing leads to the records of one that is none.</param>
    public DynamicSetRegistration(DynamicSetModel set, DynamicModelSnapshot snapshot, Func<string, bool> served)
    {
        var schema = set.Schema;
        var current = set.Definition(schema.CurrentVersion);
        bool Has(string member) => set.ClrType.GetProperty(member) is not null;

        // what no record can have a value in, and what the library keeps for itself
        var hidden = new HashSet<string>(StringComparer.Ordinal) { nameof(DynamicRecord.ChildVersions) };
        foreach (var column in DynamicColumnPlan.Unused(set.Columns, set.Definitions.Values))
        {
            if (set.Members.TryGetValue(column.Id, out var member))
            {
                hidden.UnionWith(DynamicNames.Members(member, column.Type, column.BelongsTo).Where(Has));
            }
        }

        // a schema that is no set (archived, its name taken by the app's code, refused by the library): nothing leads to its records, the key stays
        hidden.UnionWith(set.ClrType.GetProperties()
            .Where(p => typeof(DynamicRecord).IsAssignableFrom(p.PropertyType) && !(snapshot.Find(p.PropertyType) is { } target && served(target.Schema.Key)))
            .Select(p => p.Name));

        // a column holds the values of all versions: the permission of the current property, else of the last version that asked for one
        var guarded = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in set.Columns)
        {
            var permission = current.Properties.FirstOrDefault(p => p.ColumnId == column.Id) is { } now
                ? now.ReadPermission
                : set.Definitions.OrderByDescending(d => d.Key).SelectMany(d => d.Value.Properties).FirstOrDefault(p => p.ColumnId == column.Id && p.ReadPermission is not null)?.ReadPermission;
            if (!string.IsNullOrWhiteSpace(permission) && set.Members.TryGetValue(column.Id, out var member))
            {
                foreach (var name in DynamicNames.Members(member, column.Type, column.BelongsTo).Where(n => Has(n) && !hidden.Contains(n)))
                {
                    guarded[name] = permission;
                }
            }
        }

        foreach (var property in current.Properties)
        {
            if (set.MemberOf(schema.CurrentVersion, property.Name) is not { } member || hidden.Contains(member))
            {
                continue;
            }

            // a reference to a set of the app's code has its key only: no navigation, no facet
            if (property.Facet != FacetMode.Off && Has(member))
            {
                // a value list's facet has the keys of its values: the client shows their titles (DynamicEntitiesTopics.ValueDisplay)
                _facets.Add((member, property.Facet, property.Type == DynamicPropertyType.ValueList ? DynamicEntitiesTopics.ValueDisplay : null));
                // the type has the facet (DynamicTypeBuilder); its label follows the title without a new type
                DynamicTypeBuilder.FacetLabels[(set.ClrType, member)] = property.Titles.GetValueOrDefault("en") is { Length: > 0 } label ? label : property.Name;
            }

            if (property.Searchable && set.ClrType.GetProperty(member)?.PropertyType == typeof(string))
            {
                _search.Add(member);
            }
        }

        // the first field is the title of a hit of the global search: the display when the schema renders one
        _search.Insert(string.IsNullOrWhiteSpace(schema.DisplayTemplate) ? _search.Count : 0, nameof(DynamicRecord.Display));

        Key = schema.Key;
        ClrType = set.ClrType;
        // the permission the type is sent with: the schema's own, or the one of the schema it belongs to
        var view = set.ClrType.GetCustomAttribute<RealtimeAttribute>()!.Permission;
        Holder = snapshot.Sets.FirstOrDefault(s => DynamicEntitiesPermissions.View(s.Schema.Key) == view)?.Schema.Key ?? schema.Key;
        Registration = new ODataEntityRegistration(set.ClrType, schema.EntitySet, view, [.. hidden.Order(StringComparer.Ordinal)])
        {
            ProtectedProperties = guarded,
            DisplayName = Title(schema),
            Titles = Titles(schema),
            Documents = schema.Documents,
            Webhooks = schema.Webhooks,
        };
        (History, Search, Icon) = (schema.History, schema.Search, schema.Icon);
        Files = [.. current.Properties.Where(p => p.Type == DynamicPropertyType.Files).Select(p => p.Name)];
        FilePermissions = current.Properties.Where(p => p.Type == DynamicPropertyType.Files && (p.ReadPermission ?? p.WritePermission) is not null)
            .ToDictionary(p => p.Name, p => (p.ReadPermission, p.WritePermission), StringComparer.Ordinal);
        Signature = string.Join('|', Registration.Permission, Registration.DisplayName, schema.Titles, Registration.Documents, string.Join(',', Registration.HiddenProperties),
            string.Join(',', guarded.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Value}")), string.Join(',', _facets), string.Join(',', _search),
            Registration.Webhooks, History, Search, Icon, string.Join(',', Files), string.Join(',', FilePermissions.Select(f => $"{f.Key}:{f.Value.Read}:{f.Value.Write}")));
    }

    public string Key { get; }

    public Type ClrType { get; }

    /// <summary>The key of the schema whose permissions the set has: its own, or the one it belongs to (<see cref="DynamicPermissionMode.Owner"/>).</summary>
    public string Holder { get; }

    /// <summary>The records show their history and go back to an earlier state (Coworkee.Auditing).</summary>
    public bool History { get; }

    /// <summary>The records are found by the global search.</summary>
    public bool Search { get; }

    public string? Icon { get; }

    /// <summary>The Files properties of the current version: one attachment slot each.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>The read and write permissions of the Files properties that have one: their files follow them.</summary>
    public IReadOnlyDictionary<string, (string? Read, string? Write)> FilePermissions { get; }

    public ODataEntityRegistration Registration { get; }

    /// <summary>Everything of the registration but the type: equal text and equal type, nothing to register again.</summary>
    public string Signature { get; }

    public void Configure(ODataRuntimeSet set)
    {
        foreach (var (member, mode, display) in _facets)
        {
            set.Facet(member, facet => (facet.View, facet.Display) = (mode == FacetMode.Range ? FacetView.Range : FacetView.Auto, display));
        }

        set.Search([.. _search]);
        set.Import(Records.DynamicImport.For(Registration.EntitySet, ClrType));
    }

    /// <summary>The English title of a schema, as the library's texts are keyed; null without one.</summary>
    internal static string? Title(DynamicSchema schema) => Titles(schema)?.GetValueOrDefault("en") is { Length: > 0 } title ? title : null;

    internal static IReadOnlyDictionary<string, string>? Titles(DynamicSchema schema)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(schema.Titles, DynamicDefinitionJson.Options) is { } titles
                ? new Dictionary<string, string>(titles, StringComparer.OrdinalIgnoreCase)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
