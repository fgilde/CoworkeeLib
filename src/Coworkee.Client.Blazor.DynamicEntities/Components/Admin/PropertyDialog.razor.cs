using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// A property of a schema's draft. The dialog saves through <see cref="Save"/> (the page saves the draft with the property in it) and stays open
/// with the server's message at the input it is about. The name of a published property is fixed; a new type of one adds a column at the next
/// publish.
/// </summary>
public partial class PropertyDialog
{
    private IReadOnlyList<DynamicFormulaSchema> _others = [];
    private const string Reference = nameof(DynamicPropertyDefinition.Reference);
    private const string Permission = nameof(DynamicPropertyDefinition.ReadPermission);
    private const string Formula = nameof(DynamicPropertyDefinition.Formula);

    // the input a refused draft is about, by the code of the rule
    private static readonly Dictionary<string, string> Fields = new(StringComparer.Ordinal)
    {
        [DynamicNames.Invalid] = nameof(DynamicPropertyDefinition.Name), [DynamicNames.IsReserved] = nameof(DynamicPropertyDefinition.Name),
        [DynamicNames.IsKeyword] = nameof(DynamicPropertyDefinition.Name), ["dynamic.name_taken"] = nameof(DynamicPropertyDefinition.Name),
        ["dynamic.default_invalid"] = nameof(DynamicPropertyDefinition.Default), ["dynamic.pattern_invalid"] = nameof(DynamicPropertyDefinition.Pattern),
        ["dynamic.range_invalid"] = nameof(DynamicPropertyDefinition.Min), ["dynamic.length_invalid"] = nameof(DynamicPropertyDefinition.MaxLength),
        ["dynamic.choices_invalid"] = nameof(DynamicPropertyDefinition.Choices), ["dynamic.index_invalid"] = nameof(DynamicPropertyDefinition.Unique),
        ["dynamic.reference_target"] = Reference, ["dynamic.belongs_to"] = Reference, ["dynamic.owner_missing"] = Reference, ["dynamic.permission_unknown"] = Permission,
        ["dynamic.formula_invalid"] = Formula, ["dynamic.formula_type"] = Formula, ["dynamic.formula_cycle"] = Formula, ["dynamic.formula_restricted"] = Formula,
        ["dynamic.formula_required"] = Formula, ["dynamic.value_list_unknown"] = nameof(DynamicPropertyDefinition.ValueList),
        ["dynamic.series_invalid"] = nameof(DynamicPropertyDefinition.TimeSeries),
    };

    private DynamicPropertyDefinition _p = new(Guid.NewGuid(), string.Empty, DynamicPropertyType.Text);
    private object? _default;
    private (string Field, string Message)? _error;
    private string? _problem;
    private bool _saving;
    private IReadOnlyList<string>? _permissions;
    private IReadOnlyList<DynamicValueListDto>? _lists;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ICoworkeeApi Core { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private Runtime.DynamicSchemaStore Store { get; set; } = null!;

    /// <summary>The draft the property is in (or goes into): its groups and the names of the others.</summary>
    [Parameter] public DynamicSchemaDefinition Definition { get; set; } = DynamicSchemaDefinition.Empty;

    /// <summary>The property to change; null adds one.</summary>
    [Parameter] public DynamicPropertyDefinition? Property { get; set; }

    /// <summary>The group of a new property.</summary>
    [Parameter] public string? Group { get; set; }

    /// <summary>The property as the current version has it; null: it is not published yet.</summary>
    [Parameter] public DynamicPropertyDefinition? PublishedAs { get; set; }

    /// <summary>The keys of the schemas a reference can name; only their records can own records.</summary>
    [Parameter] public IReadOnlyList<string> Schemas { get; set; } = [];

    /// <summary>Saves the property; an <see cref="ApiException"/> stays in the dialog.</summary>
    [Parameter] public Func<DynamicPropertyDefinition, Task>? Save { get; set; }

    /// <summary>Shown only: an archived schema, or one this library cannot change.</summary>
    [Parameter] public bool Disabled { get; set; }

    /// <summary>The reference pictures only shown; without it they follow <see cref="Disabled"/>. A property of the code is shown only,
    /// its pictures belong to the installation and stay editable.</summary>
    [Parameter] public bool? PicturesDisabled { get; set; }

    /// <summary>The schema the property is of: its reference pictures are stored under it.</summary>
    [Parameter] public string? SchemaKey { get; set; }

    private DynamicPropertyAi Ai => _p.Ai ?? new DynamicPropertyAi();

    // the import from documents reads every type a document can hold; computed values, references, files and series are not read
    private bool Extractable => _p.Formula is null && _p.Type is not (DynamicPropertyType.Reference or DynamicPropertyType.Files or DynamicPropertyType.TimeSeries);

    private void SetAi(Func<DynamicPropertyAi, DynamicPropertyAi> change)
    {
        var ai = change(Ai);
        _p = _p with { Ai = ai is { FromDocuments: false, Description: null, FormatHint: null, Aliases: null, Examples: null, Extra: null } ? null : ai };
    }

    private static IReadOnlyList<string>? List(string? text) =>
        text?.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } items ? items : null;

