using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>
/// A schema defined at runtime: its records are an entity set of their own. One set of schemas per installation (no tenant); the records are per tenant.
/// The JSON members are text written with <see cref="DynamicDefinitionJson.Options"/>.
/// </summary>
[Realtime(DynamicEntitiesPermissions.Schemas.Manage)]
public sealed class DynamicSchema : AuditedEntity, IHasConcurrencyToken
{
    public const int KeyLength = 60;

    public const int IconLength = 4000;

    public const int DisplayTemplateLength = 500;

    public const int FeatureLength = 200;

    /// <summary>The name of the record type, e.g. <c>Move</c>. Never changes.</summary>
    public required string Key { get; set; }

    /// <summary>The name of the entity set, e.g. <c>Moves</c>. Never changes.</summary>
    public required string EntitySet { get; set; }

    /// <summary>JSON: title per language code.</summary>
    public string Titles { get; set; } = "{}";

    public string? Icon { get; set; }

    /// <summary>The text that stands for a record, e.g. <c>{{Number}} - {{Customer.Name}}</c>.</summary>
    public string? DisplayTemplate { get; set; }

    public DynamicGroupingStyle GroupingStyle { get; set; }

    public DynamicPermissionMode PermissionMode { get; set; }

    public DynamicSchemaSource Source { get; set; }

    public bool Webhooks { get; set; } = true;

    public bool Documents { get; set; } = true;

    public bool LocalCopies { get; set; }

    public bool Search { get; set; } = true;

    public bool History { get; set; } = true;

    /// <summary>JSON: how the list starts (columns, sorting).</summary>
    public string? ListDefaults { get; set; }

    /// <summary>JSON: the ids of the tenants that have the schema; null: all.</summary>
    public string? TenantIds { get; set; }

    /// <summary>The feature a tenant needs to have the schema; null: none.</summary>
    public string? Feature { get; set; }

    /// <summary>JSON: the definition being edited; null: nothing changed since the current version.</summary>
    public string? Draft { get; set; }

    /// <summary>JSON: the columns the table has (<see cref="DynamicColumn"/>), those of all published versions.</summary>
    public string Columns { get; set; } = "[]";

    /// <summary>0: never published.</summary>
    public int CurrentVersion { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    /// <summary>The concurrency token: two administrators who change the same schema do not overwrite each other.</summary>
    public uint Version { get; set; }
}
