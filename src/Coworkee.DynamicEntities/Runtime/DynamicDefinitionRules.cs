using System.Text.RegularExpressions;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.OData;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>What a definition is checked against: the schema it belongs to and what the app has. The sets of names are compared without regard to case, whatever comparer they have.</summary>
/// <param name="OtherKeys">The keys of the other schemas, archived ones included.</param>
/// <param name="OtherEntitySets">The entity sets of the other schemas.</param>
/// <param name="CompiledTypeNames">The CLR names of the app's compiled entities (audit and realtime name an entity by it, R4).</param>
/// <param name="KnownTargets">What a reference may point to: schema keys and compiled entity sets, by their exact name.</param>
/// <param name="KnownPermissions">The permissions that exist, compared as the set compares.</param>
public sealed record DynamicCheckContext(
    string Key, string EntitySet, IReadOnlySet<string> OtherKeys, IReadOnlySet<string> OtherEntitySets, IReadOnlySet<string> CompiledTypeNames, IReadOnlySet<string> KnownTargets,
    IReadOnlySet<string> KnownPermissions)
{
    /// <summary>The names of the app's compiled entity sets.</summary>
    public required IReadOnlySet<string> CompiledEntitySets { get; init; }

    /// <summary>The names another feature reads as its own (<see cref="DynamicDefinitionRules.Reserved"/>).</summary>
    public required IReadOnlySet<string> ReservedNames { get; init; }

    /// <summary>Per other schema that belongs to one: its key and the key of the schema it belongs to (current version, else draft).</summary>
    public required IReadOnlyDictionary<string, string> OwnerKeys { get; init; }

    /// <summary>The columns the schema's table has (<c>DynamicSchema.Columns</c>); empty before the first publish.</summary>
    public required IReadOnlyList<DynamicColumn> AppliedColumns { get; init; }

    /// <summary>The id of the property the records belong to by the current version; null: by none, or nothing is published.</summary>
    public required Guid? CurrentOwnerPropertyId { get; init; }

    /// <summary>Whether the schema's table has a record, deleted ones included.</summary>
    public required bool HasRecords { get; init; }

    /// <summary>The value lists of the installation: key and attributes.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<DynamicListAttribute>> ValueLists { get; init; } = new Dictionary<string, IReadOnlyList<DynamicListAttribute>>();

    /// <summary>The names of the constants of the installation (<c>const("Name")</c>).</summary>
    public IReadOnlySet<string> Constants { get; init; } = new HashSet<string>();

    /// <summary>Per published schema (by key): the definition of its current version; what formulas of this schema may read of it.</summary>
    public IReadOnlyDictionary<string, DynamicSchemaDefinition> Definitions { get; init; } = new Dictionary<string, DynamicSchemaDefinition>();

    /// <summary>Per published schema: its entity set and its key (<c>children("Positions")</c> names either).</summary>
    public IReadOnlyDictionary<string, string> EntitySetKeys { get; init; } = new Dictionary<string, string>();

    public DynamicGroupingStyle GroupingStyle { get; init; }

    public DynamicPermissionMode PermissionMode { get; init; }

    public DynamicSchemaSource Source { get; init; }

    /// <summary>The display template of the schema (<c>DynamicSchema.DisplayTemplate</c>).</summary>
    public string? DisplayTemplate { get; init; }

    /// <summary>Per published schema: the names of its current version that the display of a record must not show (<see cref="DynamicDefinitionRules.Restricted"/>).</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> RestrictedMembers { get; init; } = new Dictionary<string, IReadOnlySet<string>>();
}

/// <summary>
/// The rules a schema passes before it is saved or published. No database: the caller collects what exists. Every error is a validation error with a
/// code of its own and the name it is about in <see cref="Error.Details"/>.
/// </summary>
public static class DynamicDefinitionRules
{
    public const string NameTaken = "dynamic.name_taken";

    public const string IdInvalid = "dynamic.id_invalid";

    public const string GroupInvalid = "dynamic.group_invalid";

    public const string EnumInvalid = "dynamic.enum_invalid";

    public const string ReferenceTarget = "dynamic.reference_target";

