using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>
/// A mapping of the installation (no tenant, like the schemas) from the records of <see cref="SourceSet"/> to <see cref="TargetSet"/>: a formula per
/// target field (<see cref="Contracts.Data.MappingRule"/>, as JSON). The sets are named as their OData sets are, dynamic or compiled.
/// </summary>
[Realtime(DynamicEntitiesPermissions.Mappings.Manage)]
public sealed class DynamicMapping : AuditedEntity, IHasConcurrencyToken
{
    public const int TitleLength = 200;

    public const int SetLength = 128;

    public required string Title { get; set; }

    public required string SourceSet { get; set; }

    public required string TargetSet { get; set; }

    /// <summary>JSON: the rules (<see cref="Contracts.Data.MappingRule"/>).</summary>
    public string Rules { get; set; } = "[]";

    /// <summary>The target field a transfer finds records of earlier transfers by (update instead of create); null: every transfer creates.</summary>
    public string? KeyTarget { get; set; }

    public uint Version { get; set; }
}
