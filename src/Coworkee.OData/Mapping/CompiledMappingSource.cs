using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using Coworkee.Contracts.Data;
using Coworkee.Domain;
using Coworkee.Formulas;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData.Transfer.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Coworkee.OData.Mapping;

/// <summary>
/// The records of a compiled set as the source of a mapping or of an external API binding: its simple members (enums by name), references followed
/// by a path (<c>{PortOfLoading.UnLoCode}</c>, at most <see cref="MostNavigations"/> steps) and collections through <c>children("Containers")</c>
/// (<c>count(children("Containers"))</c>, <c>sum(children("Containers").Weight)</c>). Every row a path reaches is read as its own set lists it for the
/// current user: a set he may not read is an error of the rule, a row its row filters hide is no value (a reference) or left out (a collection),
/// and only the members he may read of it count.
/// </summary>
internal sealed class CompiledMappingSource(IServiceProvider services, ODataEntityRegistry registry)
{
    /// <summary>The most references one path follows.</summary>
    public const int MostNavigations = 3;

    private static readonly MethodInfo VisibleKeysMethod = typeof(CompiledMappingSource).GetMethod(nameof(VisibleKeysAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo ReloadMethod = typeof(CompiledMappingSource).GetMethod(nameof(ReloadAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly Dictionary<Type, bool> _granted = [];
    private readonly Dictionary<Type, IReadOnlySet<string>> _members = [];

    /// <summary>The names a formula may start with: the simple members the user may read and the navigations to sets he may read.</summary>
    public async Task<IReadOnlyCollection<string>> ReadableAsync(Type type, CancellationToken cancellationToken)
    {
        var readable = new HashSet<string>(await MembersAsync(type, cancellationToken), StringComparer.OrdinalIgnoreCase);
        foreach (var navigation in Navigations(Model(type)))
        {
            if (navigation.PropertyInfo is not null && await GrantedAsync(navigation.TargetEntityType.ClrType, cancellationToken))
            {
                readable.Add(navigation.Name);
            }
        }

        return readable;
    }

    /// <summary>The members the user may read, the references to sets he may read with their members (up to <see cref="MostNavigations"/> steps) and the collections.</summary>
    public async Task<IReadOnlyList<FormulaFieldDto>> FieldsAsync(Type type, CancellationToken cancellationToken)
    {
        var fields = new List<FormulaFieldDto>();
        await AddAsync(Model(type), type, string.Empty, 0);
        return fields;

        async Task AddAsync(IEntityType? entity, Type clr, string prefix, int depth)
        {
            var members = await MembersAsync(clr, cancellationToken);
            foreach (var property in clr.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => members.Contains(p.Name)).OrderBy(p => p.MetadataToken))
            {
                fields.Add(new(prefix + property.Name, TypeOf(property.PropertyType)));
            }

            foreach (var navigation in Navigations(entity).Where(n => n.PropertyInfo is not null).OrderBy(n => n.Name, StringComparer.Ordinal))
            {
                var target = navigation.TargetEntityType;
                if (Key(target) is null || !await GrantedAsync(target.ClrType, cancellationToken))
                {
                    continue;
                }

                if (navigation.IsCollection)
                {
                    // children("Set") reads the records of the record itself, and one member of each
                    if (depth == 0)
                    {
                        fields.Add(new(navigation.Name, target.ClrType.Name, FormulaFieldKind.Collection));
                        fields.AddRange((await MembersAsync(target.ClrType, cancellationToken)).Order(StringComparer.Ordinal)
                            .Select(m => new FormulaFieldDto($"{navigation.Name}.{m}", TypeOf(target.ClrType.GetProperty(m)?.PropertyType))));
                    }
                }
                else if (depth < MostNavigations)
                {
                    fields.Add(new(prefix + navigation.Name, target.ClrType.Name, FormulaFieldKind.Reference));
                    await AddAsync(target, target.ClrType, $"{prefix}{navigation.Name}.", depth + 1);
                }
            }
        }
    }

    /// <summary>The type of a member for people (English, the client translates): Text, Number, Date, Date and time, Yes or no, Id, Choice, or the name of the type.</summary>
    internal static string TypeOf(Type? type) => (Nullable.GetUnderlyingType(type ?? typeof(object)) ?? type) switch
    {
        { } t when t == typeof(string) => "Text",
        { IsEnum: true } => "Choice",
        { } t when t == typeof(decimal) || t == typeof(double) || t == typeof(float) || t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte) => "Number",
        { } t when t == typeof(DateOnly) => "Date",
        { } t when t == typeof(DateTime) || t == typeof(DateTimeOffset) => "Date and time",
        { } t when t == typeof(bool) => "Yes or no",
        { } t when t == typeof(Guid) => "Id",
        { } t => t.Name,
        _ => "Value",
    };

    public async Task<IReadOnlyList<IFormulaContext>> ContextsAsync(Type type, IReadOnlyList<object> records, IReadOnlyList<Formula> formulas, CancellationToken cancellationToken)
    {
        var root = Model(type);
        var plans = new Dictionary<FormulaPath, Plan>();
        foreach (var path in formulas.SelectMany(f => f.Paths).Distinct())
        {
            plans[path] = await PlanAsync(root, path.Segments, path.Text, cancellationToken);
        }

        var children = new Dictionary<(string Set, string? Member), Plan>();
        foreach (var (set, member) in formulas.SelectMany(f => f.Children).Distinct())
        {
            children[(set, member)] = await ChildrenPlanAsync(root, set, member, cancellationToken);
        }

        var followed = plans.Values.Concat(children.Values).Where(p => p.Error is null && p.Steps.Count > 0).ToList();
        if (followed.Count == 0 || root is null)
        {
            return [.. records.Select(r => (IFormulaContext)new Context(r, plans, children, null))];
        }

        // loaded with their navigations; each row reached then counts only when its own set lists it for the user
        var includes = followed.Select(p => string.Join('.', p.Steps.Select(s => s.Name))).Distinct().ToList();
        var loaded = await (Task<List<object>>)ReloadMethod.MakeGenericMethod(type).Invoke(this, [records, root, includes, cancellationToken])!;
        var reached = new Dictionary<IEntityType, HashSet<object>>();
        foreach (var plan in followed)
        {
            IEnumerable<object> current = loaded;
            foreach (var step in plan.Steps)
            {
                current = current.SelectMany(o => Targets(o, step)).ToList();
                var keys = reached.TryGetValue(step.TargetEntityType, out var known) ? known : reached[step.TargetEntityType] = [];
                keys.UnionWith(current.Select(o => Key(step.TargetEntityType)!.PropertyInfo!.GetValue(o)!));
            }
        }

        var visible = new Dictionary<Type, HashSet<object>>();
        foreach (var (target, keys) in reached)
        {
            var key = Key(target)!;
            visible[target.ClrType] = keys.Count == 0
                ? []
                : await (Task<HashSet<object>>)VisibleKeysMethod.MakeGenericMethod(target.ClrType).Invoke(this, [key.Name, key.ClrType, keys.ToList(), cancellationToken])!;
        }

        return [.. loaded.Select(r => (IFormulaContext)new Context(r, plans, children, visible))];
    }

    private sealed record Plan(IReadOnlyList<INavigationBase> Steps, string? Member, string? Error, bool Collection = false)
    {
        public static Plan Refused(string error) => new([], null, error);
    }

    private async Task<Plan> PlanAsync(IEntityType? root, IReadOnlyList<string> segments, string text, CancellationToken cancellationToken)
    {
        if (root is null)
        {
            return segments.Count == 1 ? new Plan([], segments[0], null) : Plan.Refused($"{{{text}}} is no value.");
        }

        if (segments.Count - 1 > MostNavigations)
        {
            return Plan.Refused($"{{{text}}}: a path follows at most {MostNavigations} references.");
        }

        var steps = new List<INavigationBase>();
        var current = root;
        foreach (var name in segments.SkipLast(1))
        {
            if (Navigation(current, name) is not { IsCollection: false, PropertyInfo: not null } navigation)
            {
                return Plan.Refused(Navigation(current, name) is { IsCollection: true }
                    ? $"{{{text}}}: {name} has many records; read them with children(\"{name}\")."
                    : $"{{{text}}} is no value.");
            }

            if (Key(navigation.TargetEntityType) is null || !await GrantedAsync(navigation.TargetEntityType.ClrType, cancellationToken))
            {
                return Plan.Refused($"{{{text}}} cannot be read.");
            }

            steps.Add(navigation);
            current = navigation.TargetEntityType;
        }

        var member = segments[^1];
        if (Navigation(current, member) is not null)
        {
            return Plan.Refused($"{{{text}}} is a record, no value; name one of its members ({{{text}.Name}}).");
        }

        // the first member of the record itself is checked against what the user may read before (MappingEvaluator.Parse)
        return steps.Count == 0 || (await MembersAsync(current.ClrType, cancellationToken)).Contains(member)
            ? new Plan(steps, member, null)
            : Plan.Refused($"{{{text}}} cannot be read.");
    }

    private async Task<Plan> ChildrenPlanAsync(IEntityType? root, string set, string? member, CancellationToken cancellationToken)
    {
        if (root is null || Navigation(root, set) is not { IsCollection: true, PropertyInfo: not null } navigation)
        {
            return Plan.Refused($"There are no records of {set} here.");
        }

        if (Key(navigation.TargetEntityType) is null || !await GrantedAsync(navigation.TargetEntityType.ClrType, cancellationToken))
        {
            return Plan.Refused($"The records of {set} cannot be read.");
        }

        return member is null || (await MembersAsync(navigation.TargetEntityType.ClrType, cancellationToken)).Contains(member)
            ? new Plan([navigation], member, null, Collection: true)
            : Plan.Refused($"children(\"{set}\").{member} cannot be read.");
    }

    private static IEnumerable<object> Targets(object record, INavigationBase navigation) => navigation.PropertyInfo!.GetValue(record) switch
    {
        null => [],
        IEnumerable many when navigation.IsCollection => many.Cast<object>(),
        var one => [one],
    };

    // a one-to-many collection or a reference (INavigation) or a many-to-many collection through its join (ISkipNavigation); Include loads both
    private static INavigationBase? Navigation(IEntityType type, string name) => (INavigationBase?)type.FindNavigation(name) ?? type.FindSkipNavigation(name);

    private static IEnumerable<INavigationBase> Navigations(IEntityType? type) => type is null ? [] : type.GetNavigations().Cast<INavigationBase>().Concat(type.GetSkipNavigations());

    private static IProperty? Key(IEntityType type) => type.FindPrimaryKey()?.Properties is [{ PropertyInfo: not null } key] ? key : null;

    private IEntityType? Model(Type type) => services.DbContextFor(type).Model.FindEntityType(type);

    private async Task<bool> GrantedAsync(Type type, CancellationToken cancellationToken)
    {
        if (!_granted.TryGetValue(type, out var granted))
        {
            _granted[type] = granted = await ODataEntityAccess.IsGrantedAsync(services, type, cancellationToken);
        }

        return granted;
    }

    // of a registered set what MappingEvaluator.MembersAsync says; of another type (a part of the record no set lists) its plain members that are not sensitive
    private async Task<IReadOnlySet<string>> MembersAsync(Type type, CancellationToken cancellationToken)
    {
        if (!_members.TryGetValue(type, out var members))
        {
            _members[type] = members = registry.Find(type) is { } set
                ? await MappingEvaluator.MembersAsync(services, set, cancellationToken)
                : type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => ImportField.IsSimple(p.PropertyType) && !p.IsDefined(typeof(SensitiveAttribute)))
                    .Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        return members;
    }

    // the records again, with what the rules read; in the order given, through the set's own rows (VisibleAsync)
    private async Task<List<object>> ReloadAsync<T>(IReadOnlyList<object> records, IEntityType root, List<string> includes, CancellationToken cancellationToken)
        where T : class
    {
        var key = Key(root) ?? throw new InvalidOperationException($"{root.ClrType.Name} has no single key.");
        var keys = records.Select(r => key.PropertyInfo!.GetValue(r)).ToList();
        var query = (await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken)).Where(Contains<T>(key.Name, key.ClrType, keys));
        query = includes.Aggregate(query, (q, include) => q.Include(include));
        // ponytail: one query per collection (split); thousands of records with large collections load them all, page the records when that hurts
        var loaded = (await query.AsSplitQuery().ToListAsync(cancellationToken)).ToDictionary(e => key.PropertyInfo!.GetValue(e)!);
        return [.. records.Select(r => loaded.TryGetValue(key.PropertyInfo!.GetValue(r)!, out var again) ? again : r)];
    }

    private async Task<HashSet<object>> VisibleKeysAsync<T>(string key, Type keyType, List<object> keys, CancellationToken cancellationToken)
        where T : class
    {
        var row = Expression.Parameter(typeof(T));
        var select = Expression.Lambda<Func<T, object>>(Expression.Convert(Expression.Property(row, key), typeof(object)), row);
        var query = (await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken)).Where(Contains<T>(key, keyType, keys)).Select(select);
        return [.. await query.ToListAsync(cancellationToken)];
    }

