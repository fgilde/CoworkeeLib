using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Pages;

/// <summary>
/// The records of a dynamic set at <c>/data/{Set}</c>. Who may see them is the schema's own permission, which no policy attribute can name: the
/// server describes only the schemas the user may view, and without the schema the page shows the library's "not allowed" state and asks for no row.
/// </summary>
public partial class DynamicList
{
    private DynamicSet? _set;
    private bool _loaded;

    [Inject] private DynamicEntitiesClient Client { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The entity set (or the key of the schema) from the address.</summary>
    [Parameter] public string Set { get; set; } = string.Empty;

    protected override void OnInitialized() => Client.Store.Changed += Follow;

    protected override async Task OnParametersSetAsync() => (_set, _loaded) = (await Client.SetAsync(Set), true);

    public void Dispose() => Client.Store.Changed -= Follow;

    // published, archived, or the user's permissions changed: the page appears, changes its title or goes
    private void Follow() => _ = InvokeAsync(async () =>
    {
        _set = await Client.SetAsync(Set);
        StateHasChanged();
    });
}
