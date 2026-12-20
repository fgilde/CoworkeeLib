using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// A mapping: its title, the source and target set, a formula per target field, a preview on records of the source that follows each change, and
/// formulas the AI suggests for the empty fields. It saves itself and stays open with the server's message.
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

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDataTransferApi Transfer { get; set; } = null!;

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

    protected override async Task OnInitializedAsync()
    {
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
        (_fields, _preview, _errors) = (null, null, []);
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
