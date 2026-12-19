using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>
/// A value list of the installation (no tenant, like the schemas): properties of type <see cref="DynamicPropertyType.ValueList"/> name it by
/// <see cref="Key"/>, their records store the id of one of its <see cref="DynamicListValue"/>s. JSON members are written with <see cref="DynamicDefinitionJson.Options"/>.
/// </summary>
[Realtime(DynamicEntitiesPermissions.Schemas.Manage)]
public sealed class DynamicValueList : AuditedEntity, IHasConcurrencyToken
{
    public const int KeyLength = 60;

    public const int MostAttributes = 50;

    /// <summary>Never changes: properties and formulas name the list by it.</summary>
    public required string Key { get; set; }

    /// <summary>JSON: title per language code.</summary>
    public string Titles { get; set; } = "{}";

    /// <summary>JSON: the attributes every value has (<see cref="DynamicListAttribute"/>).</summary>
    public string Attributes { get; set; } = "[]";

    public DynamicSchemaSource Source { get; set; }

    public uint Version { get; set; }
}

/// <summary>A value of a <see cref="DynamicValueList"/>.</summary>
[Realtime(DynamicEntitiesPermissions.Schemas.Manage)]
public sealed class DynamicListValue : AuditedEntity, IHasConcurrencyToken
{
    public const int LabelLength = 200;

    public const int MostAliases = 50;

    public DynamicListValue()
    {
    }

    /// <summary>A value declared in code: its id is made from the list's key and its label.</summary>
    internal DynamicListValue(Guid id) => Id = id;

    public Guid ListId { get; set; }

    /// <summary>Unique in the list; what records show (in the user's language: <see cref="Titles"/> first).</summary>
    public required string Label { get; set; }

    /// <summary>JSON: label per language code.</summary>
    public string Titles { get; set; } = "{}";

    /// <summary>JSON: other texts that mean this value (import).</summary>
    public string Aliases { get; set; } = "[]";

    /// <summary>A record can get the value from this day; null: always.</summary>
    public DateOnly? ValidFrom { get; set; }

    /// <summary>A record can get the value until this day; null: always. A record that has it keeps it after.</summary>
    public DateOnly? ValidTo { get; set; }

    public int Order { get; set; }

    /// <summary>JSON: per attribute name its value, or an array of <see cref="DynamicPeriodValue"/> for an attribute per period.</summary>
    public string Attributes { get; set; } = "{}";

    public uint Version { get; set; }
}

/// <summary>A constant of the installation, with a value per period: formulas read it with <c>const("Name")</c>.</summary>
[Realtime(DynamicEntitiesPermissions.Schemas.Manage)]
public sealed class DynamicConstant : AuditedEntity, IHasConcurrencyToken
{
    public const int NameLength = 60;

    public const int DescriptionLength = 500;

    public const int MostPeriods = 200;

    public required string Name { get; set; }

    public string? Description { get; set; }

    /// <summary>JSON: the values per period (<see cref="DynamicPeriodValue"/>).</summary>
    public string Values { get; set; } = "[]";

    public uint Version { get; set; }
}
