using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>The edit form of a record: the properties of the record's version under their titles, in their groups and their order.</summary>
public static class DynamicEditMeta
{
    /// <summary>The grouping style of a schema as the object editor names it.</summary>
    public static GroupingStyle Grouping(DynamicGroupingStyle style) => style switch
    {
        DynamicGroupingStyle.Tabs => GroupingStyle.Tabs,
        DynamicGroupingStyle.Dock => GroupingStyle.DockPanel,
        _ => GroupingStyle.Flat,
    };

    /// <summary>
    /// Shows the properties of <paramref name="version"/> that show in dialogs, each with a <see cref="DynamicField"/>; every other member of the row
    /// is left out. A property with a formula and those of <paramref name="readOnly"/> (ids: the user lacks the write permission) cannot be changed;
    /// what a record belongs to is chosen (<paramref name="chooseOwner"/> true: a new record without an owner), shown (false: a stored record never
    /// changes its owner) or left out (null: a new record under its owner). With <paramref name="compute"/> the computed properties and time series follow
    /// the values typed so far.
    /// </summary>
    public static void Configure(
        ObjectEditMeta<object> meta, DynamicSet set, int version, CoworkeeLocalizer l, DynamicEditErrors errors, IReadOnlySet<Guid> readOnly, bool? chooseOwner,
        DynamicCompute? compute = null)
    {
        var description = set.Version(version);
        var groups = description.Definition.Groups.ToDictionary(g => g.Name, StringComparer.Ordinal);
        var shown = new HashSet<string>(StringComparer.Ordinal);
        var order = 0;
        // the groups in their order, what has none first; inside a group the properties in theirs
        foreach (var property in description.Definition.Properties.Where(p => p.ShowInDialog)
                     .OrderBy(p => p.Group is { } g && groups.TryGetValue(g, out var group) ? group.Order : int.MinValue).ThenBy(p => p.Order))
        {
            // files have no value in the record
            if (!description.Members.TryGetValue(property.Id, out var member))
            {
                continue;
            }

            var owner = property.Reference is { BelongsTo: true };
            if (owner && chooseOwner is null)
            {
                continue;
            }

            var title = DynamicTexts.Title(property, l);
            var locked = property.Formula is { Length: > 0 } || readOnly.Contains(property.Id) || (owner && chooseOwner == false);
            var names = property.Type == DynamicPropertyType.Money
                ? [(member, property.Name, title), (member + DynamicNames.CurrencySuffix, property.Name + DynamicNames.CurrencySuffix, $"{title} ({l["Currency"]})")]
                : new[] { (Member: member, Name: property.Name, Label: title) };
            foreach (var (name, value, label) in names)
            {
                if (meta.Property(name) is not { } edit)
                {
                    continue;
                }

                // read-only goes through the meta: the editor sets ReadOnly of what it renders itself
                edit.WithLabel(label).WithOrder(order++).AsReadOnly(locked);
                if (property.Group is { } key && groups.TryGetValue(key, out var group))
                {
                    edit.WithGroup(DynamicTexts.Of(group.Titles, l, group.Name));
                }

                Render(edit, field =>
                {
#pragma warning disable BL0005 // MudEx configures the rendered editors through these instances
                    (field.Property, field.Name, field.Label, field.Errors, field.Compute) = (property, value, label, errors, compute);
                    field.ValueList = DynamicTexts.List(set.Schema, property);
#pragma warning restore BL0005
                });
                shown.Add(name);
            }
        }

        foreach (var other in meta.AllProperties.Where(p => !shown.Contains(p.PropertyName)))
        {
            other.Ignore();
        }
    }

    // the editor takes and gives the value as the member has it
    private static void Render(ObjectEditPropertyMeta edit, Action<DynamicField> configure)
    {
        var type = edit.PropertyInfo.PropertyType;
        if (type == typeof(string))
        {
            Render<string?>(edit, configure);
        }
        else if (type == typeof(decimal?))
        {
            Render<decimal?>(edit, configure);
        }
        else if (type == typeof(long?))
        {
            Render<long?>(edit, configure);
        }
        else if (type == typeof(DateOnly?))
        {
            Render<DateOnly?>(edit, configure);
        }
        else if (type == typeof(DateTimeOffset?))
        {
            Render<DateTimeOffset?>(edit, configure);
        }
        else if (type == typeof(bool?))
        {
            Render<bool?>(edit, configure);
        }
        else if (type == typeof(Guid?))
        {
            Render<Guid?>(edit, configure);
        }
    }

    private static void Render<T>(ObjectEditPropertyMeta edit, Action<DynamicField> configure) =>
        edit.RenderWith<DynamicField, T, object?>(field => field.Value, configure, value => value, value => value is null ? default! : (T)value);
}
