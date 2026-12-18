using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>A published version of a schema. It never changes; records keep the version they were saved with until someone raises them.</summary>
[Realtime(DynamicEntitiesPermissions.Schemas.Manage)]
public sealed class DynamicSchemaVersion : Entity
{
    public const int NoteLength = 500;

    public Guid SchemaId { get; set; }

    public int Number { get; set; }

    /// <summary>JSON: the definition (<see cref="DynamicDefinitionJson"/>).</summary>
    public required string Definition { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    public Guid? PublishedBy { get; set; }

    public string? Note { get; set; }
}
