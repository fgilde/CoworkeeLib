using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using Coworkee.Application.Groups;
using Coworkee.Contracts.Alerts;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Coworkee.Alerts;

/// <summary>What a rule finds, as the current user reads the set (permission, row filters, data filters, tenant); the user's group selection does not narrow it.</summary>
internal static class AlertRows
{
    private static readonly string[] LabelNames = ["Name", "DisplayName", "Title", "Number", "Code", "Reference", "FullName", "Email", "UserName"];

    private static readonly MethodInfo CheckMethod = typeof(AlertRows).GetMethod(nameof(CheckTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo VisibleMethod = typeof(AlertRows).GetMethod(nameof(VisibleTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>The own property of the set a rule names (case-insensitive), null when there is none.</summary>
    public static PropertyInfo? Property(Type entityType, string? name) =>
        string.IsNullOrEmpty(name) || name.IndexOfAny(['.', '/']) >= 0 ? null : entityType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

    public static bool IsDate(Type type) => (Nullable.GetUnderlyingType(type) ?? type) is var t && (t == typeof(DateTimeOffset) || t == typeof(DateTime) || t == typeof(DateOnly));

    public static bool IsNumber(Type type) => (Nullable.GetUnderlyingType(type) ?? type) is var t
        && (t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(decimal) || t == typeof(double) || t == typeof(float));

    /// <summary>The label of a row: the rule's field, else the first open text property with a common name; never a hidden or protected one on its own.</summary>
    public static string? LabelField(ODataEntityRegistration set, AlertRule rule)
    {
        if (rule.LabelField is { } named)
        {
            return Property(set.EntityType, named)?.Name;
        }

        bool Open(PropertyInfo p) => p.PropertyType == typeof(string) && !set.HiddenProperties.Contains(p.Name, StringComparer.OrdinalIgnoreCase)
            && !set.ProtectedProperties.ContainsKey(p.Name);
        return LabelNames.Select(n => Property(set.EntityType, n)).FirstOrDefault(p => p is not null && Open(p))?.Name;
    }

    /// <summary>Every field the rule reads, the label it uses included: whoever learns of its alerts must read all of them.</summary>
    public static IReadOnlyList<string> Fields(ODataEntityRegistration set, AlertRule rule) =>
        [.. rule.Fields().Append(LabelField(set, rule)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// The rows of the rule as the current user reads them, up to <paramref name="cap"/> and ordered by id, and which of <paramref name="open"/> no longer
    /// match; <paramref name="only"/> limits the check to one row (a change signal). A rule that cannot be read is a problem, never an exception.
    /// </summary>
    public static Task<AlertCheck> CheckAsync(
        IServiceProvider services, ODataEntityRegistration set, AlertRule rule, IReadOnlyCollection<Guid> open, DateTimeOffset now, int cap, Guid? only, CancellationToken cancellationToken,
        bool count = false) =>
        (Task<AlertCheck>)CheckMethod.MakeGenericMethod(set.EntityType).Invoke(null, [services, set, rule, open, now, cap, only, count, cancellationToken])!;

    /// <summary>How many rows match now, as the current user reads them, and the first <paramref name="take"/> of them.</summary>
    public static async Task<(int Count, IReadOnlyList<AlertMatch> Rows, string? Problem)> PreviewAsync(
        IServiceProvider services, ODataEntityRegistration set, AlertRule rule, DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        var check = await CheckAsync(services, set, rule, [], now, take, null, cancellationToken, count: true);
        return (check.Count ?? 0, check.Matches, check.Problem);
    }

    /// <summary>The ids of <paramref name="ids"/> the current user reads in the set, when he may also read every field of the rule; else none.</summary>
    public static async Task<IReadOnlySet<Guid>> VisibleAsync(
        IServiceProvider services, ODataEntityRegistration set, IReadOnlyCollection<string> fields, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0 || !await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken)
            || await EntityQueryRules.UnreadableAsync(services, set, fields, cancellationToken) is not null)
        {
            return new HashSet<Guid>();
        }

        return await (Task<IReadOnlySet<Guid>>)VisibleMethod.MakeGenericMethod(set.EntityType).Invoke(null, [services, ids, cancellationToken])!;
    }

    private static async Task<IReadOnlySet<Guid>> VisibleTypedAsync<TEntity>(IServiceProvider services, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        where TEntity : class
    {
        using var unnarrowed = GroupScope.Unnarrowed();
        var rows = await ODataEntityAccess.VisibleAsync<TEntity>(services, cancellationToken);
        if (ExpressionEqualityComparer.Instance.Equals(rows.Expression, services.DbContextFor(typeof(TEntity)).Set<TEntity>().AsNoTracking().Expression))
        {
            // no row filter narrows the set for this user: he reads every row of his tenant, the ids came from it
            return new HashSet<Guid>(ids);
        }

        var visible = new HashSet<Guid>();
        foreach (var chunk in ids.Chunk(500))
        {
            visible.UnionWith(await rows.Where(IdIn<TEntity>(chunk)).Select(IdOf<TEntity>()).ToListAsync(cancellationToken));
        }

        return visible;
    }

    private static async Task<AlertCheck> CheckTypedAsync<TEntity>(
        IServiceProvider services, ODataEntityRegistration set, AlertRule rule, IReadOnlyCollection<Guid> open, DateTimeOffset now, int cap, Guid? only, bool count,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        using var unnarrowed = GroupScope.Unnarrowed();
        if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
        {
            return AlertCheck.Failed($"The owner of the rule may not read {set.EntitySet}.");
        }

        if (await EntityQueryRules.UnreadableAsync(services, set, Fields(set, rule), cancellationToken) is { } field)
        {
            return AlertCheck.Failed($"The owner of the rule may not read {field} of {set.EntitySet}.");
        }

        Expression<Func<TEntity, bool>>? filter;
        Expression<Func<TEntity, bool>>? time;
        try
        {
            filter = string.IsNullOrWhiteSpace(rule.Filter) ? null : EntityQueryRules.Predicate<TEntity>(services, set, rule.Filter, now);
            time = Time<TEntity>(rule, now);
        }
        catch (InvalidOperationException exception)
        {
            // a filter or a field that no longer fits the model checks nothing, as a broken data filter hides every row
            return AlertCheck.Failed(exception.Message);
        }

        var rows = await ODataEntityAccess.VisibleAsync<TEntity>(services, cancellationToken);
        rows = filter is null ? rows : rows.Where(filter);
        rows = time is null ? rows : rows.Where(time);
        if (only is { } id)
        {
            rows = rows.Where(IdIn<TEntity>([id]));
        }

        var found = await rows.OrderBy(IdOf<TEntity>()).Select(Projection<TEntity>(set, rule)).Take(cap + 1).ToListAsync(cancellationToken);
        var truncated = found.Count > cap;
        var matches = found.Take(cap).Select(r => new AlertMatch(r.Id, Text(r.Label), Text(r.Value))).ToList();

        // the cap cut the list: open rows beyond it are asked by id before they count as cleared
        var stillMatching = new HashSet<Guid>(matches.Select(m => m.Id));
        if (truncated)
        {
            foreach (var chunk in open.Where(o => !stillMatching.Contains(o)).Chunk(500))
            {
                stillMatching.UnionWith(await rows.Where(IdIn<TEntity>(chunk)).Select(IdOf<TEntity>()).ToListAsync(cancellationToken));
            }
        }

        return new AlertCheck(matches, truncated, [.. open.Where(o => !stillMatching.Contains(o))], null)
        {
            Count = count ? await rows.CountAsync(cancellationToken) : null,
        };
    }

    /// <summary>
    /// Overdue: the date is older than now less the period, and the empty field is still null; Stale: the date is older than now less the period.
    /// The moment is a parameter of the query, not a constant, so the database plans the query once.
    /// </summary>
    /// <exception cref="InvalidOperationException">A field the rule names is gone or no date.</exception>
    internal static Expression<Func<TEntity, bool>>? Time<TEntity>(AlertRule rule, DateTimeOffset now)
    {
        if (rule.Condition is not (AlertCondition.Overdue or AlertCondition.Stale))
        {
            return null;
        }

        var row = Expression.Parameter(typeof(TEntity), "row");
        var date = Property(typeof(TEntity), rule.DateField) ?? throw new InvalidOperationException($"{typeof(TEntity).Name} has no property {rule.DateField}.");
        Expression body = Expression.LessThan(Expression.Property(row, date), Moment(date.PropertyType, now - (rule.Period ?? TimeSpan.Zero)));
        if (rule.Condition == AlertCondition.Overdue && !string.IsNullOrEmpty(rule.EmptyField))
        {
            var empty = Property(typeof(TEntity), rule.EmptyField) ?? throw new InvalidOperationException($"{typeof(TEntity).Name} has no property {rule.EmptyField}.");
            body = Expression.AndAlso(body, Expression.Equal(Expression.Property(row, empty), Expression.Constant(null, empty.PropertyType)));
        }

        return Expression.Lambda<Func<TEntity, bool>>(body, row);
    }

    // the moment in the property's type, read from a closure so EF sends it as a parameter
    private static MemberExpression Moment(Type type, DateTimeOffset moment)
    {
        var plain = Nullable.GetUnderlyingType(type) ?? type;
        object value = plain == typeof(DateTimeOffset) ? moment.ToUniversalTime()
            : plain == typeof(DateTime) ? moment.UtcDateTime
            : plain == typeof(DateOnly) ? DateOnly.FromDateTime(moment.UtcDateTime)
            : throw new InvalidOperationException($"A {plain.Name} is no date.");
        var box = Activator.CreateInstance(typeof(Box<>).MakeGenericType(type), value)!;
        return Expression.Property(Expression.Constant(box), nameof(Box<int>.Value));
    }

    private static Expression<Func<TEntity, AlertRow>> Projection<TEntity>(ODataEntityRegistration set, AlertRule rule)
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        Expression Read(string? name) => Property(typeof(TEntity), name) is { } property
            ? Expression.Convert(Expression.Property(row, property), typeof(object))
            : Expression.Constant(null, typeof(object));
        var value = rule.Condition is AlertCondition.Overdue or AlertCondition.Stale ? rule.DateField : null;
        return Expression.Lambda<Func<TEntity, AlertRow>>(
            Expression.MemberInit(Expression.New(typeof(AlertRow)),
                Expression.Bind(typeof(AlertRow).GetProperty(nameof(AlertRow.Id))!, Expression.Property(row, "Id")),
                Expression.Bind(typeof(AlertRow).GetProperty(nameof(AlertRow.Label))!, Read(LabelField(set, rule))),
                Expression.Bind(typeof(AlertRow).GetProperty(nameof(AlertRow.Value))!, Read(value))),
            row);
    }

    private static Expression<Func<TEntity, Guid>> IdOf<TEntity>()
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        return Expression.Lambda<Func<TEntity, Guid>>(Expression.Property(row, "Id"), row);
    }

    private static Expression<Func<TEntity, bool>> IdIn<TEntity>(IReadOnlyCollection<Guid> ids)
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        var list = Expression.Property(Expression.Constant(new Box<List<Guid>>([.. ids])), nameof(Box<int>.Value));
        return Expression.Lambda<Func<TEntity, bool>>(Expression.Call(list, typeof(List<Guid>).GetMethod(nameof(List<Guid>.Contains))!, Expression.Property(row, "Id")), row);
    }

    /// <summary>
    /// A value as alerts show it: dates in UTC to the minute (a DateOnly as the day), numbers invariant without trailing zeros, enums by name, text as it is.
    /// <paramref name="type"/> is the property's type; without it a CLR value tells its own and only JSON and text are guessed. The old value of a change
    /// comes from the database with the column's scale (119.0000), the new one as it was sent (159): only without the zeros do both read alike.
    /// </summary>
    public static string? Text(object? value, Type? type = null)
    {
        type ??= value is JsonElement ? null : value?.GetType();
        var day = value is DateOnly || (type is not null && (Nullable.GetUnderlyingType(type) ?? type) == typeof(DateOnly));
        return Normalize(value, type) switch
        {
            null => null,
            DateTimeOffset date when day => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset date => date.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
            decimal number => Trim(number).ToString(CultureInfo.InvariantCulture),
            var other => other.ToString(),
        };
    }

    /// <summary>The number without the trailing zeros of its scale (119.0000 is 119, 12.50 is 12.5); the value stays the same.</summary>
    public static decimal Trim(decimal number) => number / 1.000000000000000000000000000000000m;

    /// <summary>
    /// A value to compare, read as the property's type: dates (DateTimeOffset, DateTime, DateOnly, ISO text) as DateTimeOffset, numbers as decimal, enums
    /// by name, anything else as text (a text property's "00123" stays text). JSON values of the outbox the same way. A DateTime without a kind counts as UTC.
    /// Without <paramref name="type"/> (a signal for a property the app does not know) numbers and ISO dates in text are guessed.
    /// </summary>
    public static object? Normalize(object? value, Type? type = null)
    {
        if (value is null or JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined })
        {
            return null;
        }

        var plain = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        return plain switch
        {
            null => Date(value) ?? Number(value) ?? Raw(value),
            { IsEnum: true } => EnumName(plain, value),
            _ when IsDate(plain) => Date(value) ?? Raw(value),
            _ when IsNumber(plain) => Number(value) ?? Raw(value),
            _ => Raw(value),
        };
    }

    private static object? Date(object value) => value switch
    {
        DateTimeOffset date => date,
        DateTime date => new DateTimeOffset(date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date.ToUniversalTime()),
        DateOnly date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        JsonElement { ValueKind: JsonValueKind.String } json => Date(json.GetString()!),
        string text when text.Length >= 8 && !decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out _)
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) => date,
        _ => null,
    };

    private static object? Number(object value) => value switch
    {
        int or long or short or byte or decimal or double or float => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
        JsonElement { ValueKind: JsonValueKind.Number } json when json.TryGetDecimal(out var number) => number,
        JsonElement { ValueKind: JsonValueKind.String } json => Number(json.GetString()!),
        string text when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    private static string EnumName(Type type, object value) => value switch
    {
        Enum named => named.ToString(),
        JsonElement { ValueKind: JsonValueKind.Number } json when json.TryGetInt64(out var number) => (Enum.ToObject(type, number).ToString() ?? string.Empty),
        int or long or short or byte => (Enum.ToObject(type, Convert.ToInt64(value, CultureInfo.InvariantCulture)).ToString() ?? string.Empty),
        string text when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => (Enum.ToObject(type, number).ToString() ?? string.Empty),
        _ => Raw(value),
    };

    private static string Raw(object value) => value switch
    {
        JsonElement { ValueKind: JsonValueKind.String } json => json.GetString()!,
        JsonElement json => json.GetRawText(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Whether a change of a Changed rule's field is big enough: a date moved by more than the period, a number by more than the amount, else any change.</summary>
    /// <param name="type">The field's type; values are read as it.</param>
    public static bool Exceeds(AlertRule rule, object? before, object? after, Type? type = null)
    {
        var (old, now) = (Normalize(before, type), Normalize(after, type));
        if (rule.Period is { } period && period > TimeSpan.Zero)
        {
            return old is DateTimeOffset a && now is DateTimeOffset b && (b - a).Duration() > period;
        }

        if (rule.Amount is { } amount && amount > 0)
        {
            return old is decimal a && now is decimal b && Math.Abs(b - a) > amount;
        }

        return !Equals(old, now);
    }

    private sealed class Box<T>(T value)
    {
        public T Value { get; } = value;
    }
}

/// <summary>A row as a check reads it.</summary>
internal sealed class AlertRow
{
    public Guid Id { get; set; }

    public object? Label { get; set; }

    public object? Value { get; set; }
}

/// <param name="Matches">The rows that match, at most the cap.</param>
/// <param name="Cleared">The open rows that no longer match.</param>
internal sealed record AlertCheck(IReadOnlyList<AlertMatch> Matches, bool Truncated, IReadOnlyList<Guid> Cleared, string? Problem)
{
    /// <summary>Every row that matches, when it was asked for (the preview).</summary>
    public int? Count { get; init; }

    public static AlertCheck Failed(string problem) => new([], false, [], problem);
}
