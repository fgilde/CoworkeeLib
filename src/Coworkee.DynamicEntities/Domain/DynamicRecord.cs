using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Reflection;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>
/// The base of every record type emitted for a schema: what all records have. The properties of the schema are members of the emitted type, one per
/// column of the table (the union of all versions); <see cref="GetValue"/> and <see cref="SetValue"/> find them by the names of the record's version.
/// </summary>
public abstract class DynamicRecord : AuditedEntity, IMultiTenant, ISoftDelete, IHasConcurrencyToken, IDynamicRecord
{
    public const int DisplayLength = 500;

    // per emitted type, written at every build of the model: types never unload, so the table is as small as it can be (names and members)
    private static readonly ConcurrentDictionary<Type, DynamicAccessors> Accessors = new();

    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }

    public uint Version { get; set; }

    /// <summary>The version of the schema the record was saved with; 0: not saved yet.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>The record this one belongs to.</summary>
    public Guid? OwnerId { get; set; }

    /// <summary>The text that stands for the record, from the schema's display template.</summary>
    public string? Display { get; set; }

    /// <summary>JSON: the version of each child schema the records under this one have.</summary>
    public string? ChildVersions { get; set; }

    [NotMapped]
    public string Schema => Table.Schema;

    [NotMapped]
    public IReadOnlyDictionary<string, object?> Values => Names.ToDictionary(n => n.Key, n => n.Value.GetValue(this), StringComparer.OrdinalIgnoreCase);

    private DynamicAccessors Table => Accessors.TryGetValue(GetType(), out var table)
        ? table
        : throw new InvalidOperationException($"{GetType()} is no record type of a schema: only {nameof(DynamicTypeBuilder)} makes them.");

    // a version this host does not know was published elsewhere a moment ago
    private IReadOnlyDictionary<string, PropertyInfo> Names =>
        Table.Versions.TryGetValue(SchemaVersion == 0 ? Table.CurrentVersion : SchemaVersion, out var names) ? names : throw new DynamicSchemaChangedException();

    public object? GetValue(string name) => Member(name).GetValue(this);

    public void SetValue(string name, object? value)
    {
        var member = Member(name);
        try
        {
            member.SetValue(this, Convert(value, Nullable.GetUnderlyingType(member.PropertyType) ?? member.PropertyType));
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
        {
            throw new ArgumentException($"'{value}' is no value of the property '{name}' ({(Nullable.GetUnderlyingType(member.PropertyType) ?? member.PropertyType).Name}).", nameof(value), e);
        }
    }

    internal static void Describe(Type type, DynamicAccessors accessors) => Accessors[type] = accessors;

    // ponytail: reflection per call; compiled accessors when a profile of an import shows it
    private PropertyInfo Member(string name) => Names.TryGetValue(name, out var member)
        ? member
        : throw new ArgumentException($"The schema '{Schema}' has no property '{name}' in version {(SchemaVersion == 0 ? Table.CurrentVersion : SchemaVersion)}.", nameof(name));

    private static object? Convert(object? value, Type type) => value switch
    {
        null => null,
        _ when type.IsInstanceOfType(value) => value,
        string text when type == typeof(Guid) => Guid.Parse(text),
        string text when type == typeof(DateOnly) => DateOnly.Parse(text, CultureInfo.InvariantCulture),
        string text when type == typeof(DateTimeOffset) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
        DateTime date when type == typeof(DateOnly) => DateOnly.FromDateTime(date),
        DateTime date when type == typeof(DateTimeOffset) => new DateTimeOffset(date),
        _ => System.Convert.ChangeType(value, type, CultureInfo.InvariantCulture),
    };
}

/// <summary>What <see cref="DynamicRecord"/> needs of a schema: per version the member behind each property name.</summary>
internal sealed record DynamicAccessors(string Schema, int CurrentVersion, IReadOnlyDictionary<int, IReadOnlyDictionary<string, PropertyInfo>> Versions);
