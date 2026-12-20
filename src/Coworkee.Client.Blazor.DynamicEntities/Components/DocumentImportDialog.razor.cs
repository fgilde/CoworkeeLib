using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// The import of records from documents: upload, the extracted values per document (live, correctable in the extraction panel), a check that
/// matches list values and finds existing records, the unmatched texts (pick a value, or add an alias or a value with Schemas.Manage), then the save.
/// </summary>
public partial class DocumentImportDialog
{
    /// <summary>The largest document sent; the server refuses larger ones.</summary>
    private const long MaxSize = 20 * 1024 * 1024;

    private readonly List<DynamicImportDocumentDto> _documents = [];
    private readonly Dictionary<(string Property, string Text), Guid> _choices = [];
    private List<DynamicPropertyDefinition> _extracted = [];
    private List<DynamicPropertyDefinition> _files = [];
    private IReadOnlyCollection<string> _keys = [];
    private DynamicDuplicateStrategy _strategy = DynamicDuplicateStrategy.Skip;
    private string? _filesProperty;
    private DynamicImportCheckDto? _check;
    private DynamicImportResultDto? _result;
    private string? _problem;
    private bool _busy;
    private bool _manage;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public DynamicSchemaDescriptionDto Schema { get; set; } = null!;

    /// <summary>The record the imported ones belong to.</summary>
    [Parameter] public Guid? OwnerId { get; set; }

    /// <summary>Opens the dialog; true once records were saved.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicSchemaDescriptionDto schema, Guid? ownerId)
    {
        var parameters = new DialogParameters { [nameof(Schema)] = schema, [nameof(OwnerId)] = ownerId };
        var dialog = await dialogs.ShowExAsync<DocumentImportDialog>(l["Import from documents"], parameters, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: true };
    }

    /// <summary>Whether the schema's current version has a property the import reads from documents.</summary>
    public static bool Offered(DynamicSchemaDescriptionDto schema) => Current(schema).Any(p => p.Ai is { FromDocuments: true } && p.Formula is null);

    protected override async Task OnInitializedAsync()
    {
        var properties = Current(Schema);
        _extracted = [.. properties.Where(p => p.Ai is { FromDocuments: true } && p.Formula is null)];
        // only the Files properties whose files the user may change (the server refuses the others)
        _files = [];
        foreach (var files in properties.Where(p => p.Type == DynamicPropertyType.Files))
        {
            if (files.WritePermission is null || await Permissions.HasAsync(files.WritePermission))
            {
                _files.Add(files);
            }
        }

        _filesProperty = _files.FirstOrDefault()?.Name;
        _keys = [.. _extracted.Where(p => p.Unique).Select(p => p.Name)];
        _manage = await Permissions.HasAsync(DynamicEntitiesPermissions.Schemas.Manage);
        await RunAsync(async () => _documents.AddRange((await Api.GetImportDocumentsAsync(Schema.Key)).Where(d => d.OwnerId == OwnerId)));
    }

    private static IReadOnlyList<DynamicPropertyDefinition> Current(DynamicSchemaDescriptionDto schema) =>
        schema.Versions.FirstOrDefault(v => v.Number == schema.CurrentVersion)?.Definition.Properties ?? [];

    private Task UploadAsync(IReadOnlyList<IBrowserFile>? files) => RunAsync(async () =>
    {
        foreach (var file in files ?? [])
        {
            await using var content = file.OpenReadStream(MaxSize);
            _documents.Add(await Api.UploadImportDocumentAsync(Schema.Key, file.Name, file.ContentType, content, OwnerId));
            _check = null;
        }
    });

    private Task DiscardAsync(DynamicImportDocumentDto document) => RunAsync(async () =>
    {
        await Api.DiscardImportDocumentAsync(Schema.Key, document.Id);
        _documents.Remove(document);
        _check = null;
    });

    // an extraction finished or was corrected: what the check said is old
    private Task ChangedAsync()
    {
        _check = null;
        return InvokeAsync(StateHasChanged);
    }

    private void KeysChanged(IEnumerable<string> keys)
    {
        _keys = [.. keys];
        _check = null;
    }

    private Task CheckAsync() => RunAsync(async () => _check = await Api.CheckImportAsync(Schema.Key, new DynamicImportCheckRequest(Ids(), [.. _keys], Choices())));

