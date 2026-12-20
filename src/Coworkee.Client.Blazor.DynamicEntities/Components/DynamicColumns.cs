using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>The columns of a set's list: the properties of the current version that show in lists, in the order of the schema.</summary>
public static class DynamicColumns
{
    private static readonly MethodInfo TitleCell = typeof(DynamicColumns).GetMethod(nameof(Title), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly MethodInfo TextCell = typeof(DynamicColumns).GetMethod(nameof(Cell), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// One <c>PropertyColumn</c> per listed property, its title in the user's language (English as fallback). A reference to a schema among
    /// <paramref name="schemas"/> (keys) shows the display of its record (ask for it with <see cref="Expand"/>), any other reference the title the
    /// lookup has for its key (<see cref="ReferenceTitle"/>); a switch shows yes or no, a choice its
    /// title, money two decimals and its currency, a date with time the time of the browser.
    /// </summary>
    public static RenderFragment Build(Type rowType, DynamicSchemaDescriptionDto schema, CoworkeeLocalizer l, IReadOnlyCollection<string>? schemas = null) => builder =>
    {
        foreach (var (property, path) in Listed(rowType, schema, schemas ?? []))
        {
            var row = Expression.Parameter(rowType, "r");
            var value = path.Aggregate((Expression)row, Expression.Property);
            builder.OpenComponent(0, typeof(PropertyColumn<,>).MakeGenericType(rowType, value.Type));
            builder.SetKey(property.Id);
            builder.AddComponentParameter(1, "Property", Expression.Lambda(value, row));
            builder.AddComponentParameter(2, "Title", DynamicTexts.Title(property, l));
            if (property.Type is DynamicPropertyType.Number)
            {
                // the column has DynamicClrTypes.Scale decimals: 12.50000000 shows as 12.5
                builder.AddComponentParameter(3, "Format", "0.########");
            }

            if (property.Type == DynamicPropertyType.Reference && path.Count == 1)
            {
                // the key alone: the text of its record comes from the title lookup
                builder.AddComponentParameter(4, "CellTemplate", TitleCell.MakeGenericMethod(rowType).Invoke(null, [path[0], property.Reference!.Target]));
            }
            else if (Text(schema, property, l, rowType.GetProperty(path[0].Name + DynamicNames.CurrencySuffix)) is { } text)
            {
                builder.AddComponentParameter(4, "CellTemplate", TextCell.MakeGenericMethod(rowType).Invoke(null, [path[0], text]));
            }

            builder.CloseComponent();
        }
    };

    /// <summary>The <c>$expand</c> the columns of <see cref="Build"/> need: the navigations of the listed references to <paramref name="schemas"/>; null without any.</summary>
    public static string? Expand(Type rowType, DynamicSchemaDescriptionDto schema, IReadOnlyCollection<string> schemas) =>
        string.Join(',', Listed(rowType, schema, schemas).Where(c => c.Path.Count == 2).Select(c => c.Path[0].Name)) is { Length: > 0 } expand ? expand : null;

    private static IEnumerable<(DynamicPropertyDefinition Property, IReadOnlyList<PropertyInfo> Path)> Listed(Type rowType, DynamicSchemaDescriptionDto schema, IReadOnlyCollection<string> schemas)
    {
        var version = schema.Versions.First(v => v.Number == schema.CurrentVersion);
        foreach (var property in version.Definition.Properties.Where(p => p.ShowInList).OrderBy(p => p.Order))
        {
            // files have no value in the record; "belongs to" is the list's own filter under its owner
            if (!version.Members.TryGetValue(property.Id, out var name) || property.Reference is { BelongsTo: true } || rowType.GetProperty(name) is not { } member)
            {
                continue;
            }

            if (property.Type != DynamicPropertyType.Reference)
            {
                yield return (property, [member]);
            }
            else if (schemas.Contains(property.Reference?.Target ?? string.Empty) && DynamicRowTypes.Navigation(name) is { } navigation && rowType.GetProperty(navigation) is { } target)
            {
                yield return (property, [target, typeof(DynamicRowTitle).GetProperty(nameof(DynamicRowTitle.Display))!]);
            }

            else if (property.Reference is not null)
            {
                // an entity set of the app's code (or a schema the user may not see): only the key is in the row
                yield return (property, [member]);
            }
        }
    }

    // what a cell shows instead of the stored value (of the row, for what a second member completes)
    private static Func<object?, object, string?>? Text(DynamicSchemaDescriptionDto schema, DynamicPropertyDefinition property, CoworkeeLocalizer l, PropertyInfo? currency) => property.Type switch
    {
        // the record stores the value's key: its title shows
        DynamicPropertyType.ValueList when DynamicTexts.List(schema, property) is var list => (value, _) => DynamicTexts.Value(list, value as Guid?, l),
        // what a formula reads of the series: the aggregate of its months
        DynamicPropertyType.TimeSeries => (value, _) => Series(value as string, property.TimeSeries?.Aggregate ?? DynamicSeriesAggregate.Sum),
        DynamicPropertyType.Boolean => (value, _) => value is bool flag ? l[flag ? "Yes" : "No"] : null,
        DynamicPropertyType.Choice when property.Choices is { Count: > 0 } choices =>
            (value, _) => choices.FirstOrDefault(c => c.Value == value as string) is { } choice ? DynamicTexts.Of(choice.Titles, l, choice.Value) : value as string,
        // the moment in the time of the browser, as the edit dialog shows it: the server stores and answers UTC
        DynamicPropertyType.DateTime => (value, _) => value is DateTimeOffset moment ? moment.LocalDateTime.ToString("g", CultureInfo.CurrentCulture) : null,
        // the amount with its currency: 12.50 EUR
        DynamicPropertyType.Money => (value, row) =>
            value is decimal amount ? $"{amount.ToString("N2", CultureInfo.CurrentCulture)} {currency?.GetValue(row)}".TrimEnd() : null,
        _ => null,
    };

    /// <summary>The aggregate of a time series as text, without the zeros of a scale; null without months or for what is no series.</summary>
    public static string? Series(string? json, DynamicSeriesAggregate aggregate)
    {
        try
        {
            var months = DynamicSeriesValues.Parse(json);
            return months.Count > 0 && DynamicSeriesValues.Aggregate(months, aggregate) is { } total ? (total / 1.0000000000000000000000000000m).ToString(CultureInfo.CurrentCulture) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static RenderFragment<CellContext<TRow>> Title<TRow>(PropertyInfo member, string target) => context => builder =>
    {
        builder.OpenComponent<ReferenceTitle>(0);
        builder.AddComponentParameter(1, nameof(ReferenceTitle.Target), target);
        builder.AddComponentParameter(2, nameof(ReferenceTitle.Id), context.Item is { } row ? member.GetValue(row) as Guid? : null);
        builder.CloseComponent();
    };

    private static RenderFragment<CellContext<TRow>> Cell<TRow>(PropertyInfo member, Func<object?, object, string?> text) =>
        context => builder => builder.AddContent(0, context.Item is { } row ? text(member.GetValue(row), row) : null);
}
