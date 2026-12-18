namespace Coworkee.OData;

/// <summary>
/// Names a feature reads as its own where others read entity sets, e.g. the own sources of reports. The rules of whoever publishes entity sets while
/// the app runs ask every registered reservation and refuse a name that is taken (the set would never show there); <see cref="ODataRuntime"/> itself
/// does not ask.
/// </summary>
public interface IEntitySetNameReservation
{
    /// <summary>Whether the name is taken, in any casing.</summary>
    bool IsTaken(string name);
}
