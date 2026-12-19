using System.Security.Cryptography;
using System.Text;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Records;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities;

public static class DynamicEntitiesServiceCollectionExtensions
{
    /// <summary>
    /// Schemas declared in code: the seed publishes them (<see cref="Schemas.CodeSchemaSync"/>). Call it where the migrations see it too (a module
    /// of the app, not only the api's Program.cs). Calls add up.
    /// </summary>
    public static IServiceCollection AddDynamicEntities(this IServiceCollection services, Action<DynamicEntitiesOptions>? configure = null)
    {
        var options = services.AddOptions<DynamicEntitiesOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        return services;
    }
}

public sealed class DynamicEntitiesOptions
{
    private readonly List<DynamicSchemaBuilder> _schemas = [];

    internal IReadOnlyList<DynamicSchemaBuilder> Schemas => _schemas;

    /// <param name="key">The name of the record type (<c>Move</c>); the entity set is <c>key + "s"</c> unless <see cref="DynamicSchemaBuilder.EntitySet"/> says otherwise.</param>
    public DynamicEntitiesOptions Schema(string key, Action<DynamicSchemaBuilder> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var builder = new DynamicSchemaBuilder(key);
        build(builder);
        _schemas.RemoveAll(s => s.Key == key);
        _schemas.Add(builder);
        return this;
    }
}

/// <summary>A schema in code: what is said about it, its groups and its properties, in the order they are declared.</summary>
public sealed class DynamicSchemaBuilder(string key)
{
    private readonly Dictionary<string, string> _titles = new(StringComparer.Ordinal);
    private readonly List<DynamicGroupDefinition> _groups = [];
    private readonly List<DynamicPropertyBuilder> _properties = [];
    private string? _entitySet;
    private string? _icon;
    private string? _displayTemplate;
    private DynamicGroupingStyle _groupingStyle;
    private DynamicPermissionMode _permissionMode;

    public string Key => key;

    /// <summary>The id of a property declared in code: the same wherever the code runs (a hash of key and name, a UUID of version 8).</summary>
    public static Guid PropertyId(string key, string name)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"coworkee-dynamic/{key}/{name}"));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    /// <summary>A property whose id <see cref="PropertyId"/> made: declared in code (an id the admin UI gives is of another version).</summary>
    public static bool IsDeclared(Guid propertyId) => propertyId.Version == 8;

    public DynamicSchemaBuilder EntitySet(string entitySet) => Set(() => _entitySet = entitySet);

    /// <param name="language">A language code; "en" is the fallback.</param>
    public DynamicSchemaBuilder Title(string language, string title) => Set(() => _titles[language] = title);

    public DynamicSchemaBuilder Icon(string icon) => Set(() => _icon = icon);

    /// <summary>The text that stands for a record, e.g. <c>{{Number}} - {{Customer.Name}}</c>.</summary>
    public DynamicSchemaBuilder DisplayTemplate(string template) => Set(() => _displayTemplate = template);

    public DynamicSchemaBuilder GroupingStyle(DynamicGroupingStyle style) => Set(() => _groupingStyle = style);

    /// <summary><see cref="DynamicPermissionMode.Owner"/>: the records follow the permissions of the schema their "belongs to" names.</summary>
    public DynamicSchemaBuilder PermissionMode(DynamicPermissionMode mode) => Set(() => _permissionMode = mode);

    /// <param name="titles">Per language; none: the name in English.</param>
    public DynamicSchemaBuilder Group(string name, params (string Language, string Title)[] titles) => Set(() =>
        _groups.Add(new(name, titles.Length == 0 ? new Dictionary<string, string> { ["en"] = name } : titles.ToDictionary(t => t.Language, t => t.Title), _groups.Count)));

    public DynamicPropertyBuilder Text(string name) => Add(name, DynamicPropertyType.Text);

    public DynamicPropertyBuilder LongText(string name) => Add(name, DynamicPropertyType.LongText);

    public DynamicPropertyBuilder Number(string name) => Add(name, DynamicPropertyType.Number);

    public DynamicPropertyBuilder Integer(string name) => Add(name, DynamicPropertyType.Integer);

    /// <summary>An amount with its currency (<c>NameCurrency</c>).</summary>
    public DynamicPropertyBuilder Money(string name) => Add(name, DynamicPropertyType.Money);

    public DynamicPropertyBuilder Date(string name) => Add(name, DynamicPropertyType.Date);

    public DynamicPropertyBuilder DateTime(string name) => Add(name, DynamicPropertyType.DateTime);

    public DynamicPropertyBuilder Boolean(string name) => Add(name, DynamicPropertyType.Boolean);

    /// <summary>One of <paramref name="values"/>, each its own title in English (<see cref="DynamicPropertyBuilder.Choice"/> adds titles).</summary>
    public DynamicPropertyBuilder Choice(string name, params string[] values) =>
        Add(name, DynamicPropertyType.Choice).Change(p => p with { Choices = [.. values.Select(v => new DynamicChoice(v, new Dictionary<string, string> { ["en"] = v }))] });

    /// <param name="target">The key of a schema, or the name of an entity set of the app's code.</param>
    public DynamicPropertyBuilder Reference(string name, string target) => Add(name, DynamicPropertyType.Reference).Change(p => p with { Reference = new DynamicReference(target) });

    public DynamicPropertyBuilder Files(string name) => Add(name, DynamicPropertyType.Files);

    public DynamicPropertyBuilder Email(string name) => Add(name, DynamicPropertyType.Email);

    public DynamicPropertyBuilder Url(string name) => Add(name, DynamicPropertyType.Url);

    public DynamicPropertyBuilder Phone(string name) => Add(name, DynamicPropertyType.Phone);

    /// <summary>What the schema says about itself, over what it says now (<paramref name="stored"/>: what the code does not declare stays).</summary>
    internal SchemaRequest Request(SchemaRequest? stored) => (stored ?? new SchemaRequest(key, _entitySet ?? key + "s", new Dictionary<string, string>())) with
    {
        Key = key,
        EntitySet = _entitySet ?? key + "s",
        Titles = _titles.Count == 0 ? new Dictionary<string, string> { ["en"] = key } : new Dictionary<string, string>(_titles),
        Icon = _icon,
        DisplayTemplate = _displayTemplate,
        GroupingStyle = _groupingStyle,
        PermissionMode = _permissionMode,
    };

    internal DynamicSchemaDefinition Definition() => new([.. _groups], [.. _properties.Select((p, order) => p.Definition with { Order = order })]);

    private DynamicSchemaBuilder Set(Action set)
    {
        set();
        return this;
    }

    private DynamicPropertyBuilder Add(string name, DynamicPropertyType type)
    {
        var property = new DynamicPropertyBuilder(new DynamicPropertyDefinition(PropertyId(key, name), name, type));
        _properties.Add(property);
        return property;
    }
}

