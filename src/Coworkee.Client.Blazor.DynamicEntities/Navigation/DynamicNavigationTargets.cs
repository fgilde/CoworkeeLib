using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;

namespace Coworkee.Client.Blazor.DynamicEntities.Navigation;

/// <summary>
/// The lists of the dynamic sets as navigation and header entries (<c>dynamic-set:&lt;EntitySet&gt;</c>). <see cref="Changed"/> follows the schema
/// store, so a schema published a moment ago appears in the menu without a reload of the page.
/// </summary>
public sealed class DynamicNavigationTargets : INavigationTargetProvider, IDisposable
{
    private readonly DynamicSchemaStore _store;
    private readonly CoworkeeLocalizer _l;

    public DynamicNavigationTargets(DynamicSchemaStore store, CoworkeeLocalizer l)
    {
        (_store, _l) = (store, l);
        _store.Changed += Tell;
    }

    public string Kind => "dynamic-set";

    public string Label => "Records";

    public string Icon => MudBlazor.Icons.Material.Outlined.TableRows;

    public event Action? Changed;

    /// <summary>The address of a set's list.</summary>
    public static string Path(string entitySet) => "/data/" + Uri.EscapeDataString(entitySet);

    public async Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default) =>
        [.. (await _store.AllAsync()).Select(s => new NavigationTarget(s.EntitySet, DynamicTexts.Title(s, _l), null))];

    public async Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default)
    {
        var wanted = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (await _store.AllAsync()).Select(s => s.EntitySet).Where(wanted.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public string Href(string id) => Path(id);

    public void Dispose() => _store.Changed -= Tell;

    private void Tell() => Changed?.Invoke();
}
