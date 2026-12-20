namespace Coworkee.Client.Blazor.DynamicEntities.Runtime;

/// <summary>What every record of a schema has; the row type of a schema (<see cref="DynamicRowTypes"/>) adds a member per column.</summary>
public abstract class DynamicRow
{
    public Guid Id { get; set; }

    /// <summary>The version of the schema the record has: its values are named by the properties of that version.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>The record it belongs to, for a schema with a "belongs to" property.</summary>
    public Guid? OwnerId { get; set; }

    /// <summary>The record in one line, as the schema's display template renders it.</summary>
    public string? Display { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }
}

/// <summary>The record a reference leads to, as far as a list shows it: the type of a row type's navigation members.</summary>
public sealed class DynamicRowTitle
{
    public Guid Id { get; set; }

    public string? Display { get; set; }
}