    public const string BelongsTo = "dynamic.belongs_to";

    public const string OwnerMissing = "dynamic.owner_missing";

    public const string PermissionUnknown = "dynamic.permission_unknown";

    public const string FormulaRequired = "dynamic.formula_required";

    public const string LengthInvalid = "dynamic.length_invalid";

    public const string RangeInvalid = "dynamic.range_invalid";

    public const string PatternInvalid = "dynamic.pattern_invalid";

    public const string ChoicesInvalid = "dynamic.choices_invalid";

    public const string IndexInvalid = "dynamic.index_invalid";

    /// <summary>The default of a property is no value of its type.</summary>
    public const string DefaultInvalid = "dynamic.default_invalid";

    /// <summary>The display template names a property not everyone who sees a record may read.</summary>
    public const string DisplayRestricted = "dynamic.display_restricted";

    /// <summary>A formula that cannot be read or names what does not exist.</summary>
    public const string FormulaInvalid = "dynamic.formula_invalid";

    /// <summary>A formula on a property whose values a formula cannot give (choice, reference, value list, files).</summary>
    public const string FormulaType = "dynamic.formula_type";

    /// <summary>Formulas that read each other.</summary>
    public const string FormulaCycle = "dynamic.formula_cycle";

    /// <summary>A formula reads what not everyone who may read the computed property may read.</summary>
    public const string FormulaRestricted = "dynamic.formula_restricted";

    /// <summary>A value list property without a value list of the installation, or another property that names one.</summary>
    public const string ValueListUnknown = "dynamic.value_list_unknown";

    /// <summary>A time series without a period of two dates, with a facet, or another property with a period.</summary>
    public const string SeriesInvalid = "dynamic.series_invalid";

    /// <summary>The text is no definition (<see cref="DynamicVersionDiff.Same"/>).</summary>
    public const string DefinitionInvalid = "dynamic.definition_invalid";

    public const int GroupNameLength = 60;

    /// <summary>Entity sets no schema has: the literal segments of the routes under <c>/api/v1/dynamic/</c> (<c>lookup/{target}</c>, <c>schemas</c>) beside <c>{set}</c>.</summary>
    public static IReadOnlySet<string> RouteNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Lookup", "Schemas" };

    /// <summary>The answer to every attempt to save, publish, change, compare or export a definition of a newer library (<see cref="DynamicDefinitionJson.NewerCode"/>).</summary>
    public static Error Newer { get; } = Error.Conflict(
        DynamicDefinitionJson.NewerCode, "The schema was written by a newer version of the library and cannot be changed by this one. Update the library first.");

    /// <summary>Everything that is wrong with the definition; empty: it may be saved and published. A definition of a newer library gets <see cref="Newer"/> and nothing else.</summary>
    public static IReadOnlyList<Error> Check(DynamicSchemaDefinition definition, DynamicCheckContext context)
    {
        if (definition.IsNewer)
        {
            return [Newer];
        }

        var errors = new List<Error>();
        CheckSchema(context, errors);
        CheckGroups(definition, errors);
        CheckNames(definition, context, errors);
        foreach (var property in definition.Properties)
        {
            CheckProperty(property, definition, context, errors);
        }

        CheckOwner(definition, context, errors);
        CheckDisplay(definition, context, errors);
        FormulaRules.Check(definition, context, errors);
        if (context.PermissionMode == DynamicPermissionMode.Owner && !definition.Properties.Any(p => p.Reference is { BelongsTo: true }))
        {
            errors.Add(Rule(OwnerMissing, "permissionMode", "The schema takes the permissions of the schema it belongs to, and belongs to none."));
        }

        return errors;
    }