    private static Expression<Func<T, bool>> Contains<T>(string key, Type keyType, IEnumerable<object?> keys)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(keyType))!;
        foreach (var value in keys)
        {
            list.Add(value);
        }

        var row = Expression.Parameter(typeof(T));
        var contains = typeof(Enumerable).GetMethods().First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(keyType);
        return Expression.Lambda<Func<T, bool>>(Expression.Call(contains, Expression.Constant(list), Expression.Property(row, key)), row);
    }

    private sealed class Context(object record, Dictionary<FormulaPath, Plan> plans, Dictionary<(string, string?), Plan> children, Dictionary<Type, HashSet<object>>? visible)
        : IFormulaContext
    {
        public object? Value(FormulaPath path, FormulaScope scope)
        {
            var plan = plans.TryGetValue(path, out var known) ? known : Plan.Refused($"{{{path.Text}}} is no value.");
            if (plan.Error is not null)
            {
                throw new FormulaException(FormulaErrorKind.UnknownName, plan.Error);
            }

            var current = record;
            foreach (var step in plan.Steps)
            {
                current = Shown(step, step.PropertyInfo!.GetValue(current));
                if (current is null)
                {
                    return null;
                }
            }

            return Member(current, plan.Member!, path.Text);
        }

        public object? Constant(string name, DateOnly at) => throw new FormulaException(FormulaErrorKind.UnknownName, $"There is no constant '{name}' here.");

        public IReadOnlyList<object?> Children(string set, string? member, FormulaScope scope)
        {
            var plan = children.TryGetValue((set, member), out var known) ? known : Plan.Refused($"There are no records of {set} here.");
            if (plan.Error is not null)
            {
                throw new FormulaException(FormulaErrorKind.UnknownName, plan.Error);
            }

            var step = plan.Steps[0];
            var rows = (step.PropertyInfo!.GetValue(record) as IEnumerable)?.Cast<object>().Where(r => Shown(step, r) is not null) ?? [];
            return [.. rows.Select(r => member is null ? true : Member(r, member, $"{set}.{member}"))];
        }

        private object? Shown(INavigationBase step, object? target) =>
            target is null || visible is null || (visible.TryGetValue(step.TargetEntityType.ClrType, out var keys) && keys.Contains(Key(step.TargetEntityType)!.PropertyInfo!.GetValue(target)!))
                ? target
                : null;

        // an enum by its name, as the lists and the API show it
        private static object? Member(object owner, string name, string text)
        {
            var property = owner.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                ?? throw new FormulaException(FormulaErrorKind.UnknownName, $"{{{text}}} is no value.");
            return property.GetValue(owner) is Enum value ? value.ToString() : property.GetValue(owner);
        }
    }
}
