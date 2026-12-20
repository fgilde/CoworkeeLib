using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// What publishing the draft does, before it is done: the changes, the columns the table gets, per property with a new type how many values convert
/// (and which do not), and why it cannot be published. Publish sends the note and the conversions that were chosen.
/// </summary>
public partial class PublishDialog
{
    private PublishPreviewDto? _preview;
    private readonly HashSet<Guid> _convert = [];
    private string? _note;
    private string? _problem;
    private bool _publishing;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public string Key { get; set; } = string.Empty;

    /// <summary>The token of the schema as the page shows it: a schema changed since is not published.</summary>
    [Parameter] public uint ConcurrencyToken { get; set; }

    /// <summary>Opens the dialog; true once the draft was published.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, string key, string title, uint concurrencyToken)
    {
        var parameters = new DialogParameters { [nameof(Key)] = key, [nameof(ConcurrencyToken)] = concurrencyToken };
        var dialog = await dialogs.ShowExAsync<PublishDialog>($"{l["Publish"]}: {title}", parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false };
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _preview = await Api.PreviewPublishAsync(Key);
            // what converts is converted unless the administrator says no
            _convert.UnionWith(_preview.Conversions.Where(c => c.Convertible > 0).Select(c => c.PropertyId));
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
    }

    private static Color ChangeColor(DynamicChange change) => change.Kind switch
    {
        DynamicChangeKind.Added => Color.Success,
        DynamicChangeKind.Removed => Color.Error,
        _ => change.Cosmetic ? Color.Default : Color.Warning,
    };

    private void Toggle(Guid propertyId, bool on) => _ = on ? _convert.Add(propertyId) : _convert.Remove(propertyId);

    private async Task PublishAsync()
    {
        (_publishing, _problem) = (true, null);
        try
        {
            await Api.PublishAsync(Key, new PublishSchemaRequest(string.IsNullOrWhiteSpace(_note) ? null : _note.Trim(), [.. _convert]), ConcurrencyToken);
            Dialog.Close(DialogResult.Ok(true));
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
        finally
        {
            _publishing = false;
        }
    }
}