    /// <summary>
    /// Those of <paramref name="names"/> (a schema's key and entity set) another feature reads as its own, for <see cref="DynamicCheckContext.ReservedNames"/>:
    /// the rules themselves ask no service.
    /// </summary>
    public static IReadOnlySet<string> Reserved(IEnumerable<IEntitySetNameReservation> reservations, params string[] names) =>
        names.Where(name => reservations.Any(reservation => reservation.IsTaken(name))).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The names of a definition whose values not everyone who sees a record may read: the properties with a read permission and the sensitive
    /// ones (masked in the audit trail), money with its currency. Without regard to case.
    /// </summary>
    public static IReadOnlySet<string> Restricted(DynamicSchemaDefinition definition) =>
        definition.Properties.Where(p => p.Sensitive || p.ReadPermission is { Length: > 0 })
            .SelectMany(p => p.Type == DynamicPropertyType.Money ? new[] { p.Name, p.Name + DynamicNames.CurrencySuffix } : [p.Name])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The display of a record is one text for everyone who sees the record, and the audit trail keeps it as it is: it names no property with a
    /// read permission and no sensitive one, of the record or of a record of another schema it refers to. (A compiled entity is asked when the
    /// display is rendered.)
    /// </summary>
    private static void CheckDisplay(DynamicSchemaDefinition definition, DynamicCheckContext context, List<Error> errors)
    {
        if (context.DisplayTemplate is not { Length: > 0 } template)
        {
            return;
        }

        const string message = "The display template names '{0}', which not everyone who sees a record may read.";
        var restricted = Restricted(definition);
        foreach (var path in Records.RecordDisplay.Paths(template).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var dot = path.IndexOf('.', StringComparison.Ordinal);
            var name = dot < 0 ? path : path[..dot];
            if (restricted.Contains(name)
                || (dot > 0 && definition.Properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Reference is { } reference
                    && context.RestrictedMembers.GetValueOrDefault(reference.Target)?.Contains(path[(dot + 1)..]) == true))
            {
                var text = string.Format(System.Globalization.CultureInfo.InvariantCulture, message, path);
                errors.Add(new(DisplayRestricted, text, ErrorKind.Validation, new Dictionary<string, string[]>(StringComparer.Ordinal) { ["displayTemplate"] = [text] }, message, [path]));
            }
        }
    }

    private static void CheckSchema(DynamicCheckContext context, List<Error> errors)
    {
        foreach (var (field, name) in new[] { ("key", context.Key), ("entitySet", context.EntitySet) })
        {
            if (DynamicNames.CheckSchema(name) is { } code)
            {
                errors.Add(Rule(code, field, $"'{name}' is no name for a schema: a capital letter, then letters and digits (60 at most)."));
            }
            else if (new[] { context.OtherKeys, context.OtherEntitySets, context.CompiledTypeNames, context.CompiledEntitySets, context.ReservedNames, RouteNames }.Any(set => Has(set, name)))
            {
                // a key is a type name and a set a route: neither may be what an entity, an entity set, another schema or a feature of the app is called
                errors.Add(Rule(NameTaken, field, $"The name '{name}' is taken already."));
            }
        }

        if (!Enum.IsDefined(context.GroupingStyle) || !Enum.IsDefined(context.PermissionMode) || !Enum.IsDefined(context.Source))
        {
            errors.Add(Rule(EnumInvalid, "schema", "The grouping style, the permission mode or the source of the schema is none of its values."));
        }
    }