    /// <summary>Opens the dialog; true once the property was saved.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DialogParameters<PropertyDialog> parameters)
    {
        var title = parameters.TryGet<DynamicPropertyDefinition>(nameof(Property)) is { } property ? l["Edit {0}", DynamicTexts.Title(property, l)] : l["Add property"];
        var dialog = await dialogs.ShowExAsync<PropertyDialog>(title, parameters, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false };
    }

    /// <summary>The input of a default value; null: the type has none.</summary>
    public static FieldInputKind? DefaultKindOf(DynamicPropertyType type) =>
        type is DynamicPropertyType.Money or DynamicPropertyType.Reference or DynamicPropertyType.Files or DynamicPropertyType.ValueList or DynamicPropertyType.TimeSeries
            ? null
            : DynamicField.KindOf(type);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _others = [.. (await Store.AllAsync()).Select(d => new DynamicFormulaSchema(d.Key, d.EntitySet,
                d.Versions.FirstOrDefault(v => v.Number == d.CurrentVersion)?.Definition ?? DynamicSchemaDefinition.Empty))];
        }
        catch (ApiException)
        {
            // the formula then names only the properties of this schema
            _others = [];
        }

        _p = Property ?? _p with { Group = Group, Order = Definition.Properties.Where(p => p.Group == Group).Select(p => p.Order + 1).DefaultIfEmpty().Max() };
        _default = _p.Default is { } value && DefaultKind is { } kind ? Read(value, kind) : null;
        try
        {
            _lists = await Api.GetValueListsAsync();
        }
        catch (ApiException)
        {
            // the key cannot be chosen then; the property's own stays
            _lists = [];
        }
    }

    private string FormulaHelp => L["Computed from other values, e.g. {Volume} * const(\"Rate\"). A computed property cannot be changed by hand."];

    private bool Computable => _p.Type is not (DynamicPropertyType.Choice or DynamicPropertyType.Reference or DynamicPropertyType.ValueList or DynamicPropertyType.Files);

    // what the formula may name: the draft with this property as it is now, the records it refers to, its owner and the records under it
    private IReadOnlyList<Contracts.Data.FormulaFieldDto> FormulaFields
    {
        get
        {
            var key = SchemaKey ?? string.Empty;
            var draft = new DynamicFormulaSchema(key, _others.FirstOrDefault(o => o.Key == key)?.EntitySet ?? key,
                Definition with { Properties = [.. Definition.Properties.Where(p => p.Id != _p.Id && p.Id != (Property?.Id ?? Guid.Empty)), _p] });
            return DynamicFormulaFields.Of(draft, _others);
        }
    }

    private bool Published => PublishedAs is not null;

    private bool Retyped => PublishedAs is { } published && published.Type != _p.Type;

    private bool IsText => _p.Type is DynamicPropertyType.Text or DynamicPropertyType.LongText or DynamicPropertyType.Email or DynamicPropertyType.Url or DynamicPropertyType.Phone;

    private bool IsNumber => _p.Type is DynamicPropertyType.Number or DynamicPropertyType.Integer or DynamicPropertyType.Money;

    private FieldInputKind? DefaultKind => DefaultKindOf(_p.Type);

    private IReadOnlyList<DynamicChoice> Choices => _p.Choices ?? [];

    private string? NameProblem => DynamicNames.Check(_p.Name) switch
    {
        DynamicNames.Invalid => L["A name is a capital letter followed by up to 59 letters and digits."],
        DynamicNames.IsReserved or DynamicNames.IsKeyword => L["This name is reserved. Choose another one."],
        _ => Definition.Properties.Any(p => p.Id != _p.Id && string.Equals(p.Name, _p.Name, StringComparison.OrdinalIgnoreCase)) ? L["Another property has this name."] : null,
    };

    // the name shows its problem once something was typed; save waits for a valid one either way
    private string? NameError => (_p.Name.Length > 0 && !Published ? NameProblem : null) ?? Error(nameof(_p.Name));

    private string? BelongsToReason =>
        _p.Reference is not { Target.Length: > 0 } reference ? null
        : !Schemas.Contains(reference.Target, StringComparer.Ordinal) ? L["Only records of a schema can own records, not those of an entity set of the app."]
        : Definition.Properties.FirstOrDefault(p => p.Id != _p.Id && p.Reference is { BelongsTo: true }) is { } other
            ? L["The records already belong to {0}. A record belongs to one record at most.", DynamicTexts.Title(other, L)]
        : null;

    private bool CanSave => !_saving && (Published || NameProblem is null) && (_p.Type != DynamicPropertyType.Reference || _p.Reference is { Target.Length: > 0 })
        && (_p.Type != DynamicPropertyType.ValueList || _p.ValueList is { Length: > 0 })
        && (_p.Type != DynamicPropertyType.TimeSeries || _p.TimeSeries is { From.Length: > 0, To.Length: > 0 });

    private string? Error(string field) => _error is { } error && error.Field == field ? error.Message : null;

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static object? Read(JsonElement value, FieldInputKind kind) => (value.ValueKind, kind) switch
    {
        (JsonValueKind.Null or JsonValueKind.Undefined, _) => null,
        (JsonValueKind.True or JsonValueKind.False, _) => value.GetBoolean(),
        (JsonValueKind.Number, FieldInputKind.Integer) => value.GetInt64(),
        (JsonValueKind.Number, _) => value.GetDecimal(),
        (JsonValueKind.String, FieldInputKind.Date) => value.Deserialize<DateOnly?>(CoworkeeJson.Web),
        (JsonValueKind.String, FieldInputKind.DateTime) => value.Deserialize<DateTimeOffset?>(CoworkeeJson.Web),
        (JsonValueKind.String, _) => value.GetString(),
        _ => null,
    };

    private void SetName(string? name)
    {
        _p = _p with { Name = name?.Trim() ?? string.Empty };
        _error = null;
    }

    // what only the old type has goes: the rules refuse choices of a number as well as a range of a text
    private void SetType(DynamicPropertyType type)
    {
        _p = _p with
        {
            Type = type, Default = null, Choices = null, Reference = null, Min = null, Max = null, MaxLength = null, Pattern = null, ValueList = null, TimeSeries = null,
        };
        if (!Computable)
        {
            _p = _p with { Formula = null };
        }
        (_default, _error) = (null, null);
    }

    // a computed property is never required: the user cannot give it a value
    private void SetFormula(string? text)
    {
        // as typed: the field updates with every key, a trim here would take the space just typed at the end (trimmed on save)
        _p = _p with { Formula = string.IsNullOrWhiteSpace(text) ? null : text };
        if (_p.Formula is not null)
        {
            _p = _p with { Required = RequiredMode.No };
        }

        _error = _error is { Field: Formula } ? null : _error;
    }

    private void SetSeries(string? from, string? to) => _p = _p with
    {
        TimeSeries = new((from ?? _p.TimeSeries?.From ?? string.Empty).Trim(), (to ?? _p.TimeSeries?.To ?? string.Empty).Trim(), _p.TimeSeries?.Aggregate ?? DynamicSeriesAggregate.Sum),
    };

    // the dates of the draft, and those of the record it belongs to as owner.Name
    private Task<IEnumerable<string>> DatesAsync(string? text, CancellationToken cancellationToken) =>
        Task.FromResult(Definition.Properties.Where(p => p.Type is DynamicPropertyType.Date or DynamicPropertyType.DateTime).Select(p => p.Name)
            .Where(name => string.IsNullOrEmpty(text) || name.Contains(text, StringComparison.OrdinalIgnoreCase)));

    private void SetTarget(string? target) => _p = _p with
    {
        Reference = new(target?.Trim() ?? string.Empty, _p.Reference?.BelongsTo == true && Schemas.Contains(target?.Trim() ?? string.Empty, StringComparer.Ordinal)),
    };

    private void SetChoice(int index, DynamicChoice? choice) =>
        _p = _p with { Choices = [.. Choices.Select((c, i) => i == index ? choice : c).OfType<DynamicChoice>()] };

    private Task<IEnumerable<string>> TargetsAsync(string? text, CancellationToken cancellationToken) =>
        Task.FromResult(Schemas.Where(key => string.IsNullOrEmpty(text) || key.Contains(text, StringComparison.OrdinalIgnoreCase)));

    private async Task<IEnumerable<string>> PermissionsAsync(string? text, CancellationToken cancellationToken)
    {
        try
        {
            _permissions ??= [.. (await Core.GetPermissionDefinitionsAsync(cancellationToken)).SelectMany(g => g.Permissions).Select(p => p.Name)];
        }
        catch (ApiException)
        {
            // without the list the name is typed
            _permissions = [];
        }

        return _permissions.Where(name => string.IsNullOrEmpty(text) || name.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    private async Task SaveAsync()
    {
        (_saving, _error, _problem) = (true, null, null);
        try
        {
            var property = _p with { Formula = Blank(_p.Formula), Default = _default is null or "" || DefaultKind is null ? null : JsonSerializer.SerializeToElement(_default, CoworkeeJson.Web) };
            if (Save is not null)
            {
                await Save(property);
            }

            Dialog.Close(DialogResult.Ok(property));
        }
        catch (ApiException exception)
        {
            // at its input when the rule is about this property (or says no name at all), else under the form
            if (exception.Code is { } code && Fields.TryGetValue(code, out var field) && (exception.Errors is null || exception.Errors.ContainsKey(_p.Name)))
            {
                _error = (field, SchemaTexts.Describe(exception, L));
            }
            else
            {
                _problem = SchemaTexts.Describe(exception, L);
            }
        }
        finally
        {
            _saving = false;
        }
    }
}
