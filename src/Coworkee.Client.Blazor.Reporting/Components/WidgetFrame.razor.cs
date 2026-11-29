using System.Globalization;
using System.Text;
using System.Text.Json;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Reporting.Api;
using Coworkee.Client.Blazor.Reporting.State;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Reporting;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Reporting.Components;

/// <summary>A widget's card: title, view switch, info, full screen, drill-down, export and, while editing, its settings.</summary>
public partial class WidgetFrame : IAsyncDisposable
{
    private ReportSheetRequest? _sheet;
    private ReportViewChoice? _choice;
    private ReportWidget _shown = null!;
    private bool _choiceRead;
    private string? _info;
    private bool _full;
    private bool _fullShown;
    private bool _closing;
    private bool _needsSettle;
    private ElementReference _card;
    private IJSObjectReference? _module;
    private DotNetObjectReference<WidgetFrame>? _self;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IReportsApi Api { get; set; } = null!;

    [Inject] private FileDownloader Downloader { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private ReportingOptions Options { get; set; } = null!;

    [Inject] private ReportViewChoices Choices { get; set; } = null!;

    /// <summary>The report the widget belongs to; the viewer's switches are remembered per report and widget.</summary>
    [Parameter] public Guid? ReportId { get; set; }

    [Parameter, EditorRequired] public ReportWidget Widget { get; set; } = null!;

    [Parameter, EditorRequired] public ReportState State { get; set; } = null!;

    [Parameter] public bool Editing { get; set; }

    [Parameter] public bool Selected { get; set; }

    [Parameter] public EventCallback OnSettings { get; set; }

    [Parameter] public EventCallback OnRemove { get; set; }

    [Parameter] public EventCallback OnDuplicate { get; set; }

    [Parameter] public EventCallback OnChanged { get; set; }

    protected override void OnInitialized() => State.Changed += DateChanged;

    protected override async Task OnParametersSetAsync()
    {
        // the frame renders while the remembered choice loads: the widget as it is until then
        _shown = Shown(Editing ? null : _choice);
        if (!_choiceRead && ReportId is { } report)
        {
            _choiceRead = true;
            _choice = await Choices.GetAsync(report, Widget.Id);
            _shown = Shown(Editing ? null : _choice);
        }
    }

    // the card grows out of its place on entering and shrinks back into it before the class goes (FLIP in reporting.js); Esc calls this too
    private async Task ToggleFullscreenAsync()
    {
        if (_full)
        {
            await CloseFullscreenAsync();
        }
        else
        {
            _full = true;
        }
    }

    [JSInvokable]
    public async Task CloseFullscreenAsync()
    {
        if (!_full)
        {
            return;
        }

        if (_closing)
        {
            return;
        }

        _closing = true;
        try
        {
            if (_module is not null)
            {
                _needsSettle = true;
                await _module.InvokeVoidAsync("leaveFullscreen", _card);
            }
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException)
        {
            // a failed or cut off exit animation must not break the page: the frame closes without it
        }
        finally
        {
            // whatever the animation did: the frame leaves full screen and can close again
            _full = false;
            _closing = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // the module is there before the first full screen, so entering does not wait for the import
        if (firstRender)
        {
            _module = await JS.InvokeAsync<IJSObjectReference>("import", ReportGrid.Module);
        }

        if (_full && !_fullShown && _module is not null)
        {
            _fullShown = true;
            _self ??= DotNetObjectReference.Create(this);
            await _module.InvokeVoidAsync("enterFullscreen", _card, _self);
        }
        else if (!_full && (_fullShown || _needsSettle) && _module is not null)
        {
            // only now the class is gone: the exit animation's last frame goes with it (also when the open was faster than the module import)
            _fullShown = false;
            _needsSettle = false;
            await _module.InvokeVoidAsync("settleFullscreen", _card);
        }
    }

    public async ValueTask DisposeAsync()
    {
        State.Changed -= DateChanged;
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("releaseFullscreen", _card);
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // the circuit is gone with its listeners
            }
        }

        _self?.Dispose();
    }

    // the viewer's date field of the report: the date range and the date grouping follow it (not while designing)
    private string? _dateField;

    private void DateChanged()
    {
        if ((Editing ? null : State.DateField) != _dateField)
        {
            InvokeAsync(() =>
            {
                _shown = Shown(Editing ? null : _choice);
                StateHasChanged();
            });
        }
    }

    private ReportWidget Shown(ReportViewChoice? choice)
    {
        // a reader without the permission of a source gets the first value on a source they may read (the report page leaves out widgets without one)
        var basis = Editing ? Widget : ReportViews.ForReader(Widget, State.CanRead) ?? Widget;
        if (choice?.Metric is { } metric && !State.CanRead(Widget.Options.Metrics.ElementAtOrDefault(metric)?.EntitySet ?? Widget.Query?.EntitySet))
        {
            choice = choice with { Metric = null };
        }

        // a chosen value (always on a readable set) replaces the widget's own; on the fallback value it would stack its filter and keep its format.
        // Applied on the widget itself it brings back joins on sets the reader may not read: the result goes through ForReader again
        var shown = ReportViews.Apply(choice?.Metric is not null ? Widget : basis, choice);
        shown = Editing ? shown : ReportViews.ForReader(shown, State.CanRead) ?? basis;
        _dateField = Editing ? null : State.DateField;
        shown = _dateField is { } chosen && State.DefaultDateField is { } first && State.Field(shown.Query?.EntitySet, chosen) is not null
            ? ReportViews.WithDateField(shown, first, chosen) : shown;
        return ReportViews.WithSourceCurrency(shown, State.Source(shown.Query?.EntitySet)?.Currency, L.Stored);
    }

    private async Task ChooseAsync(ReportViewChoice choice)
    {
        _choice = choice;
        _shown = Shown(choice);
        if (ReportId is { } report)
        {
            await Choices.SetAsync(report, Widget.Id, choice);
        }
    }

    private string Title => _shown.Title is { Length: > 0 } title ? title : L[ReportFormat.Humanize(Widget.Type.ToString())];

    private Task ViewChanged(TableView view)
    {
        Widget.Options.View = view;
        return OnChanged.InvokeAsync();
    }

    private void DrillDown()
    {
        var query = _shown.Query!;
        var facets = State.FilterFor(query, Widget.Id) is { Length: > 0 } filter
            ? [new SelectedFacet("report", L["Report"], FacetOperator.And, Title, filter)]
            : Array.Empty<SelectedFacet>();
        var state = new DataTableState(null, facets, []).Encode();
        Nav.NavigateTo($"{Options.PageFor(query.EntitySet).TrimStart('/')}?{Uri.EscapeDataString(query.EntitySet.ToLowerInvariant())}={Uri.EscapeDataString(state)}");
    }

    private Task ExportCsvAsync()
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(';', _sheet!.Headers.Select(Escape)));
        foreach (var row in _sheet.Rows)
        {
            csv.AppendLine(string.Join(';', row.Select(c => Escape(Cell(c)))));
        }

        return Downloader.DownloadAsync($"{FileName}.csv", "text/csv", csv.ToString());
    }

    private async Task ExportExcelAsync() =>
        await Downloader.DownloadAsync($"{FileName}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", await Api.SheetAsync(_sheet!));

    private string FileName => string.Concat(Title.Where(c => !Path.GetInvalidFileNameChars().Contains(c)));

    private static string Cell(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetDouble().ToString(CultureInfo.CurrentCulture),
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => string.Empty,
    };

    private static string Escape(string value) => value.IndexOfAny([';', '"', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
}
