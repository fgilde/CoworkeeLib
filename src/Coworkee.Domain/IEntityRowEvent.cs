namespace Coworkee.Domain;

/// <summary>
/// A domain event about one row of an entity set whose data shows values of some of the row's fields (a rule alert: its label and values). Receivers that
/// check what a reader may see (webhooks) send it only to readers of the row, and without the values to those who may not read every field it names.
/// </summary>
public interface IEntityRowEvent : IDomainEvent
{
    /// <summary>The entity set (or entity type name) of the row.</summary>
    string EntityType { get; }

    Guid EntityId { get; }

    /// <summary>The fields of the row whose values the event shows (<c>Number</c>, <c>Eta</c>, <c>Customer.Name</c>).</summary>
    IReadOnlyList<string> Fields { get; }

    /// <summary>Whether it still goes out when the row no longer exists (a hard delete): then without the values, to readers of the set.</summary>
    bool WhenRowIsGone { get; }

    /// <summary>The event without the values of <see cref="Fields"/>.</summary>
    IEntityRowEvent WithoutFieldValues();
}
