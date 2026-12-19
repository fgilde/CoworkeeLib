using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Formulas;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// The formulas and periods of a definition, checked before it is saved or published: they read, they name what exists (properties, schemas the
/// references lead to, attributes of value lists, constants, sets that belong to this schema), they are not read in a circle, and they show nobody
/// a value the computed property's readers may not read.
/// </summary>
internal static class FormulaRules
{
    /// <summary>The most segments of a path: <c>{owner.Customer.Country.VatRate}</c>.</summary>
    public const int MostSegments = 4;

    /// <summary>What a formula can give: values of these types.</summary>
    public static bool Computable(DynamicPropertyType type) =>
        type is not (DynamicPropertyType.Choice or DynamicPropertyType.Reference or DynamicPropertyType.ValueList or DynamicPropertyType.Files);

    public static void Check(DynamicSchemaDefinition definition, DynamicCheckContext context, List<Error> errors)
    {
        var reads = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in definition.Properties)
        {
            void Refuse(string code, string message) => errors.Add(DynamicDefinitionRules.Rule(code, property.Name, $"The property '{property.Name}' {message}"));

            var own = new List<string>();
            if (property.TimeSeries is { } series && property.Type == DynamicPropertyType.TimeSeries)
            {
                foreach (var end in new[] { series.From, series.To })
                {
                    if (Period(end, definition, context) is { } wrong)
                    {
                        Refuse(DynamicDefinitionRules.SeriesInvalid, $"has a period that {wrong}");
                    }
                    else if (!end.Contains('.', StringComparison.Ordinal))
                    {
                        own.Add(end);
                    }
                }
            }

            if (property.Formula is not { } text)
            {
                continue;
            }

            if (!Computable(property.Type))
            {
                Refuse(DynamicDefinitionRules.FormulaType, "cannot have a formula: a formula gives numbers, texts, dates and yes or no.");
                continue;
            }

            if (!Formula.TryParse(text, out var formula, out var error))
            {
                Refuse(DynamicDefinitionRules.FormulaInvalid, $"has a formula that cannot be read: {error!.Message}{(error.Position is { } at ? $" (at {at + 1})" : string.Empty)}");
                continue;
            }

            foreach (var path in formula!.Paths)
            {
                if (Resolve(path, definition, context, out var schema, out var member) is { } wrong)
                {
                    Refuse(DynamicDefinitionRules.FormulaInvalid, $"has a formula that reads {{{path.Text}}}, {wrong}");
                }
                else if (Restricted(property, schema, member, definition, context) is { } why)
                {
                    Refuse(DynamicDefinitionRules.FormulaRestricted, $"has a formula that reads {{{path.Text}}}, {why}");
                }
            }

            foreach (var name in formula.Constants.Where(c => !context.Constants.Contains(c, StringComparer.OrdinalIgnoreCase)))
            {
                Refuse(DynamicDefinitionRules.FormulaInvalid, $"has a formula that reads the constant '{name}', which does not exist.");
            }

            foreach (var (set, member) in formula.Children)
            {
                var key = context.EntitySetKeys.GetValueOrDefault(set) ?? set;
                if (!context.OwnerKeys.TryGetValue(key, out var owner) || owner != context.Key || !context.Definitions.TryGetValue(key, out var child))
                {
                    Refuse(DynamicDefinitionRules.FormulaInvalid, $"has a formula that reads children(\"{set}\"), which is no published schema that belongs to this one.");
                }
                else if (member is not null && child.Properties.FirstOrDefault(p => Named(p, member)) is not { Type: not DynamicPropertyType.Files } read)
                {
                    Refuse(DynamicDefinitionRules.FormulaInvalid, $"has a formula that reads '{member}' of children(\"{set}\"), which has no such value.");
                }
                else if (member is not null && context.RestrictedMembers.GetValueOrDefault(key)?.Contains(member) == true)
                {
                    Refuse(DynamicDefinitionRules.FormulaRestricted, $"has a formula that reads '{member}' of children(\"{set}\"), which not everyone may read.");
                }
            }

            own.AddRange(formula.Properties);
            reads[property.Name] = own;
        }

