using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// A group of a schema: a new one (name and titles), the titles of one, or (<see cref="Remove"/>) where the properties of a removed one go.
/// Answers the definition with the change; the caller saves it.
/// </summary>
public partial class GroupDialog
{
    private string _name = string.Empty;
    private IReadOnlyDictionary<string, string> _titles = new Dictionary<string, string>();
    private string _target = string.Empty;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public DynamicSchemaDefinition Definition { get; set; } = DynamicSchemaDefinition.Empty;

    /// <summary>The group to change or remove; null adds one.</summary>
    [Parameter] public DynamicGroupDefinition? Group { get; set; }

    [Parameter] public bool Remove { get; set; }

    /// <summary>Opens the dialog; the definition with the change, or null when it was cancelled.</summary>
    public static async Task<DynamicSchemaDefinition?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicSchemaDefinition definition, DynamicGroupDefinition? group, bool remove = false)
    {
        var parameters = new DialogParameters { [nameof(Definition)] = definition, [nameof(Group)] = group, [nameof(Remove)] = remove };
        var title = group is null ? l["Add group"] : remove ? l["Remove {0}", DynamicTexts.Of(group.Titles, l, group.Name)] : l["Edit {0}", DynamicTexts.Of(group.Titles, l, group.Name)];
        var dialog = await dialogs.ShowExAsync<GroupDialog>(title, parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false, Data: DynamicSchemaDefinition changed } ? changed : null;
    }

    protected override void OnInitialized() => _titles = Group?.Titles ?? _titles;

    private List<DynamicGroupDefinition> Others => [.. Definition.Groups.Where(g => g.Name != Group?.Name).OrderBy(g => g.Order)];

    private string? NameError => Definition.Groups.Any(g => string.Equals(g.Name, _name.Trim(), StringComparison.OrdinalIgnoreCase)) ? L["Another group has this name."] : null;

    private void Apply() => Dialog.Close(DialogResult.Ok(
        Group is null ? Definition with { Groups = [.. Definition.Groups, new(_name.Trim(), _titles, Definition.Groups.Select(g => g.Order + 1).DefaultIfEmpty().Max())] }
        : Remove ? GroupBoard.RemoveGroup(Definition, Group.Name, _target.Length == 0 ? null : _target)
        : Definition with { Groups = [.. Definition.Groups.Select(g => g.Name == Group.Name ? g with { Titles = _titles } : g)] }));
}
