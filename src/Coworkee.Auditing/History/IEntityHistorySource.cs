namespace Coworkee.Auditing.History;

/// <summary>
/// Record history for sets that come and go while the app runs (the sets of schemas made at runtime), beside the ones opted in with
/// AddEntityHistory. Register it as a singleton; it builds its registrations with <see cref="EntityHistoryRegistration.Create"/> and keeps them.
/// A registration counts only while an entity set has its type: history of a set that is gone is not shown.
/// </summary>
public interface IEntityHistorySource
{
    /// <summary>The registration of the set of that name (case ignored), null when the source has none.</summary>
    EntityHistoryRegistration? Find(string entitySet);

    /// <summary>Every registration the source has now.</summary>
    IEnumerable<EntityHistoryRegistration> All { get; }
}
