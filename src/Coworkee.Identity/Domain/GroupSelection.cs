namespace Coworkee.Identity.Domain;

public sealed class GroupSelection
{
    public Guid UserId { get; set; }

    public Guid GroupId { get; set; }

    /// <summary>True for rows written when only checked groups count (no sub-group is implied); false for rows from before, which <c>ExactGroupSelectionSeed</c> converts once.</summary>
    public bool Exact { get; set; }
}
