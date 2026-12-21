using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.ExternalApis;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

/// <summary>A binding: an operation offered on the records of a set, with a formula per parameter and body field.</summary>
public partial class BindingDialog
{
    private string _title = "";
    private string? _set;
    private Guid _operationId;
    private List<string> _targets = [];
    private readonly Dictionary<string, string> _formulas = new(StringComparer.Ordinal);
    private IReadOnlyList<DataTransferSetDto> _sets = [];
    private string? _extra;
    private string? _problem;
    private bool _busy;
    private IReadOnlyList<FormulaFieldDto> _fields = [];

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private IDataTransferApi Transfer { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public ExternalApiBindingDto? Binding { get; set; }

    [Parameter] public IReadOnlyList<ExternalApiOperationDto> Operations { get; set; } = [];

    private ExternalApiOperationDto? Operation => Operations.FirstOrDefault(o => o.Id == _operationId);

    public static async Task<ExternalApiBindingDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, ExternalApiBindingDto? binding, IReadOnlyList<ExternalApiOperationDto> operations)
    {
        var title = binding is null ? l["New binding"] : l["Edit {0}", binding.Title];
        var dialog = await dialogs.ShowExAsync<BindingDialog>(title, new DialogParameters { [nameof(Binding)] = binding, [nameof(Operations)] = operations },
            await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: ExternalApiBindingDto saved } ? saved : null;
    }

    protected override async Task OnInitializedAsync()
    {
        if (Binding is { } b)
        {
            (_title, _set, _operationId) = (b.Title, b.EntitySet, b.OperationId);
            foreach (var rule in b.Rules)
            {
                _formulas[rule.Target] = rule.Formula;
            }
        }
        else
        {
            _operationId = Operations.FirstOrDefault()?.Id ?? Guid.Empty;
        }

        Targets();
        try
        {
            _sets = [.. (await Transfer.GetSetsAsync()).OrderBy(s => L[s.Title ?? s.EntitySet], StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (ApiException exception)
        {
            _problem = L[exception.Message];
        }

        await FieldsAsync();
    }

    private async Task SetChangedAsync(string? set)
    {
        _set = set;
        await FieldsAsync();
    }

    // what the formulas may name on the set's records; without them the formulas are still written, only not completed
    private async Task FieldsAsync()
    {
        // the set changed again while the answer was on its way: only the answer for the set chosen last counts
        var asked = ++_fieldsAsked;
        IReadOnlyList<FormulaFieldDto> fields;
        try
        {
            fields = _set is null ? [] : await Transfer.GetFormulaFieldsAsync(_set) ?? [];
        }
        catch (ApiException)
        {
            fields = [];
        }

        if (asked == _fieldsAsked)
        {
            _fields = fields;
        }
    }

    private int _fieldsAsked;

    private void OperationChanged(Guid id)
    {
        _operationId = id;
        Targets();
    }

    // the operation's parameters and body fields, and what the rules name besides
    private void Targets() =>
        _targets = [.. (Operation?.Parameters.Select(p => p.Name) ?? [])
            .Concat(Operation is { BodyMode: not ExternalApiBodyMode.None } o ? o.BodyFields.Select(f => $"body.{f}") : [])
            .Concat(_formulas.Keys).Distinct(StringComparer.Ordinal)];

    private bool Required(string target) => Operation?.Parameters.FirstOrDefault(p => p.Name == target) is { Value: null } p && (p.Required || p.In == ExternalApiParameterLocation.Path);

    private void AddTarget()
    {
        var target = _extra!.Trim();
        target = target.StartsWith("body.", StringComparison.Ordinal) ? target : $"body.{target}";
        _formulas.TryAdd(target, "");
        _extra = null;
        Targets();
    }

    private async Task SaveAsync()
    {
        _busy = true;
        _problem = null;
        try
        {
            var rules = _targets.Where(t => !string.IsNullOrWhiteSpace(_formulas.GetValueOrDefault(t))).Select(t => new MappingRule(t, _formulas[t].Trim())).ToList();
            Dialog.Close(DialogResult.Ok(await Api.SaveBindingAsync(Binding?.Id, new ExternalApiBindingRequest(_operationId, _set!, _title.Trim(), rules))));
        }
        catch (ApiException exception)
        {
            _problem = L[exception.Message];
        }

        _busy = false;
    }
}
