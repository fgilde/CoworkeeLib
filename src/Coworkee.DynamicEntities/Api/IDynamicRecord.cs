namespace Coworkee.DynamicEntities.Api;

/// <summary>
/// A record of a schema, read and written by the names of its properties. The names are those of the version the record has
/// (<c>SchemaVersion</c>; a record without one yet: the schema's current version). A reference is addressed by the name of the property and holds
/// the key of the record it refers to; money has its amount under the name and its currency under <c>NameCurrency</c>.
/// </summary>
public interface IDynamicRecord
{
    /// <summary>The key of the record's schema.</summary>
    string Schema { get; }

    /// <summary>The values of the record's version by property name.</summary>
    IReadOnlyDictionary<string, object?> Values { get; }

    /// <exception cref="ArgumentException">The record's version has no property of that name.</exception>
    object? GetValue(string name);

    /// <summary>Sets the value; a text is read as the property's type (a key, a date, a number), a number becomes the property's number type.</summary>
    /// <exception cref="ArgumentException">The record's version has no property of that name, or the value is none of the property's type.</exception>
    void SetValue(string name, object? value);
}
