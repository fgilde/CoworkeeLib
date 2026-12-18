using System.Collections.Concurrent;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Reporting;
using Coworkee.OData;
using Microsoft.OData.Edm;
using Nextended.Core.Facets;

namespace Coworkee.Reporting.Querying;

/// <summary>Reads fields from the EDM, so properties hidden from OData stay hidden from reports.</summary>
internal sealed partial class ReportSchema(ODataEntityRegistry registry, Func<IEdmModel> current, IEnumerable<Sources.ReportSourceRegistration> computed)
{
    // the sources built from the sets of one registry version and one model: a set replaced while the app runs (ODataRuntime.ApplyAsync) has other fields
    private volatile Built? _built;
    private readonly IReadOnlyList<Sources.ReportSourceRegistration> _computed = Unique(registry, computed);
    private readonly ConcurrentDictionary<string, ReportSource> _computedSources = new(StringComparer.OrdinalIgnoreCase);

    // a set published at runtime under the name of a computed source stays out: the name means the computed source, as reports stored with it do
    public IEnumerable<ReportSource> All => registry.Entities.Where(e => !IsComputed(e.EntitySet)).Select(Source).Concat(_computed.Select(Source));

    public ReportSource? Find(string entitySet) =>
        _computed.FirstOrDefault(c => string.Equals(c.Name, entitySet, StringComparison.OrdinalIgnoreCase)) is { } source ? Source(source)
        : registry.Entities.FirstOrDefault(e => string.Equals(e.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase)) is { } entity ? Source(entity)
        : null;

    /// <summary>Whether an own source of the app (AddReportSource) has the name: an entity set of that name would never show in reports.</summary>
    public bool IsComputed(string name) => _computed.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    private Built Current
    {
        get
        {
            // the version first, then the model, then the sets. The registry has its new sets a moment before the model is published: a source built
            // in between has the fields of the model before, and goes with that model
            var version = registry.Version;
            var model = current();
            var built = _built;
            if (built is null || built.Version != version || !ReferenceEquals(built.Model, model))
            {
                _built = built = new Built(version, model);
            }

            return built;
        }
    }

    // by type too: a set that got another type between the read of the version and of the set is built again, and kept when it is the set's type now
    private ReportSource Source(ODataEntityRegistration entity)
    {
        var built = Current;
        var source = built.Sources.GetOrAdd(entity.EntitySet, _ => Build(entity, built.Model));
        if (source.RowType == entity.EntityType)
        {
            return source;
        }

        source = Build(entity, built.Model);
        if (registry.FindSet(entity.EntityType) is not null)
        {
            built.Sources[entity.EntitySet] = source;
        }

        return source;
    }

    private ReportSource Source(Sources.ReportSourceRegistration source) =>
        _computedSources.GetOrAdd(source.Name, _ => new ReportSource(source.Name, source.RowType, source.Permission, source.Label,
            [.. Scalars(source.EdmType, source.RowType, [], null, null, new Dictionary<string, string>())], source));

    private static List<Sources.ReportSourceRegistration> Unique(ODataEntityRegistry registry, IEnumerable<Sources.ReportSourceRegistration> computed)
    {
        var list = computed.ToList();
        var clash = list.Select(c => c.Name).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1)?.Key
            ?? list.FirstOrDefault(c => registry.Entities.Any(e => string.Equals(e.EntitySet, c.Name, StringComparison.OrdinalIgnoreCase)))?.Name;
        return clash is null ? list : throw new InvalidOperationException($"The report source '{clash}' is registered twice or clashes with an OData set.");
    }

    private ReportSource Build(ODataEntityRegistration entity, IEdmModel model)
    {
        var fields = new List<ReportField>();
        if (model.FindDeclaredType(entity.EntityType.FullName) is IEdmEntityType type)
        {
            fields.AddRange(Scalars(type, entity.EntityType, [], null, null, entity.ProtectedProperties, entity.HiddenProperties));
            foreach (var navigation in type.NavigationProperties().Where(n => n.TargetMultiplicity() != EdmMultiplicity.Many && !entity.HiddenProperties.Contains(n.Name)))
            {
                var property = entity.EntityType.GetProperty(navigation.Name);
                if (property is not null && registry.FindSet(property.PropertyType) is { } target && model.FindDeclaredType(property.PropertyType.FullName) is IEdmEntityType targetType)
                {
                    fields.AddRange(Scalars(targetType, property.PropertyType, [property], Label(property), target.Permission, target.ProtectedProperties, target.HiddenProperties));
                }
            }
        }

        return new ReportSource(entity.EntitySet, entity.EntityType, entity.Permission, Humanize(entity.EntitySet), fields);
    }

    /// <param name="hidden">Hidden properties the EDM still has (declared on a base type other sets share).</param>
    private static IEnumerable<ReportField> Scalars(
        IEdmStructuredType type, Type clrType, PropertyInfo[] prefix, string? prefixLabel, string? permission, IReadOnlyDictionary<string, string> protectedProperties,
        IReadOnlyList<string>? hidden = null)
    {
        foreach (var edm in type.StructuralProperties().Where(p => (p.Type.IsPrimitive() || p.Type.IsEnum()) && hidden?.Contains(p.Name) != true))
        {
            if (edm.Name == "TenantId" || clrType.GetProperty(edm.Name) is not { } property || Kind(property.PropertyType) is not { } kind)
            {
                continue;
            }

            var label = Label(property);
            yield return new ReportField(
                string.Join('/', prefix.Select(p => p.Name).Append(property.Name)),
                prefixLabel is null ? label : $"{prefixLabel} {char.ToLowerInvariant(label[0])}{label[1..]}",
                kind,
                [.. prefix, property],
                edm.Type.IsEnum() ? edm.Type.FullName() : null,
                permission,
                protectedProperties.GetValueOrDefault(property.Name));
        }
    }

    private static ReportFieldKind? Kind(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type switch
        {
            _ when type.IsEnum => ReportFieldKind.Enum,
            _ when type == typeof(string) => ReportFieldKind.Text,
            _ when type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) => ReportFieldKind.Integer,
            _ when type == typeof(decimal) || type == typeof(double) || type == typeof(float) => ReportFieldKind.Number,
            _ when type == typeof(DateTimeOffset) || type == typeof(DateTime) || type == typeof(DateOnly) => ReportFieldKind.Date,
            _ when type == typeof(bool) => ReportFieldKind.Boolean,
            _ when type == typeof(Guid) => ReportFieldKind.Guid,
            _ => null,
        };
    }

    private static string Label(PropertyInfo property) =>
        FacetRegistry.GetFacet(property.ReflectedType!, property)?.Label
        ?? property.GetCustomAttribute<DisplayAttribute>()?.GetName()
        ?? property.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName
        ?? Humanize(property.Name);

    internal static string Humanize(string name)
    {
        var words = Words().Split(name).Where(w => w.Length > 0).ToList();
        return string.Join(' ', words.Select((w, i) => i == 0 ? w : w.ToLowerInvariant()));
    }

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|_")]
    private static partial Regex Words();

    private sealed class Built(long version, IEdmModel model)
    {
        public long Version { get; } = version;

        public IEdmModel Model { get; } = model;

        public ConcurrentDictionary<string, ReportSource> Sources { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
