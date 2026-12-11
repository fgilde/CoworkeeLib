using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>
/// Picks a web component and its attributes (<see cref="WidgetPropertyEditor"/>, sets and columns from <see cref="Sets"/>) and returns its plain tag
/// (<see cref="WidgetSnippet.Tag"/>); with <see cref="Widget"/> it edits an existing tag.
/// </summary>
public partial class WidgetInsertDialog
{
    private WidgetDto? _widget;
    private IReadOnlyDictionary<string, object?> _values = new Dictionary<string, object?>();

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The web components of the manifest.</summary>
    [Parameter] public IReadOnlyList<WidgetDto> Widgets { get; set; } = [];

    /// <summary>The OData sets the user may read with their properties (<see cref="WidgetsInfoDto.Columns"/>).</summary>
    [Parameter] public IReadOnlyDictionary<string, IReadOnlyList<string>>? Sets { get; set; }

    /// <summary>The web component of a tag being edited; null inserts a new one.</summary>
    [Parameter] public WidgetDto? Widget { get; set; }

    /// <summary>The values of the tag being edited (<see cref="WidgetPropertyEditor.FromAttributes"/>).</summary>
    [Parameter] public IReadOnlyDictionary<string, object?>? Values { get; set; }

    private string Tag => _widget is null ? string.Empty : WidgetSnippet.Tag(_widget, _values);

    protected override void OnInitialized()
    {
        if (Widget is not null)
        {
            Pick(Widget);
            _values = Values ?? _values;
        }
        else if (Widgets.Count == 1)
        {
            Pick(Widgets[0]);
        }
    }

    private void Pick(WidgetDto? widget)
    {
        _widget = widget;
        _values = widget is null ? new Dictionary<string, object?>() : WidgetPropertyEditor.FromAttributes(widget, new Dictionary<string, string?>());
    }

    private void Insert() => Dialog.Close(DialogResult.Ok(Tag));

    /// <summary>
    /// Shows the picker, for a new tag or, with <paramref name="widget"/> and its <paramref name="values"/>, for an existing one; returns the tag, or null
    /// when cancelled.
    /// </summary>
    public static async Task<string?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, IReadOnlyList<WidgetDto> widgets,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? sets = null, WidgetDto? widget = null, IReadOnlyDictionary<string, object?>? values = null)
    {
        var options = EditDialogExtensions.RightSheet();
        options.MaxWidth = MaxWidth.Small;
        var reference = await dialogs.ShowExAsync<WidgetInsertDialog>(l[widget is null ? "Insert web component" : "Edit web component"],
            new DialogParameters<WidgetInsertDialog> { { d => d.Widgets, widgets }, { d => d.Sets, sets }, { d => d.Widget, widget }, { d => d.Values, values } }, options);
        return await reference.Result is { Canceled: false, Data: string { Length: > 0 } tag } ? tag : null;
    }
}
