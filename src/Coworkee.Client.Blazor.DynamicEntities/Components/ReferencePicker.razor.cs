using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>Chooses the record a reference leads to, by the display of the records of its target schema; the value is the record's key.</summary>
public partial class ReferencePicker
{
    private string? _set;

    [Inject] private DynamicSchemaStore Store { get; set; } = null!;

    /// <summary>The key of the schema the reference leads to (<see cref="Coworkee.Contracts.DynamicEntities.DynamicReference.Target"/>).</summary>
    [Parameter, EditorRequired] public string Target { get; set; } = string.Empty;

    [Parameter] public Guid? Value { get; set; }

    [Parameter] public EventCallback<Guid?> ValueChanged { get; set; }

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public string? HelperText { get; set; }

    [Parameter] public bool Required { get; set; }

    [Parameter] public bool ReadOnly { get; set; }

    [Parameter] public string? Error { get; set; }

    // only the records of a schema the user may see can be chosen
    protected override async Task OnParametersSetAsync() => _set = (await Store.AllAsync()).FirstOrDefault(s => s.Key == Target)?.EntitySet;
}
