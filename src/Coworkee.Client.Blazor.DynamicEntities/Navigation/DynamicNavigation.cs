using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Navigation;

/// <summary>
/// One entry per schema the user may view, under "Data"; a schema whose records belong to another has none (they show under their owner). The menu
/// asks again when <see cref="DynamicNavigationTargets"/> tells that the schemas changed.
/// </summary>
internal sealed class DynamicNavigation(DynamicSchemaStore store, CoworkeeLocalizer l) : INavigationContributor
{
    public const string Group = "Data";

    public IEnumerable<CoworkeeNavItem> Items
    {
        get
        {
            // the first question starts the load; its answer raises Changed, and the menu asks again
            _ = store.StartAsync();
            // by title, as the user reads them: the server answers them in no order that means anything
            return [.. store.Loaded.Where(s => !Owned(s)).Select(schema => (Schema: schema, Title: DynamicTexts.Title(schema, l))).OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select((x, index) => new CoworkeeNavItem(x.Title, DynamicNavigationTargets.Path(x.Schema.EntitySet), Icon(x.Schema), x.Schema.Permissions.View, Group: Group, Order: index))];
        }
    }

    internal static string Icon(DynamicSchemaDescriptionDto schema) => schema.Icon is { Length: > 0 } icon ? icon : MudBlazor.Icons.Material.Outlined.TableRows;

    /// <summary>Whether the records of the schema belong to records of another one.</summary>
    internal static bool Owned(DynamicSchemaDescriptionDto schema) =>
        schema.Versions.FirstOrDefault(v => v.Number == schema.CurrentVersion)?.Definition.Properties.Any(p => p.Reference is { BelongsTo: true }) == true;
}
