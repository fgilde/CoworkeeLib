using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>Chooses the record a reference leads to, by the display of the records of its target schema; the value is the record's key.</summary>
public partial class ReferencePicker
{
    private string? _set;
    private ReferenceTitleDto? _chosen;

    [Inject] private DynamicSchemaStore Store { get; set; } = null!;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private ReferenceTitles Titles { get; set; } = null!;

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
    protected override async Task OnParametersSetAsync()
    {
        _set = (await Store.AllAsync()).FirstOrDefault(s => s.Key == Target)?.EntitySet;
        if (_set is null && _chosen?.Id != Value)
        {
            // a key whose record the user may not see shows as the key
            _chosen = Value is { } id ? new(id, await Titles.OfAsync(Target, id) ?? id.ToString()) : null;
        }
    }

    private async Task<IEnumerable<ReferenceTitleDto>> SearchAsync(string? text, CancellationToken cancellationToken) =>
        await Api.LookupAsync(Target, null, text, null, cancellationToken);

    private Task ChooseAsync(ReferenceTitleDto? chosen)
    {
        _chosen = chosen;
        return ValueChanged.InvokeAsync(chosen?.Id);
    }
}