/// <summary>One property of a schema in code.</summary>
public sealed class DynamicPropertyBuilder
{
    internal DynamicPropertyBuilder(DynamicPropertyDefinition definition) => Definition = definition;

    internal DynamicPropertyDefinition Definition { get; private set; }

    /// <param name="mode"><see cref="RequiredMode.Warn"/>: saved with a warning.</param>
    public DynamicPropertyBuilder Required(RequiredMode mode = RequiredMode.Block) => Change(p => p with { Required = mode });

    public DynamicPropertyBuilder Unique() => Change(p => p with { Unique = true });

    public DynamicPropertyBuilder Min(decimal min) => Change(p => p with { Min = min });

    public DynamicPropertyBuilder Max(decimal max) => Change(p => p with { Max = max });

    public DynamicPropertyBuilder MaxLength(int length) => Change(p => p with { MaxLength = length });

    public DynamicPropertyBuilder Pattern(string pattern) => Change(p => p with { Pattern = pattern });

    /// <summary>The value of a new record: a value of the property's type (a text, a number, a date, the key of a record).</summary>
    public DynamicPropertyBuilder Default(object? value) => Change(p => p with { Default = RecordValues.Write(value) });

    public DynamicPropertyBuilder InGroup(string group) => Change(p => p with { Group = group });

    public DynamicPropertyBuilder Facet(FacetMode mode) => Change(p => p with { Facet = mode });

    public DynamicPropertyBuilder Searchable() => Change(p => p with { Searchable = true });

    public DynamicPropertyBuilder Indexed() => Change(p => p with { Indexed = true });

    /// <summary>Masked in the audit trail.</summary>
    public DynamicPropertyBuilder Sensitive() => Change(p => p with { Sensitive = true });

    /// <summary>A reference: the record belongs to the one it refers to (one per schema, to another schema).</summary>
    public DynamicPropertyBuilder BelongsTo() => Change(p => p with { Reference = (p.Reference ?? throw new InvalidOperationException($"'{p.Name}' is no reference.")) with { BelongsTo = true } });

    public DynamicPropertyBuilder Title(string language, string title) => Change(p => p with { Titles = new Dictionary<string, string>(p.Titles) { [language] = title } });

    /// <summary>A choice: the title of one of its values in a language.</summary>
    public DynamicPropertyBuilder Choice(string value, string language, string title) => Change(p => p with
    {
        Choices = [.. (p.Choices ?? []).Select(c => c.Value == value ? c with { Titles = new Dictionary<string, string>(c.Titles) { [language] = title } } : c)],
    });

    public DynamicPropertyBuilder HideInList() => Change(p => p with { ShowInList = false });

    internal DynamicPropertyBuilder Change(Func<DynamicPropertyDefinition, DynamicPropertyDefinition> change)
    {
        Definition = change(Definition);
        return this;
    }
}
