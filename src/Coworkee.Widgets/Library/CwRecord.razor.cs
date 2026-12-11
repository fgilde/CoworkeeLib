using Coworkee.Contracts.Widgets;
using System.ComponentModel;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Widgets.Library;

/// <summary>How <c>cw-record</c> lays out its fields.</summary>
public enum RecordLayout { List, Grid, Groups, Tabs }

/// <summary>
/// <c>cw-record</c>: one record of an OData set as label and value pairs. It shows <see cref="Id"/>, then every row a <c>cw-data-table</c> of the same
/// group and set selects. Signed in, it reloads when records of the set change.
/// </summary>
[WidgetCssPart("cw-record__field")]
[WidgetCssPart("cw-record__label")]
[WidgetCssPart("cw-record__value")]
[WidgetCssPart("cw-record__grid")]
[WidgetCssPart("cw-record__groups")]
[WidgetCssPart("cw-record__group")]
[WidgetCssPart("cw-record__tabs")]
[WidgetCssPart("cw-record__tab")]
public partial class CwRecord
{
    private JsonElement? _row;
    private string? _id;
    private string? _lastId;
    private string? _query;
    private HttpStatusCode? _status;
    private string? _failed; // the text of what went wrong, {0} the set
    private bool _missing;
    private bool _loading;
    private string? _user;
    private bool _rendered;
    private SetFollower? _realtime;

    [Inject] private IWidgetSession Session { get; set; } = default!;

    [Parameter, WidgetFormat(WidgetFormats.ODataSet), EditorRequired, Description("The OData set, e.g. Products")] public string Set { get; set; } = "";

    [Parameter, Description("The record's key; a row selected in a data table of the same group and set replaces it")] public string? Id { get; set; }

    [Parameter, WidgetFormat(WidgetFormats.ODataColumns + "set"), Description("Comma separated fields, e.g. Name,Price; empty: every field")] public string? Fields { get; set; }

    [Parameter, Description("Leave out the fields without a value (empty text, no entries)")] public bool HideEmptyValues { get; set; }

    [Parameter, Description("List (one under the other), Grid (two columns), Groups (a panel per group) or Tabs (a tab per group)")] public RecordLayout Layout { get; set; }

    [Parameter, WidgetFormat(WidgetFormats.ODataGroups + "set"), Description("Fields in groups for Groups and Tabs: Group A:Name,Price;Group B:Notes; the others follow as Other")] public string? Groups { get; set; }

    protected override void OnInitialized()
    {
        _user = WidgetUser.SignedIn(Session);
        _realtime = new SetFollower(SubscribeAsync);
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
        _query = query;
        if (Id != _lastId) _id = _lastId = Id;
        if (_rendered) await FollowAsync();
        await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (!firstRender) return;
        _rendered = true;
        await FollowAsync();
    }

    protected override async Task OnSessionChangedAsync()
    {
        var user = WidgetUser.SignedIn(Session);
        if (user == _user) return;
        _user = user;
        // signed out, in, or another user: what the last one followed goes, and the next one reads as themselves
        await _realtime!.StopAsync();
        if (user is not null) await FollowAsync();
        await LoadAsync();
    }

    // ponytail: follows the whole type (one topic for every record shown); the entity topic would need a new subscription per selection
    private Task FollowAsync() => _realtime!.FollowAsync(Api, Session, Set, LoadAsync);

    private IEnumerable<string> FieldsOf(JsonElement row) => LibraryWidgetData.Names(Fields) is { Length: > 0 } fields ? fields : LibraryWidgetData.Properties(row);

    private string? _activeGroup;

    // the row's own spelling of each field, so a column typed in another case still shows its value
    private List<string> Shown(JsonElement row) =>
        [.. FieldsOf(row).Select(f => LibraryWidgetData.Properties(row).FirstOrDefault(p => string.Equals(p, f, StringComparison.OrdinalIgnoreCase)) ?? f)
            .Where(f => !HideEmptyValues || !RecordGroups.IsEmpty(row, f))];

    private List<(string Name, List<string> Fields)> GroupsOf(List<string> shown) => RecordGroups.Split(shown, Groups, L["Details"], L["Other"]);

    // the tab stays on its group when others appear or vanish (hide-empty on a refresh)
    private int ActiveTab(List<(string Name, List<string> Fields)> groups) => Math.Max(0, groups.FindIndex(g => g.Name == _activeGroup));

    private async Task LoadAsync()
    {
        (_status, _failed, _missing) = (null, null, false);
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

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                (_failed, _row) = (LibraryWidgetData.Refusal(response.StatusCode), null);
                return;
            }

            response.EnsureSuccessStatusCode();
            _row = await response.Content.ReadFromJsonAsync(CoworkeeWidgetsJson.Default.JsonElement);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException)
        {
            (_failed, _row) = (LibraryWidgetData.Failed, null);
        }
        finally
        {
            _loading = false;
        }
    }
}