        try
        {
            FormulaOrder.Sort(reads);
        }
        catch (FormulaException cycle)
        {
            errors.Add(DynamicDefinitionRules.Rule(DynamicDefinitionRules.FormulaCycle, "formula", cycle.Message));
        }
    }

    /// <summary>
    /// Follows a path through the definitions: null when it leads to a value, else why not. <paramref name="schema"/> and <paramref name="member"/>:
    /// the schema (key; null: the definition itself) and the property name the value comes from; for an attribute of a value list the list property.
    /// </summary>
    public static string? Resolve(FormulaPath path, DynamicSchemaDefinition definition, DynamicCheckContext context, out string? schema, out string member)
    {
        (schema, member) = (null, path.Segments[0]);
        if (path.Segments.Count > MostSegments)
        {
            return $"which has more than {MostSegments} names.";
        }

        var current = definition;
        var start = 0;
        if (path.IsOwner)
        {
            if (definition.Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true }) is not { } owner || !context.Definitions.TryGetValue(owner.Reference!.Target, out current))
            {
                return "but the schema belongs to no published schema.";
            }

            (schema, start) = (owner.Reference.Target, 1);
            if (path.Segments.Count == 1)
            {
                return "which is no value: name a property of the owner, {owner.Name}.";
            }
        }

        for (var i = start; i < path.Segments.Count; i++)
        {
            var name = path.Segments[i];
            member = name;
            if (current.Properties.FirstOrDefault(p => Named(p, name)) is not { } property)
            {
                return $"which has no property '{name}'.";
            }

            var last = i == path.Segments.Count - 1;
            switch (property.Type)
            {
                case DynamicPropertyType.Files:
                    return "which are files and no value.";
                case DynamicPropertyType.ValueList when !last:
                    // the attribute is the last name; the label is every value's own
                    var attribute = path.Segments[i + 1];
                    return i + 1 != path.Segments.Count - 1 ? "which goes on behind an attribute."
                        : attribute.Equals("Label", StringComparison.OrdinalIgnoreCase)
                          || (property.ValueList is { } list && context.ValueLists.GetValueOrDefault(list)?.Any(a => a.Name.Equals(attribute, StringComparison.OrdinalIgnoreCase)) == true)
                            ? null
                            : $"but the value list of '{name}' has no attribute '{attribute}'.";
                case DynamicPropertyType.Reference when !last:
                    var target = property.Reference!.Target;
                    if (target == context.Key)
                    {
                        (current, schema) = (definition, null);
                    }
                    else if (context.Definitions.TryGetValue(target, out var referred))
                    {
                        (current, schema) = (referred, target);
                    }
                    else
                    {
                        // an entity set of the app's code: its members are asked when the formula is computed
                        return context.CompiledEntitySets.Contains(target) && i + 1 == path.Segments.Count - 1 ? null : $"but '{name}' refers to '{target}', whose values cannot be read here.";
                    }

                    continue;
                default:
                    return last ? null : $"but '{name}' has no values of its own behind a dot.";
            }
        }

        return "which is no value: name a property of the record it refers to.";
    }

    // what the formula reads is visible to who reads the computed property: the same read permission, and sensitive values stay sensitive
    private static string? Restricted(DynamicPropertyDefinition computed, string? schema, string member, DynamicSchemaDefinition definition, DynamicCheckContext context)
    {
        if (schema is not null)
        {
            return context.RestrictedMembers.GetValueOrDefault(schema)?.Contains(member) == true ? "which not everyone may read." : null;
        }

        if (definition.Properties.FirstOrDefault(p => Named(p, member)) is not { } read)
        {
            return null;
        }

        return read.ReadPermission is { Length: > 0 } permission && computed.ReadPermission != permission
            ? $"which needs the permission '{permission}' to be read: give the computed property the same read permission."
            : read.Sensitive && !computed.Sensitive ? "which is sensitive: make the computed property sensitive too." : null;
    }

    // a path to a date or a moment of the record or of its owner: null when it is one, else why not
    private static string? Period(string end, DynamicSchemaDefinition definition, DynamicCheckContext context)
    {
        var segments = end.Split('.');
        if (segments.Length > 2 || segments.Any(s => s.Length == 0))
        {
            return $"names '{end}': a date of the record (Start) or of its owner (owner.Start).";
        }

        var path = new FormulaPath(segments);
        if (Resolve(path, definition, context, out var schema, out var member) is { } wrong)
        {
            return $"names '{end}', {wrong}";
        }

        var source = schema is null ? definition : context.Definitions[schema];
        return source.Properties.FirstOrDefault(p => Named(p, member)) is { Type: DynamicPropertyType.Date or DynamicPropertyType.DateTime } ? null : $"names '{end}', which is no date.";
    }

    private static bool Named(DynamicPropertyDefinition property, string name) => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
}