    private static void CheckGroups(DynamicSchemaDefinition definition, List<Error> errors)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in definition.Groups)
        {
            if (string.IsNullOrWhiteSpace(group.Name) || group.Name.Length > GroupNameLength || !names.Add(group.Name))
            {
                errors.Add(Rule(GroupInvalid, group.Name ?? string.Empty, $"The group '{group.Name}' has no name, one longer than {GroupNameLength} characters, or the name of another group."));
            }
        }

        foreach (var property in definition.Properties.Where(p => p.Group is not null && !names.Contains(p.Group)))
        {
            errors.Add(Rule(GroupInvalid, property.Name, $"The group '{property.Group}' of the property '{property.Name}' does not exist."));
        }
    }

    /// <summary>Ids and names over all properties: an id is the identity of a property's column, a name a member of the record type.</summary>
    private static void CheckNames(DynamicSchemaDefinition definition, DynamicCheckContext context, List<Error> errors)
    {
        var ids = new HashSet<Guid> { Guid.Empty };
        var taken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in definition.Properties)
        {
            if (!ids.Add(property.Id))
            {
                errors.Add(Rule(IdInvalid, property.Name, $"The property '{property.Name}' has no id or the id of another property."));
            }

            if (DynamicNames.Check(property.Name) is { } code)
            {
                errors.Add(Rule(code, property.Name, $"'{property.Name}' is no name for a property: a capital letter, then letters and digits (60 at most), no member every record has and no word a filter reads as its own (not, null, and, eq, ...)."));
            }

            // the name itself too: a files property has no member, but GetValue finds a property by its name
            var members = DynamicNames.Members(property).Append(property.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (members.FirstOrDefault(member => !string.Equals(member, property.Name, StringComparison.OrdinalIgnoreCase) && DynamicNames.Reserved.Contains(member)) is { } reserved)
            {
                errors.Add(Rule(DynamicNames.IsReserved, property.Name, $"The property '{property.Name}' needs the member '{reserved}', which every record has."));
            }

            if (members.FirstOrDefault(member => string.Equals(member, context.Key, StringComparison.OrdinalIgnoreCase)) is { } type)
            {
                errors.Add(Rule(NameTaken, property.Name, $"The property '{property.Name}' needs the member '{type}', which is the name of the schema."));
            }
            else if (members.FirstOrDefault(taken.ContainsKey) is { } member)
            {
                errors.Add(Rule(NameTaken, property.Name, $"The property '{property.Name}' needs the member '{member}', which the property '{taken[member]}' has."));
            }

            foreach (var member in members)
            {
                taken.TryAdd(member, property.Name);
            }
        }
    }

    private static void CheckProperty(DynamicPropertyDefinition property, DynamicSchemaDefinition definition, DynamicCheckContext context, List<Error> errors)
    {
        void Refuse(string code, string message) => errors.Add(Rule(code, property.Name, $"The property '{property.Name}' {message}"));

        if (!Enum.IsDefined(property.Type) || !Enum.IsDefined(property.Required) || !Enum.IsDefined(property.Facet))
        {
            Refuse(EnumInvalid, "has a type, a required mode or a facet mode that is none of its values.");
            return;
        }

        if (property.Type == DynamicPropertyType.ValueList ? property.ValueList is not { } list || !context.ValueLists.ContainsKey(list) : property.ValueList is not null)
        {
            Refuse(ValueListUnknown, property.Type == DynamicPropertyType.ValueList ? $"names the value list '{property.ValueList}', which does not exist." : "is no value list and names one.");
        }

        if (property.Type == DynamicPropertyType.TimeSeries ? property.TimeSeries is null || !Enum.IsDefined(property.TimeSeries.Aggregate) || property.Facet != FacetMode.Off : property.TimeSeries is not null)
        {
            Refuse(SeriesInvalid, property.Type == DynamicPropertyType.TimeSeries ? "needs a period of two dates and an aggregate, and has no filter beside the list." : "is no time series and has a period.");
        }

        if (property.Type == DynamicPropertyType.Reference ? property.Reference is not { } reference || !context.KnownTargets.Contains(reference.Target, StringComparer.Ordinal) : property.Reference is not null)
        {
            Refuse(ReferenceTarget, property.Type == DynamicPropertyType.Reference ? $"refers to '{property.Reference?.Target}', which is no schema and no entity set." : "is no reference and refers to something.");
        }
        else if (property.Reference is { BelongsTo: true } owner)
        {
            if (!context.OtherKeys.Contains(owner.Target, StringComparer.Ordinal))
            {
                // R6: the owner is a record of another schema; a compiled set is in another context, and a schema owning itself has no type to build first
                Refuse(BelongsTo, $"belongs to '{owner.Target}', which is no other schema.");
            }
            else if (!ReferenceEquals(definition.Properties.First(p => p.Reference is { BelongsTo: true }), property))
            {
                Refuse(BelongsTo, "is the second one the record belongs to; a record belongs to one record.");
            }
        }

        foreach (var permission in new[] { property.ReadPermission, property.WritePermission }.Where(p => p is not null && !context.KnownPermissions.Contains(p)))
        {
            Refuse(PermissionUnknown, $"needs the permission '{permission}', which does not exist.");
        }

        if (property.Formula is not null && property.Required != RequiredMode.No)
        {
            Refuse(FormulaRequired, "is computed and cannot be required.");
        }

        // the column of a type has one length for good; a longer text is a long text
        var longest = DynamicClrTypes.Length(property.Type);
        if (property.MaxLength is { } length && (length < 1 || length > longest))
        {
            Refuse(LengthInvalid, $"has the length {length}; it is between 1 and {longest?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "any number"}.");
        }

        if ((property.Unique || property.Indexed) && !DynamicClrTypes.CanIndex(property.Type, property.Reference?.BelongsTo ?? false))
        {
            Refuse(IndexInvalid, "cannot be unique or indexed: that needs one column the database can index, so no long text, URL, money, files or \"belongs to\".");
        }

        if (property.Min > property.Max)
        {
            Refuse(RangeInvalid, "has a minimum above its maximum.");
        }

        if (property.Pattern is { } pattern && !IsPattern(pattern))
        {
            Refuse(PatternInvalid, "has a pattern that is no regular expression.");
        }

        if (property.Default is { ValueKind: not (System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined) } value && !IsValue(property, value))
        {
            Refuse(DefaultInvalid, "has a default that is no value of its type.");
        }

        if (property.Type == DynamicPropertyType.Choice
            && (property.Choices is not { Count: > 0 } choices
                || choices.Any(c => string.IsNullOrWhiteSpace(c.Value) || c.Value.Length > DynamicClrTypes.ChoiceLength)
                || choices.Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Count))
        {
            Refuse(ChoicesInvalid, $"needs choices, each with a value of its own of {DynamicClrTypes.ChoiceLength} characters at most.");
        }
    }

    /// <summary>
    /// "Belongs to" is stored in <c>OwnerId</c>, one column and one foreign key for every version: once a version with it was published (its column
    /// record never goes), it means that property and that owner schema for good, and it is not switched on or off while there are records.
    /// </summary>
    private static void CheckOwner(DynamicSchemaDefinition definition, DynamicCheckContext context, List<Error> errors)
    {
        var owner = definition.Properties.FirstOrDefault(p => p.Type == DynamicPropertyType.Reference && p.Reference is { BelongsTo: true });
        var applied = context.AppliedColumns.Where(column => column.BelongsTo).ToList();
        if (owner is not null && applied.Any(column => column.PropertyId != owner.Id || !string.Equals(column.Target, owner.Reference!.Target, StringComparison.Ordinal)))
        {
            errors.Add(Rule(BelongsTo, owner.Name, $"The property '{owner.Name}' cannot be what a record belongs to: what a schema belongs to cannot change after it was published. Make a new schema for it."));
            return;
        }

        // against the current version, not the columns: a column record of an owner stays when a version without one was published
        if (context.HasRecords && owner?.Id != context.CurrentOwnerPropertyId)
        {
            var name = owner?.Name ?? definition.Properties.FirstOrDefault(p => p.Id == context.CurrentOwnerPropertyId)?.Name;
            errors.Add(Rule(BelongsTo, name ?? "schema", "\"Belongs to\" cannot be switched on or off while the schema has records."));
        }

        // a chain of owners that comes back to this schema has no end and no type to build first
        var seen = new HashSet<string>(StringComparer.Ordinal) { context.Key };
        for (var next = owner?.Reference!.Target; next is not null; next = context.OwnerKeys.GetValueOrDefault(next))
        {
            if (!seen.Add(next))
            {
                if (next == context.Key)
                {
                    errors.Add(Rule(BelongsTo, owner!.Name, $"The property '{owner.Name}' closes a circle: '{owner.Reference!.Target}' belongs, directly or through others, to this schema."));
                }

                break;
            }
        }
    }

    private static bool Has(IReadOnlySet<string> names, string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static bool IsValue(DynamicPropertyDefinition property, System.Text.Json.JsonElement value)
    {
        try
        {
            Records.RecordValues.Read(property, value);
            return true;
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            // files: they are no value of a record
            return false;
        }
    }

    private static bool IsPattern(string pattern)
    {
        try
        {
            _ = new Regex(pattern);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static Error Rule(string code, string field, string message) =>
        new(code, message, ErrorKind.Validation, new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
