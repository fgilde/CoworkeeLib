using System.ComponentModel;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Widgets.Library;

/// <summary>
/// <c>cw-record</c>: one record of an OData set as label and value pairs. It shows <see cref="Id"/>, then every row a <c>cw-data-table</c> of the same
/// group and set selects. Signed in, it reloads when records of the set change.
/// </summary>
[WidgetCssPart("cw-record__field")]
[WidgetCssPart("cw-record__label")]
[WidgetCssPart("cw-record__value")]
public partial class CwRecord
{
    private JsonElement? _row;
    private string? _id;
    private string? _lastId;
    private string? _query;
    private HttpStatusCode? _status;
    private bool _failed;
    private bool _missing;
    private bool _loading;
    private bool _signedIn;
    private IReadOnlyDictionary<string, string>? _sets;
    private IAsyncDisposable? _follow;

    [Inject] private IWidgetSession Session { get; set; } = default!;

    [Parameter, EditorRequired, Description("The OData set, e.g. Products")] public string Set { get; set; } = "";

    [Parameter, Description("The record's key; a row selected in a data table of the same group and set replaces it")] public string? Id { get; set; }

    [Parameter, Description("Comma separated fields, e.g. Name,Price; empty: every field")] public string? Fields { get; set; }

    protected override void OnInitialized()
    {
        _signedIn = Session.IsSignedIn;
        On<RowSelected>(async selected =>
        {
            if (!string.Equals(selected.Set, Set, StringComparison.OrdinalIgnoreCase)) return;
            _id = selected.Id;
            await LoadAsync();
        });
    }

    protected override async Task OnParametersSetAsync()
    {
        var query = $"{Set}|{Id}|{Fields}";
        if (_query == query) return;
        var setChanged = _query is not null && !_query.StartsWith(Set + "|", StringComparison.Ordinal);
        _query = query;
        if (Id != _lastId) _id = _lastId = Id;
        if (setChanged)
        {
            if (_follow is not null) await _follow.DisposeAsync();
            _follow = null;
            await FollowAsync();
        }

        await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (firstRender) await FollowAsync();
    }

    protected override async Task OnSessionChangedAsync()
    {
        if (Session.IsSignedIn == _signedIn) return;
        _signedIn = Session.IsSignedIn;
        await FollowAsync();
        await LoadAsync();
    }

    // ponytail: follows the whole type (one topic for every record shown); the entity topic would need a new subscription per selection
    private async Task FollowAsync()
    {
        if (_follow is not null || !Session.IsSignedIn || string.IsNullOrEmpty(Set)) return;
        _sets ??= await LibraryWidgetData.SetsAsync(Api);
        if (_sets is null || !_sets.TryGetValue(Set, out var type)) return;
        _follow = await SubscribeAsync(RealtimeTopics.Type(type), LoadAsync);
    }

    private IEnumerable<string> FieldsOf(JsonElement row) => LibraryWidgetData.Names(Fields) is { Length: > 0 } fields ? fields : LibraryWidgetData.Properties(row);

    private async Task LoadAsync()
    {
        (_status, _failed, _missing) = (null, false, false);
        if (string.IsNullOrEmpty(_id) || string.IsNullOrEmpty(Set))
        {
            _row = null;
            return;
        }

        if (IsAnonymous)
        {
            (_status, _row) = (HttpStatusCode.Unauthorized, null);
            return;
        }

        _loading = true;
        StateHasChanged();
        try
        {
            var url = $"odata/{Uri.EscapeDataString(Set)}({LibraryWidgetData.KeyLiteral(_id)})"
                + LibraryWidgetData.Query(("$select", string.Join(',', LibraryWidgetData.Names(Fields))));
            using var response = await Api.GetAsync(url);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            {
                (_status, _missing, _row) = (response.StatusCode == HttpStatusCode.NotFound ? null : response.StatusCode, response.StatusCode == HttpStatusCode.NotFound, null);
                return;
            }

            response.EnsureSuccessStatusCode();
            _row = await response.Content.ReadFromJsonAsync(CoworkeeWidgetsJson.Default.JsonElement);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException)
        {
            (_failed, _row) = (true, null);
        }
        finally
        {
            _loading = false;
        }
    }
}
