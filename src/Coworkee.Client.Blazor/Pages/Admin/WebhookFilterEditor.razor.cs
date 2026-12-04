using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.DataFilters;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Webhooks;
using Coworkee.Contracts.Query;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The filter of one entity set of a webhook (or of an alert rule, with <see cref="LoadFields"/>): the query builder of the data filters over the properties
/// the current user reads.
/// </summary>
public partial class WebhookFilterEditor
{
    private IReadOnlyList<QueryField>? _fields;
    private string? _problem;
    private string? _loaded;

    [Inject] private IWebhooksApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private ILogger<WebhookFilterEditor> Logger { get; set; } = null!;

    [Parameter, EditorRequired] public string EntitySet { get; set; } = string.Empty;

    [Parameter] public QueryGroup Value { get; set; } = new();

    [Parameter] public EventCallback<QueryGroup> ValueChanged { get; set; }

    /// <summary>Where the fields come from (set, deeper paths); null asks the webhooks API.</summary>
    [Parameter] public Func<string, IReadOnlyCollection<string>, Task<IReadOnlyList<Contracts.DataFilters.DataFilterFieldDto>>>? LoadFields { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (_loaded == EntitySet)
        {
            return;
        }

        _loaded = EntitySet;
        var helper = new FilterFields(Services, L, Logger);
        try
        {
            var paths = FilterFields.DeeperPaths([], Value);
            var fields = helper.Of(LoadFields is { } load ? await load(EntitySet, paths) : await Api.GetFilterFieldsAsync(EntitySet, paths));
            _fields = FilterFields.WithUnresolved(fields, Value);
            await helper.LabelKeysAsync(Value);
        }
        catch (ApiException exception)
        {
            _problem = exception.Message;
            _fields = [];
        }
    }
}
