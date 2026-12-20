using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>The text that stands for the record a reference names, for a cell that has only its key.</summary>
public partial class ReferenceTitle
{
    private string? _title;

    [Inject] private ReferenceTitles Titles { get; set; } = null!;

    /// <summary>What the reference names: the key of a schema, else an entity set.</summary>
    [Parameter, EditorRequired] public string Target { get; set; } = string.Empty;

    [Parameter] public Guid? Id { get; set; }

    protected override async Task OnParametersSetAsync() => _title = Id is { } id ? await Titles.OfAsync(Target, id) : null;
}
