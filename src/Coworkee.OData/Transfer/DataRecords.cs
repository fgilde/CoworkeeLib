using System.ComponentModel;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Coworkee.Application.Groups;
using Coworkee.Contracts.Data;
using Coworkee.Core.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.Edm;

namespace Coworkee.OData.Transfer;

/// <summary>
/// Single records of a set as its export reads them, for documents from templates: the set's view permission, its row filters and the tenant apply, hidden and
/// protected properties stay out, exported computed properties follow the entity's own fields. Reads by key are access, not listing: the user's group
/// selection does not narrow them (like the OData by-key read).
/// </summary>
public sealed class DataRecords(IServiceProvider services, ODataEntityRegistry registry)
{
    private static readonly MethodInfo ReadMethod = typeof(DataRecords).GetMethod(nameof(ReadCoreAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo FieldsMethod = typeof(DataRecords).GetMethod(nameof(FieldsCoreAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo SearchMethod = typeof(DataRecords).GetMethod(nameof(SearchCoreAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>The records of <paramref name="keys"/> the user may read, in the order of the keys; unknown, invisible and malformed keys are left out.</summary>
    public async Task<Result<IReadOnlyList<DataRecord>>> ReadAsync(string entitySet, IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        if (await CheckAsync(entitySet, cancellationToken) is { } error)
        {
            return error;
        }

        var entity = registry.Find(entitySet)!;
        var typed = keys.Select(k => (Text: k, Value: Parse(k, entity.KeyType))).Where(k => k.Value is not null).ToList();
        if (typed.Count == 0)
        {
            return Array.Empty<DataRecord>();
        }

        using var _ = GroupScope.Unnarrowed();
        var records = await (Task<List<DataRecord>>)ReadMethod.MakeGenericMethod(entity.EntityType)
            .Invoke(null, [services, entity, typed.Select(k => k.Value!).Distinct().ToList(), cancellationToken])!;
        var byKey = records.ToDictionary(r => r.Key);
        return typed.Select(k => byKey.GetValueOrDefault(Text(k.Value))).OfType<DataRecord>().ToList();
    }

    /// <summary>Up to <paramref name="top"/> records the user may see matching <paramref name="text"/> (the set's search), each with its key and a short text.</summary>
    public async Task<Result<IReadOnlyList<DataRecordOption>>> SearchAsync(string entitySet, string? text, int top, CancellationToken cancellationToken)
    {
        if (await CheckAsync(entitySet, cancellationToken) is { } error)
        {
            return error;
        }

        var entity = registry.Find(entitySet)!;
        return await (Task<List<DataRecordOption>>)SearchMethod.MakeGenericMethod(entity.EntityType)
            .Invoke(null, [services, entity, text, Math.Clamp(top, 1, 50), cancellationToken])!;
    }

    /// <summary>The fields a record of the set has for the current user (name and CLR type), as <see cref="ReadAsync"/> returns them.</summary>
    public async Task<Result<IReadOnlyList<DataRecordField>>> FieldsAsync(string entitySet, CancellationToken cancellationToken)
    {
        if (await CheckAsync(entitySet, cancellationToken) is { } error)
        {
            return error;
        }

        return await (Task<List<DataRecordField>>)FieldsMethod.MakeGenericMethod(registry.Find(entitySet)!.EntityType).Invoke(null, [services, cancellationToken])!;
    }

    /// <summary>Why the user may not read records of <paramref name="entitySet"/>: an unknown set or no view permission; null when he may.</summary>
    public async Task<Error?> CheckAsync(string entitySet, CancellationToken cancellationToken) =>
        registry.Find(entitySet) is not { } entity ? Error.NotFound("data.unknown_set", $"There is no data set '{entitySet}'.")
        : !await ODataEntityAccess.IsGrantedAsync(services, entity.EntityType, cancellationToken) ? Error.Forbidden("data.forbidden", $"You may not read {entitySet}.")
        : null;

    private static async Task<List<DataRecord>> ReadCoreAsync<TEntity>(IServiceProvider services, ODataEntityRegistration entity, List<object> keys, CancellationToken cancellationToken)
        where TEntity : class
    {
        var row = Expression.Parameter(typeof(TEntity));
        var list = typeof(List<>).MakeGenericType(entity.KeyType);
        var values = Activator.CreateInstance(list)!;
        foreach (var value in keys)
        {
            list.GetMethod("Add")!.Invoke(values, [value]);
        }

        var contains = typeof(Enumerable).GetMethods().First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(entity.KeyType);
        var match = Expression.Lambda<Func<TEntity, bool>>(Expression.Call(contains, Expression.Constant(values), Expression.Property(row, entity.Key)), row);
        var scope = ODataNavigationScope.For(services, typeof(TEntity));
        var rows = await scope.ApplyAsync((await ODataEntityAccess.VisibleAsync<TEntity>(services, cancellationToken)).Where(match), cancellationToken);
        var (columns, computed) = await ColumnsAsync<TEntity>(services, cancellationToken);
        var key = typeof(TEntity).GetProperty(entity.Key)!;
        // the record's title: its display property (Name, Title, ...) when the user may read it, else its key
        var display = Import.Lookup.DisplayOf(typeof(TEntity)) is { } property && columns.Any(c => c.Property == property) ? property : null;
        var read = await DataExport.Rows(rows, computed).Take(keys.Count).ToListAsync(cancellationToken);
        var fields = Readable<TEntity>(services, columns, computed);
        return
        [
            .. read.Select(r => new DataRecord(Text(key.GetValue(r.Entity)),
            [
                .. columns.Select((c, i) => fields[i].With(c.Property.GetValue(r.Entity))),
                .. computed.Select((c, i) => fields[columns.Count + i].With(r.Computed[i])),
            ])
            {
                Title = display?.GetValue(r.Entity) is string title && !string.IsNullOrWhiteSpace(title) ? title : null,
            }),
        ];
    }

    /// <summary>The fields with their labels and number formats, without values.</summary>
    private static List<DataRecordField> Readable<TEntity>(
        IServiceProvider services, List<(string Name, PropertyInfo Property)> columns, List<Computed.ODataComputedProperty> computed)
    {
        var translate = ReadableValues.Translator(services);
        return
        [
            .. columns.Select(c => new DataRecordField(c.Name, c.Property.PropertyType, null, null)
            {
                Label = translate(ReadableValues.Label(c.Property, typeof(TEntity))), Money = ReadableValues.IsMoney(services, typeof(TEntity), c.Property), Translate = translate,
            }),
            .. computed.Select(c => new DataRecordField(c.Name, c.Type, null, null) { Label = translate(EnumLabels.Humanize(c.Name)), Translate = translate }),
        ];
    }

    private static async Task<List<DataRecordOption>> SearchCoreAsync<TEntity>(IServiceProvider services, ODataEntityRegistration entity, string? text, int top, CancellationToken cancellationToken)
        where TEntity : class
    {
        var deniedByType = await ODataEntityAccess.DeniedByTypeAsync(services, cancellationToken);
        var scope = ODataNavigationScope.For(services, typeof(TEntity));
        var rows = await scope.ApplyAsync(
            await ODataEntityAccess.SearchAsync(services, await ODataEntityAccess.VisibleAsync<TEntity>(services, cancellationToken), text, deniedByType, scope, cancellationToken),
            cancellationToken);
        var (columns, _) = await ColumnsAsync<TEntity>(services, cancellationToken);
        var key = typeof(TEntity).GetProperty(entity.Key)!;
        var texts = columns.Where(c => c.Property.PropertyType == typeof(string) && c.Property != key).Take(2).ToList();
        var found = await rows.OrderBy(Order<TEntity>(key)).Take(top).ToListAsync(cancellationToken);
        return
        [
            .. found.Select(r => new DataRecordOption(Text(key.GetValue(r)),
                string.Join(" · ", texts.Select(c => c.Property.GetValue(r) as string).Where(t => !string.IsNullOrWhiteSpace(t))) is { Length: > 0 } label ? label : Text(key.GetValue(r)))),
        ];
    }

    private static async Task<List<DataRecordField>> FieldsCoreAsync<TEntity>(IServiceProvider services, CancellationToken cancellationToken)
    {
        var (columns, computed) = await ColumnsAsync<TEntity>(services, cancellationToken);
        return Readable<TEntity>(services, columns, computed);
    }

    private static Expression<Func<TEntity, object>> Order<TEntity>(PropertyInfo key)
    {
        var row = Expression.Parameter(typeof(TEntity));
        return Expression.Lambda<Func<TEntity, object>>(Expression.Convert(Expression.Property(row, key), typeof(object)), row);
    }

    private static async Task<(List<(string Name, PropertyInfo Property)> Columns, List<Computed.ODataComputedProperty> Computed)> ColumnsAsync<TEntity>(
        IServiceProvider services, CancellationToken cancellationToken)
    {
        var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, typeof(TEntity), cancellationToken);
        return (DataExport.Columns<TEntity>(services.GetRequiredService<IEdmModel>(), denied), await DataExport.ExportedAsync<TEntity>(services, cancellationToken));
    }

    private static object? Parse(string key, Type type)
    {
        try
        {
            return TypeDescriptor.GetConverter(Nullable.GetUnderlyingType(type) ?? type).ConvertFromInvariantString(key);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or NotSupportedException or OverflowException)
        {
            return null;
        }
    }

    private static string Text(object? key) => Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty;
}

/// <summary>A record of a set: its key (as text) and its fields in the order of the export's columns.</summary>
public sealed record DataRecord(string Key, IReadOnlyList<DataRecordField> Fields)
{
    /// <summary>Its display property (Name, Title, DisplayName, Code, Key, else the first text) when the user may read it and it has a value; else null.</summary>
    public string? Title { get; init; }
}

/// <param name="Name">The field as the OData route names it.</param>
/// <param name="Value">The value as it is stored.</param>
/// <param name="Text">The value for people (<see cref="ReadableValues"/>): numbers and dates in the reader's language, times in UTC with "UTC", Yes and No.</param>
public sealed record DataRecordField(string Name, Type Type, object? Value, string? Text)
{
    /// <summary>The field's name for people in the reader's language (<see cref="ReadableValues.Label"/>); null: the name in words.</summary>
    public string? Label { get; init; }

    /// <summary>The field holds amounts (<see cref="ReadableValues.IsMoney"/>): two decimal places at least.</summary>
    public bool Money { get; init; }

    internal Func<string, string>? Translate { get; init; }

    /// <summary>This field with <paramref name="value"/> and its text in the current culture.</summary>
    public DataRecordField With(object? value) => this with { Value = value, Text = ReadableValues.Text(value, CultureInfo.CurrentCulture, Translate, Money) };
}

/// <summary>A record found by search: its key and a short text (its first text fields).</summary>
public sealed record DataRecordOption(string Key, string Text);
