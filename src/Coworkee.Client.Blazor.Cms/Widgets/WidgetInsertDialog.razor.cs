using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>Picks a web component and its attributes (<see cref="WidgetPropertyEditor"/>) and returns its plain tag (<see cref="WidgetSnippet.Tag"/>).</summary>
public partial class WidgetInsertDialog
{
    private WidgetDto? _widget;
    private IReadOnlyDictionary<string, object?> _values = new Dictionary<string, object?>();

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The web components of the manifest.</summary>
    [Parameter] public IReadOnlyList<WidgetDto> Widgets { get; set; } = [];

    private string Tag => _widget is null ? string.Empty : WidgetSnippet.Tag(_widget, _values);

    protected override void OnInitialized()
    {
        if (Widgets.Count == 1)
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

    /// <summary>Shows the picker; returns the tag to insert, or null when cancelled.</summary>
    public static async Task<string?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, IReadOnlyList<WidgetDto> widgets)
    {
        var options = EditDialogExtensions.RightSheet();
        options.MaxWidth = MaxWidth.Small;
        var reference = await dialogs.ShowExAsync<WidgetInsertDialog>(l["Insert web component"], new DialogParameters<WidgetInsertDialog> { { d => d.Widgets, widgets } }, options);
        return await reference.Result is { Canceled: false, Data: string { Length: > 0 } tag } ? tag : null;
    }
}
