using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// A mapping: its title, the source and target set, a formula per target field (completion, check and its live value on a sample record), the fields
/// of the source to pick from, a preview on records of the source that follows each change, target fields filled from source fields of the same name,
/// and formulas the AI suggests for the empty fields where there is an AI. It saves itself and stays open with the server's message.
/// </summary>
public partial class MappingDialog
{
    private string _title = string.Empty;
    private string? _key;
    private string? _source;
    private string? _target;
    private IReadOnlyList<DataTransferSetDto> _sources = [];
    private DynamicMappingFieldsDto? _fields;
    private readonly Dictionary<string, string> _formulas = new(StringComparer.Ordinal);
    private Dictionary<string, string> _errors = [];
    private IReadOnlyList<DynamicMappedRecordDto>? _preview;
    private string? _problem;
    private bool _busy;
    private bool _ai;
    private int _sample;
    private FormulaField? _active;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDataTransferApi Transfer { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    /// <summary>The mapping to change; null adds one.</summary>
    [Parameter] public DynamicMappingDto? Mapping { get; set; }

    /// <summary>Opens the dialog; the saved mapping, or null when it was cancelled.</summary>
    public static async Task<DynamicMappingDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicMappingDto? mapping)
    {
        var title = mapping is null ? l["New mapping"] : l["Edit {0}", mapping.Title];
        var dialog = await dialogs.ShowExAsync<MappingDialog>(title, new DialogParameters { [nameof(Mapping)] = mapping }, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: DynamicMappingDto saved } ? saved : null;
    }

    private List<MappingRule> Rules => [.. (_fields?.Target ?? []).Where(f => _formulas.TryGetValue(f.Name, out var formula) && !string.IsNullOrWhiteSpace(formula))
        .Select(f => new MappingRule(f.Name, _formulas[f.Name].Trim()))];

    // what the formulas may name; a server without the field tree names the plain values
    private IReadOnlyList<FormulaFieldDto> SourceFields => _fields?.Fields ?? [.. (_fields?.Source ?? []).Select(n => new FormulaFieldDto(n, "Value"))];

    protected override async Task OnInitializedAsync()
    {
        _ = AiAsync();
        await RunAsync(async () => _sources = [.. (await Transfer.GetSetsAsync()).OrderBy(s => SetTitle(s.EntitySet, s.Title), StringComparer.CurrentCultureIgnoreCase)]);
        if (Mapping is { } mapping)
        {
            (_title, _source, _target, _key) = (mapping.Title, mapping.SourceSet, mapping.TargetSet, mapping.KeyTarget);
            foreach (var rule in mapping.Rules)
            {
                _formulas[rule.Target] = rule.Formula;
            }

            await FieldsAsync();
        }
    }

    private string SetTitle(string set, string? title) => L[title ?? EnumLabels.Humanize(set)];

    private string Label(string target) => _fields?.Target.FirstOrDefault(f => f.Name == target)?.Label ?? target;

    private string? Formula(string target) => _formulas.GetValueOrDefault(target);

    private DynamicMappedRecordDto? Sample => _preview is { Count: > 0 } preview ? preview[Math.Clamp(_sample, 0, preview.Count - 1)] : null;

    private string? Live(string target) =>
        Sample is { } record && !string.IsNullOrWhiteSpace(Formula(target)) && !record.Errors.ContainsKey(target) && record.Values.ContainsKey(target)
            ? Shown(target, record.Values[target]) is { Length: > 0 } text ? text : L["(empty)"]
            : null;

    // a field that takes a record shows the record's title, not its key
    private string? Shown(string target, object? value) =>
        RecordId(value) is { } id && _titles.TryGetValue((LookupSet(target) ?? string.Empty, id), out var title) ? title : MappingValues.Text(value, L);

    private string? LookupSet(string target) => _fields?.Target.FirstOrDefault(f => f.Name == target)?.LookupSet;

    private static Guid? RecordId(object? value) =>
        value is JsonElement { ValueKind: JsonValueKind.String } text && Guid.TryParse(text.GetString(), out var id) ? id : value as Guid?;

    private readonly Dictionary<(string Set, Guid Id), string> _titles = [];

