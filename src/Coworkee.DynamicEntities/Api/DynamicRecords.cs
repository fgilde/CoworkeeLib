using System.Collections;
using System.Dynamic;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Coworkee.Application.Events;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Api;

public static class DynamicRecords
{
    /// <summary>
    /// The values of a record of <paramref name="schema"/>'s current version, by the names of its properties (money's currency under
    /// <c>NameCurrency</c>): from an anonymous object or any other object (its public properties), an <c>IDictionary&lt;string, object?&gt;</c> or a
    /// JSON object. Names are found without regard to case and given as the schema writes them.
    /// </summary>
    /// <exception cref="ArgumentException">A name is no property of the current version (all of them are named).</exception>
    public static IReadOnlyDictionary<string, object?> From(DynamicSchemaDescriptionDto schema, object source)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(source);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in schema.Versions.Single(v => v.Number == schema.CurrentVersion).Definition.Properties.Where(p => p.Type != DynamicPropertyType.Files))
        {
            names[property.Name] = property.Name;
            if (property.Type == DynamicPropertyType.Money)
            {
                names[property.Name + DynamicNames.CurrencySuffix] = property.Name + DynamicNames.CurrencySuffix;
            }
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        var unknown = new List<string>();
        foreach (var (name, value) in Read(source))
        {
            if (names.TryGetValue(name, out var known))
            {
                values[known] = value;
            }
            else
            {
                unknown.Add(name);
            }
        }

        return unknown.Count == 0
            ? values
            : throw new ArgumentException($"The schema '{schema.Key}' has no property {string.Join(", ", unknown.Select(n => $"'{n}'"))} in version {schema.CurrentVersion}.", nameof(source));
    }

    private static IEnumerable<KeyValuePair<string, object?>> Read(object source) => source switch
    {
        JsonElement { ValueKind: JsonValueKind.Object } json => json.EnumerateObject().Select(p => new KeyValuePair<string, object?>(p.Name, p.Value)),
        JsonElement => throw new ArgumentException("A JSON source is an object.", nameof(source)),
        IEnumerable<KeyValuePair<string, object?>> pairs => pairs,
        IDictionary dictionary => dictionary.Cast<DictionaryEntry>().Select(e => new KeyValuePair<string, object?>(Convert.ToString(e.Key, CultureInfo.InvariantCulture)!, e.Value)),
        _ => source.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Select(p => new KeyValuePair<string, object?>(p.Name, p.GetValue(source))),
    };
}

public static class DynamicRecordExtensions
{
    /// <summary>The record as a <c>dynamic</c>: <c>d.Number</c> reads and <c>d.Status = "Done"</c> sets a value by the property's name.</summary>
    public static dynamic AsDynamic(this IDynamicRecord record) => new DynamicView(record);

    /// <summary>The value as <typeparamref name="T"/> (a number converts to another number type); null: the default of <typeparamref name="T"/>.</summary>
    public static T GetValue<T>(this IDynamicRecord record, string name) => record.GetValue(name) switch
    {
        null => default!,
        T value => value,
        var value => (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), CultureInfo.InvariantCulture),
    };

    private sealed class DynamicView(IDynamicRecord record) : DynamicObject
    {
        public override IEnumerable<string> GetDynamicMemberNames() => record.Values.Keys;

        public override bool TryGetMember(GetMemberBinder binder, out object? result)
        {
            result = record.GetValue(binder.Name);
            return true;
        }

        public override bool TrySetMember(SetMemberBinder binder, object? value)
        {
            record.SetValue(binder.Name, value);
            return true;
        }
    }
}

public static class DynamicEntityEventExtensions
{
    /// <summary>
    /// The changes of one set, saved in this process (<see cref="IEntityEvents"/>): <paramref name="set"/> is the entity set or the schema's key,
    /// matched against <see cref="EntityChange.EntityType"/> (the key) when a change comes, so a schema published later is heard too.
    /// </summary>
    public static IDisposable Subscribe(this IEntityEvents events, string set, Func<EntityChange, CancellationToken, Task> handler)
    {
        ArgumentNullException.ThrowIfNull(events);
        return events.Subscribe<EntityChange>((change, cancellationToken) =>
            string.Equals(change.EntityType, set, StringComparison.OrdinalIgnoreCase) || string.Equals(change.EntityType, DynamicRecord.KeyOf(set), StringComparison.Ordinal)
                ? handler(change, cancellationToken)
                : Task.CompletedTask);
    }
}
