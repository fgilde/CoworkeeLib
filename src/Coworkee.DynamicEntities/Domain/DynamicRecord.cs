using System.Collections.Concurrent;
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

    // per emitted type and for the life of the process, as the type itself: names and members only, never a snapshot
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

    // explicit: no member of the record type, so neither EF, the EDM nor a serializer of the record sees them
    string IDynamicRecord.Schema => Table.Schema;

    IReadOnlyDictionary<string, object?> IDynamicRecord.Values => Names.ToDictionary(n => n.Key, n => n.Value.GetValue(this), StringComparer.OrdinalIgnoreCase);

    private DynamicAccessors Table => Accessors.TryGetValue(GetType(), out var table)
        ? table
        : throw new InvalidOperationException($"{GetType()} is no record type of a schema: only {nameof(DynamicTypeBuilder)} makes them.");

    private int NamedBy => SchemaVersion == 0 ? Table.CurrentVersion : SchemaVersion;

    // a version this host does not know was published elsewhere a moment ago
    private IReadOnlyDictionary<string, PropertyInfo> Names => Table.Versions.TryGetValue(NamedBy, out var names) ? names : throw new DynamicSchemaChangedException();

    public object? GetValue(string name) => Member(name).GetValue(this);

    public void SetValue(string name, object? value)
    {
        var member = Member(name);
        var type = Nullable.GetUnderlyingType(member.PropertyType) ?? member.PropertyType;
        try
        {
            member.SetValue(this, Convert(value, type));
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
        {
            throw new ArgumentException($"'{value}' is no value of the property '{name}' ({type.Name}).", nameof(value), e);
        }
    }

    /// <summary>
    /// What the records of the type are called by. A build adds the versions it read and never takes one away (versions only come, and a build may be
    /// of a read that is behind, or of a publish that fails); which version a record without one has changes only when a snapshot becomes the
    /// current one (<paramref name="current"/>), and is the build's for a type that is new.
    /// </summary>
    internal static void Describe(DynamicSetModel set, bool current)
    {
        var table = Accessors.GetOrAdd(set.ClrType, _ => new(set.Schema.Key, set.Schema.EntitySet, set.Schema.CurrentVersion));
        foreach (var (version, names) in set.Names)
        {
            table.Versions[version] = names.ToDictionary(n => n.Key, n => set.ClrType.GetProperty(n.Value)!, StringComparer.OrdinalIgnoreCase);
        }

        if (current)
        {
            table.CurrentVersion = set.Schema.CurrentVersion;
        }
    }

    /// <summary>The key of the schema whose entity set is <paramref name="entitySet"/>, of the record types this process built (an entity set never changes).</summary>
    internal static string? KeyOf(string entitySet) =>
        Accessors.Values.FirstOrDefault(a => string.Equals(a.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase))?.Schema;

    // ponytail: reflection per call; compiled accessors when a profile of an import shows it
    private PropertyInfo Member(string name) => Names.TryGetValue(name, out var member)
        ? member
        : throw new ArgumentException($"The schema '{Table.Schema}' has no property '{name}' in version {NamedBy}.", nameof(name));

    // nothing is guessed: a number keeps its value or is refused, a text is read without regard to the host's culture, a time without a zone is UTC
    internal static object? Convert(object? value, Type type)
    {
        switch (value)
        {
            case null:
                return null;
            case var _ when type.IsInstanceOfType(value):
                return value;
            case string text when type == typeof(Guid):
                return Guid.Parse(text);
            case string text when type == typeof(DateOnly):
                return DateOnly.Parse(text, CultureInfo.InvariantCulture);
            case string text when type == typeof(DateTimeOffset):
                return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            case string text when type == typeof(decimal):
                return decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            case string text when type == typeof(long):
                return long.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            case string text when type == typeof(bool):
                return bool.Parse(text);
            case DateTime date when type == typeof(DateOnly):
                return DateOnly.FromDateTime(date);
            case DateTime date when type == typeof(DateTimeOffset):
                return new DateTimeOffset(date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date);
        }

        var converted = System.Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        return type != typeof(decimal) && type != typeof(long) || System.Convert.ToDecimal(converted, CultureInfo.InvariantCulture) == System.Convert.ToDecimal(value, CultureInfo.InvariantCulture)
            ? converted
            : throw new InvalidCastException($"{value} is no whole number.");
    }
}

/// <summary>What <see cref="DynamicRecord"/> needs of a schema: per version the member behind each property name.</summary>
internal sealed class DynamicAccessors(string schema, string entitySet, int currentVersion)
{
    private volatile int _currentVersion = currentVersion;

    public string Schema => schema;

    public string EntitySet => entitySet;

    public int CurrentVersion { get => _currentVersion; set => _currentVersion = value; }

    public ConcurrentDictionary<int, IReadOnlyDictionary<string, PropertyInfo>> Versions { get; } = new();
}