    private async Task TitlesAsync(IReadOnlyList<DynamicMappedRecordDto> preview)
    {
        foreach (var group in preview.SelectMany(r => r.Values).Select(v => (Set: LookupSet(v.Key), Id: RecordId(v.Value)))
                     .Where(v => v.Set is not null && v.Id is not null && !_titles.ContainsKey((v.Set, v.Id.Value))).GroupBy(v => v.Set!))
        {
            try
            {
                foreach (var found in await Api.LookupAsync(group.Key, [.. group.Select(v => v.Id!.Value).Distinct()]))
                {
                    _titles[(group.Key, found.Id)] = found.Title;
                }
            }
            catch (ApiException)
            {
                // the key stays shown
            }
        }
    }

    private string? LiveError(string target) => Sample?.Errors.TryGetValue(target, out var error) == true && !_errors.ContainsKey(target) ? L[error] : null;

    // the AI button only where an AI answers
    private async Task AiAsync()
    {
        try
        {
            _ai = Services.GetService(typeof(Coworkee.Client.Blazor.Ai.IAssistantApi)) is Coworkee.Client.Blazor.Ai.IAssistantApi assistant
                && (await assistant.GetStatusAsync()) is { Available: true };
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            _ai = false;
        }

        await InvokeAsync(StateHasChanged);
    }

    private Task InsertAsync(string text) => _active?.InsertAsync(text) ?? Task.CompletedTask;

    private async Task MapByName()
    {
        var empty = (_fields?.Target ?? []).Where(f => string.IsNullOrWhiteSpace(Formula(f.Name))).Select(f => (f.Name, L[f.Label].ToString(), f.LookupSet is not null));
        var mapped = FormulaAssist.MapByName(empty, SourceFields);
        foreach (var (target, formula) in mapped)
        {
            _formulas[target] = formula;
        }

        Snackbar.Add(mapped.Count == 0 ? L["No field of the source has the name of an empty field."] : L["{0} fields filled by name.", mapped.Count], mapped.Count == 0 ? Severity.Info : Severity.Success);
        await PreviewAsync();
    }

    private void SetFormula(string target, string? formula) => _formulas[target] = formula ?? string.Empty;

    private async Task SourceChangedAsync(string? source)
    {
        _source = source;
        await FieldsAsync();
    }

    private async Task TargetChangedAsync(string? target)
    {
        _target = target;
        _formulas.Clear();
        await FieldsAsync();
    }

    private async Task FieldsAsync()
    {
        (_fields, _preview, _errors, _sample, _active) = (null, null, [], 0, null);
        if (_source is not null && _target is not null)
        {
            await RunAsync(async () => _fields = await Api.GetMappingFieldsAsync(_source, _target));
            await PreviewAsync();
        }
    }

    // the rules as they are on the first records; a rule that fails on them all shows its reason at its field
    private async Task PreviewAsync()
    {
        if (_source is null || Rules is not { Count: > 0 } rules)
        {
            (_preview, _errors) = (null, []);
            return;
        }

        await RunAsync(async () =>
        {
            _preview = await Api.PreviewMappingAsync(new DynamicMappingPreviewRequest(_source, rules));
            await TitlesAsync(_preview);
            _errors = rules.Select(r => r.Target)
                .Where(t => _preview.Count > 0 && _preview.All(p => p.Errors.ContainsKey(t)))
                .ToDictionary(t => t, t => L[_preview[0].Errors[t]].ToString());
        });
        StateHasChanged();
    }

    private async Task SuggestAsync()
    {
        _busy = true;
        await RunAsync(async () =>
        {
            foreach (var rule in await Api.SuggestMappingAsync(new DynamicMappingSuggestRequest(_source!, _target!, Rules)))
            {
                _formulas[rule.Target] = rule.Formula;
            }
        });
        _busy = false;
        await PreviewAsync();
    }

    private async Task SaveAsync()
    {
        _busy = true;
        var rules = Rules;
        var request = new DynamicMappingRequest(_title.Trim(), _source!, _target!, rules, rules.Any(r => r.Target == _key) ? _key : null);
        await RunAsync(async () => Dialog.Close(DialogResult.Ok(Mapping is null
            ? await Api.CreateMappingAsync(request)
            : await Api.UpdateMappingAsync(Mapping.Id, request, Mapping.ConcurrencyToken))));
        _busy = false;
    }

    private async Task RunAsync(Func<Task> action)
    {
        _problem = null;
        try
        {
            await action();
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.DescribeList(exception, L);
        }
    }
}
