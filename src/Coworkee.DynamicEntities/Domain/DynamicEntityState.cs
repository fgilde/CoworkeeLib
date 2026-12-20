namespace Coworkee.DynamicEntities.Domain;

/// <summary>The one row every host compares its model with: a publish raises <see cref="Generation"/>. No row means generation 0.</summary>
[Coworkee.Domain.NotAudited]
public sealed class DynamicEntityState
{
    public const int SingleId = 1;

    public int Id { get; set; } = SingleId;

    public long Generation { get; set; }
}
