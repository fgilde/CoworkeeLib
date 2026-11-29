using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Reporting.Api;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Reporting;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Reporting.Components;

/// <summary>
/// The seam to the library's facet UI: everything in reporting that picks facets goes through here. In: an entity set and a
/// <see cref="FacetSelection"/>; out: its OData filter. Counts come with the selection as facet context, so each "any of" group
/// counts without its own choice.
/// </summary>
public partial class ReportFacetFilter : IDisposable
{
    private readonly Dictionary<string, FacetView> _views = new(StringComparer.Ordinal);
    private IReadOnlyList<FacetGroupDto> _groups = [];
    private FacetSelection? _subscribed;
    private GroupScopeState? _scope;
    private string? _loaded;
    private List<string> _unavailable = [];

    /// <summary>The most values of a field without a facet that the bar offers.</summary>
    internal const int FieldValues = 1000;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private IODataClient OData { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ILogger<ReportFacetFilter> Log { get; set; } = null!;

    [Inject] private IReportsApi Reports { get; set; } = null!;

    [Parameter, EditorRequired] public string EntitySet { get; set; } = string.Empty;

    [Parameter, EditorRequired] public FacetSelection Selection { get; set; } = null!;

    /// <summary>The other filters, so option counts match what the widgets show.</summary>
    [Parameter] public string? Filter { get; set; }

    /// <summary>The report's <see cref="ReportDefinition.FacetFields"/>: only these groups show, in this order; a field without a facet gets its values from a report query. Empty: every facet.</summary>
    [Parameter] public IReadOnlyList<string> FacetFields { get; set; } = [];

    /// <summary>The fields of the entity set, to label and query the fields without a facet.</summary>
    [Parameter] public IReadOnlyList<ReportFieldDto> Fields { get; set; } = [];

    /// <summary>Groups the filter bar shows for an earlier data set already, because both sets share them.</summary>
    [Parameter] public Func<FacetGroupDto, bool>? Hide { get; set; }

    /// <summary>The groups after each load, so the bar can tell which sets share a group.</summary>
    [Parameter] public EventCallback<IReadOnlyList<FacetGroupDto>> GroupsLoaded { get; set; }

    private IReadOnlyList<FacetGroupDto> Visible => Hide is null ? _groups : [.. _groups.Where(g => !Hide(g))];

    // another group selection counts other rows
    protected override void OnInitialized()
    {
        _scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<GroupScopeState>(Services);
        if (_scope is not null)
        {
            _scope.Changed += GroupsChanged;
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (!ReferenceEquals(_subscribed, Selection))
        {
            if (_subscribed is not null)
            {
                _subscribed.Changed -= SelectionChanged;
            }

            _subscribed = Selection;
            Selection.Changed += SelectionChanged;
        }

        await LoadAsync();
    }

    public void Dispose()
    {
        if (_scope is not null)
        {
            _scope.Changed -= GroupsChanged;
        }

        if (_subscribed is not null)
        {
            _subscribed.Changed -= SelectionChanged;
        }
    }

    private void GroupsChanged() => InvokeAsync(async () =>
    {
        _loaded = null;
        await LoadAsync();
        StateHasChanged();
    });

    private void SelectionChanged() => InvokeAsync(async () =>
    {
        await LoadAsync();
        StateHasChanged();
    });

    private async Task LoadAsync()
    {
        var key = $"{EntitySet}|{Filter}|{Selection.ToFilter()}|{string.Join(',', FacetFields)}";
        if (key == _loaded)
        {
            return;
        }

        _loaded = key;
        try
        {
            _groups = (await OData.QueryAsync<JsonElement>(EntitySet, new ODataQuery
            {
                Filter = ODataFilter.And(Filter, Selection.ToFilter()),
                Top = 1,
                Count = false,
                Facets = true,
                Select = "Id",
                FacetContext = Selection.Context(Filter, _groups),
            })).Facets;
        }
        catch (ApiException)
        {
            _groups = [];
        }

        if (FacetFields.Count > 0)
        {
            _groups = await ChosenAsync(_groups);
        }
        else
        {
            _unavailable = [];
        }

        await GroupsLoaded.InvokeAsync(_groups);
    }

    // the report's fields in its order: the set's facet of a field, else the field's values counted by a report query (without the group's own choice); the queries run at once
    private async Task<IReadOnlyList<FacetGroupDto>> ChosenAsync(IReadOnlyList<FacetGroupDto> facets)
    {
        var entries = new List<(string? Label, Task<FacetGroupDto?> Group)>();
        foreach (var name in FacetFields)
        {
            if (facets.FirstOrDefault(g => Is(g.Field, name) || Is(g.Key, name)) is { } facet)
            {
                entries.Add((null, Task.FromResult<FacetGroupDto?>(facet)));
            }
            else if (Fields.FirstOrDefault(f => Is(f.Path, name)) is { } field)
            {
                entries.Add((field.Label, FieldGroupAsync(field)));
            }
        }

        await Task.WhenAll(entries.Select(e => e.Group));

        var chosen = new List<FacetGroupDto>();
        var unavailable = new List<string>();
        foreach (var (label, task) in entries)
        {
            if (task.Result is { } group)
            {
                chosen.Add(group with { Order = chosen.Count });
            }
            else if (label is not null)
            {
                unavailable.Add(label);
            }
        }

        _unavailable = unavailable;

        return chosen;
    }

    private async Task<FacetGroupDto?> FieldGroupAsync(ReportFieldDto field)
    {
        var context = Selection.Context(Filter, _groups);
        var filter = context?.Without(field.Path) ?? Filter;
        try
        {
            var result = await Reports.QueryAsync(new ReportQueryRequest(EntitySet, filter, new ReportGroupBy(field.Path), Aggregates: [new ReportAggregate()], Top: FieldValues));
            var options = result.Rows.Where(r => r.Key is not null)
                .Select(r => new FacetOptionDto(JsonSerializer.SerializeToElement(r.Key!.Value), r.Key.Label, true, (int)(r.Values.FirstOrDefault() ?? 0), r.Key.Filter)).ToList();
            return new FacetGroupDto(field.Path, field.Label, field.Path, FacetKind.CheckboxList, FacetOperator.Or, options, true, 0);
        }
        catch (ApiException exception)
        {
            Log.LogWarning(exception, "The values of the filter bar field {Field} of {EntitySet} could not be loaded", field.Path, EntitySet);
            return null;
        }
    }

    private static bool Is(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