    private Task SaveAsync() => RunAsync(async () =>
    {
        _result = await Api.SaveImportAsync(Schema.Key, new DynamicImportSaveRequest(Ids(), _strategy, [.. _keys], Choices(), _filesProperty));
        _documents.RemoveAll(d => _result.Failed.All(f => f.DocumentId != d.Id));
    });

    private Guid? Choice(DynamicUnmatchedValueDto unmatched) => _choices.TryGetValue((unmatched.Property, unmatched.Text), out var id) ? id : null;

    private void Choose(DynamicUnmatchedValueDto unmatched, Guid? value)
    {
        if (value is { } id)
        {
            _choices[(unmatched.Property, unmatched.Text)] = id;
        }
        else
        {
            _choices.Remove((unmatched.Property, unmatched.Text));
        }
    }

    // the text becomes an alias of the value picked for it: the next imports match it by themselves
    private Task AddAliasAsync(DynamicUnmatchedValueDto unmatched) => RunAsync(async () =>
    {
        if (Choice(unmatched) is not { } id || (await Api.GetListValuesAsync(unmatched.ValueList)).FirstOrDefault(v => v.Id == id) is not { } value)
        {
            return;
        }

        await Api.UpdateListValueAsync(unmatched.ValueList, id,
            new ListValueRequest(value.Label, value.Titles, [.. value.Aliases, unmatched.Text], value.ValidFrom, value.ValidTo, value.Order, value.Attributes), value.ConcurrencyToken);
        _check = await Api.CheckImportAsync(Schema.Key, new DynamicImportCheckRequest(Ids(), [.. _keys], Choices()));
    });

    private Task AddValueAsync(DynamicUnmatchedValueDto unmatched) => RunAsync(async () =>
    {
        var value = await Api.CreateListValueAsync(unmatched.ValueList, new ListValueRequest(unmatched.Text));
        _choices[(unmatched.Property, unmatched.Text)] = value.Id;
        _check = await Api.CheckImportAsync(Schema.Key, new DynamicImportCheckRequest(Ids(), [.. _keys], Choices()));
    });

    private IReadOnlyList<DynamicListValueDescriptionDto> ListValues(string list) =>
        Schema.ValueLists.FirstOrDefault(l => string.Equals(l.Key, list, StringComparison.OrdinalIgnoreCase))?.Values ?? [];

    private string PropertyTitle(string name) => _extracted.FirstOrDefault(p => p.Name == name) is { } property ? DynamicTexts.Title(property, L) : name;

    // the panel names the fields like the edit dialog (the user's language, else English, else the name); the server's labels are written for the AI
    private string? FieldLabel(ExtractionField field) =>
        field.Name == "records" ? L["Records"]
        : _extracted.FirstOrDefault(p => p.Name == field.Name) is { } property ? DynamicTexts.Title(property, L)
        : _extracted.FirstOrDefault(p => p.Type == DynamicPropertyType.Money && p.Name + "Currency" == field.Name) is { } money ? $"{DynamicTexts.Title(money, L)} ({L["Currency"]})"
        : null;

    private string FileName(Guid document) => _documents.FirstOrDefault(d => d.Id == document)?.FileName ?? string.Empty;

    private List<Guid> Ids() => [.. _documents.Select(d => d.Id)];

    private List<DynamicImportChoice> Choices() => [.. _choices.Select(c => new DynamicImportChoice(c.Key.Property, c.Key.Text, c.Value))];

    internal static string StrategyText(DynamicDuplicateStrategy strategy) => strategy switch
    {
        DynamicDuplicateStrategy.FillEmpty => "Fill empty values",
        DynamicDuplicateStrategy.KeepManual => "Keep values changed by hand",
        DynamicDuplicateStrategy.Overwrite => "Overwrite",
        _ => "Leave unchanged",
    };

    private async Task RunAsync(Func<Task> action)
    {
        (_busy, _problem) = (true, null);
        try
        {
            await action();
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.Describe(exception, L);
        }
        catch (IOException exception)
        {
            _problem = L["The file could not be read: {0}", exception.Message];
        }
        finally
        {
            _busy = false;
        }
    }
}
