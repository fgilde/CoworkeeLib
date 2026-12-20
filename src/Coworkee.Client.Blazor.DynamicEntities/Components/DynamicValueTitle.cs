using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// A value of a value list as text: its title in the user's language among the lists of the loaded schemas, else <see cref="Label"/>. The facet display
/// <c>dynamic-value</c> renders with it.
/// </summary>
public sealed class DynamicValueTitle : ComponentBase, IDisposable
{
    [Inject] private DynamicSchemaStore Store { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The key of the value, as text.</summary>
    [Parameter] public string? Value { get; set; }

    [Parameter] public string? Label { get; set; }

    protected override void OnInitialized()
    {
        Store.Changed += Refresh;
        _ = Store.StartAsync();
    }

    public void Dispose() => Store.Changed -= Refresh;

    protected override void BuildRenderTree(RenderTreeBuilder builder) =>
        builder.AddContent(0, Guid.TryParse(Value ?? Label, out var id)
            && Store.Loaded.SelectMany(s => s.ValueLists).SelectMany(l => l.Values).FirstOrDefault(v => v.Id == id) is { } value
                ? DynamicTexts.Of(value.Titles, L, value.Label)
                : Label);

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
