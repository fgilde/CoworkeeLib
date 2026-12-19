using System.Linq.Expressions;
using System.Reflection;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Api;

/// <summary>
/// A set as a type of the developer: a projection of the record type (<c>new T(r.Number, ...)</c> or <c>new T { Number = r.Number }</c>), so EF
/// translates what is asked of <typeparamref name="T"/>. The members are those of the current version.
/// </summary>
internal sealed class TypedDynamicSet<T>(DynamicSet set) : IDynamicSet<T>
    where T : class
{
    // ponytail: sync over async (permission, data filters) because the query must start synchronously; in ASP.NET Core there is no context to
    // block. FindAsync and CreateAsync stay async
    public IQueryable<T> Query()
    {
        var (model, rows) = set.VisibleAsync(CancellationToken.None).GetAwaiter().GetResult();
        var record = Expression.Parameter(model.ClrType, "r");
        var select = Expression.Call(typeof(Queryable), nameof(Queryable.Select), [model.ClrType, typeof(T)], rows.Expression,
            Expression.Quote(Expression.Lambda(Map(model, record), record)));
        return rows.Provider.CreateQuery<T>(select);
    }

    public async Task<T?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var record = (DynamicRecord?)await set.FindAsync(id, cancellationToken);
        if (record is null)
        {
            return null;
        }

        var model = set.Owner.Runtime.Current.Find(record.GetType()) ?? throw new Runtime.DynamicSchemaChangedException();
        var parameter = Expression.Parameter(typeof(object), "r");
        return Expression.Lambda<Func<object, T>>(Map(model, Expression.Convert(parameter, model.ClrType)), parameter).Compile()(record);
    }

    public async Task<Guid> CreateAsync(T values, CancellationToken cancellationToken = default)
    {
        await set.Owner.Runtime.EnsureCurrentAsync(cancellationToken);
        var model = set.Owner.Runtime.Current.Find(set.Name) ?? throw new DynamicRecordException([Records.RecordHandlers.SetNotFound]);
        _ = Map(model, Expression.Parameter(model.ClrType));
        var named = Members().Where(m => !IsId(m.Name)).Select(m => (m.Name, Value: m.Property.GetValue(values))).Where(m => m.Value is not null)
            .ToDictionary(m => m.Name, m => m.Value);
        return await set.CreateAsync(named, cancellationToken);
    }

    /// <summary>The body that makes a <typeparamref name="T"/> of <paramref name="record"/>; throws naming every property that does not fit.</summary>
    private static Expression Map(DynamicSetModel model, Expression record)
    {
        var version = model.Schema.CurrentVersion;
        var problems = new List<string>();
        var values = new List<Expression>();
        foreach (var (name, property) in Members())
        {
            var member = IsId(name) ? nameof(DynamicRecord.Id) : model.MemberOf(version, name);
            if (member is null || model.ClrType.GetProperty(member) is not { } source)
            {
                problems.Add($"{name} (no property of version {version})");
            }
            else if (source.PropertyType != property.PropertyType)
            {
                problems.Add($"{name} ({Name(property.PropertyType)}, the schema has {Name(source.PropertyType)})");
            }
            else
            {
                values.Add(Expression.Property(record, source));
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"The type {typeof(T).Name} does not fit the schema '{model.Schema.Key}': {string.Join(", ", problems)}.");
        }

        return Constructor() is { } constructor
            // with the members: EF finds what a Where on T reads in the arguments
            ? Expression.New(constructor, values, Members().Select(m => (MemberInfo)m.Property))
            : Expression.MemberInit(Expression.New(typeof(T)), Members().Zip(values, (m, value) => (MemberBinding)Expression.Bind(m.Property, value)));
    }

    // a type without a parameterless constructor (a positional record): the parameters of its longest one, each with the property of its name
    private static ConstructorInfo? Constructor() => typeof(T).GetConstructor(Type.EmptyTypes) is null
        ? typeof(T).GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault()
        : null;

    private static IReadOnlyList<(string Name, PropertyInfo Property)> Members() => Constructor() is { } constructor
        ? [.. constructor.GetParameters().Select(p => (p.Name!, typeof(T).GetProperty(p.Name!, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
            ?? throw new InvalidOperationException($"The type {typeof(T).Name} has a constructor parameter '{p.Name}' without a property of that name.")))]
        : [.. typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && p.CanRead).Select(p => (p.Name, p))];

    private static bool IsId(string name) => string.Equals(name, nameof(DynamicRecord.Id), StringComparison.OrdinalIgnoreCase);

    private static string Name(Type type) => Nullable.GetUnderlyingType(type) is { } inner ? inner.Name + "?" : type.Name;
}
