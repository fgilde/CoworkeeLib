namespace Coworkee.OData;

/// <summary>
/// Names a feature reads as its own where others read entity sets, e.g. the own sources of reports. Whoever publishes entity sets while the app runs
/// asks every registered reservation and refuses a name that is taken: the set would never show there.
/// </summary>
public interface IEntitySetNameReservation
{
    /// <summary>Whether the name is taken, in any casing.</summary>
    bool IsTaken(string name);
}
