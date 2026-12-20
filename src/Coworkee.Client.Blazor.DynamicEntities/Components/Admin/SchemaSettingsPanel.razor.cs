using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// What a schema says beside its definition: key and entity set (until the first publish), titles, icon, display template, how the dialog shows the
/// groups, whose permissions apply, the tenants and the functions of the app its records take part in. Saved as a whole, with the schema's token.
/// </summary>
public partial class SchemaSettingsPanel
{
    private SchemaRequest _r = new(string.Empty, string.Empty, new Dictionary<string, string>());
    private DynamicSchemaDto? _shown;
    private IReadOnlyList<TenantName>? _tenants;
    private (string Field, string Message)? _error;
    private string? _problem;
    private bool _saving;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IODataClient OData { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Parameter, EditorRequired] public DynamicSchemaDto Schema { get; set; } = null!;

    /// <summary>The names the display template can use: the members of the definition being edited.</summary>
    [Parameter] public IReadOnlyList<string> Properties { get; set; } = [];

    [Parameter] public bool Disabled { get; set; }

    /// <summary>The schema as the server stored it.</summary>
    [Parameter] public EventCallback<DynamicSchemaDto> OnSaved { get; set; }

    /// <summary>A save begins (true) and is through (false): the page takes the signal of it for its own.</summary>
    [Parameter] public EventCallback<bool> OnBusy { get; set; }

    /// <summary>Someone else changed the schema: nothing was saved.</summary>
    [Parameter] public EventCallback OnConflict { get; set; }

    /// <summary>What a schema says about itself, as a request that changes nothing.</summary>
    public static SchemaRequest Request(DynamicSchemaDto schema) => new(
        schema.Key, schema.EntitySet, schema.Titles, schema.Icon, schema.DisplayTemplate, schema.GroupingStyle, schema.PermissionMode, schema.Webhooks, schema.Documents,
        schema.LocalCopies, schema.Search, schema.History, schema.ListDefaults, schema.TenantIds, schema.Feature);

    // the form follows the schema when it was loaded again (another administrator, or a save of the draft): the token says so
    protected override void OnParametersSet()
    {
        if (_shown is null || _shown.ConcurrencyToken != Schema.ConcurrencyToken || _shown.Key != Schema.Key)
        {
            (_shown, _r, _error, _problem) = (Schema, Request(Schema), null, null);
        }
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _tenants = (await OData.QueryAsync<TenantName>("Tenants", new ODataQuery { Select = "Id,Name", OrderBy = "Name", Top = 500 })).Items;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // who may not list the tenants keeps the ones the schema has
        }
    }

    private bool Fixed => Schema.CurrentVersion > 0;

    private string? KeyError => (DynamicNames.CheckSchema(_r.Key) is null ? null : L["A name is a capital letter followed by up to 59 letters and digits."]) ?? Error(nameof(SchemaRequest.Key));

    private string? SetError => DynamicNames.CheckSchema(_r.EntitySet) is null ? null : L["A name is a capital letter followed by up to 59 letters and digits."];

    private bool CanSave => !_saving && DynamicNames.CheckSchema(_r.Key) is null && DynamicNames.CheckSchema(_r.EntitySet) is null;

    private string? Error(string field) => _error is { } error && error.Field == field ? error.Message : null;

    private string TenantsText(IReadOnlyList<string> chosen) => string.Join(", ", (_tenants ?? []).Where(t => chosen.Contains(t.Id.ToString())).Select(t => t.Name));

    private async Task SaveAsync()
    {
        (_saving, _error, _problem) = (true, null, null);
        await OnBusy.InvokeAsync(true);
        try
        {
            var saved = await Api.UpdateSchemaAsync(Schema.Key, _r, Schema.ConcurrencyToken);
            Snackbar.Add(L["Saved"], Severity.Success);
            await OnSaved.InvokeAsync(saved);
        }
        catch (ApiException exception) when (SchemaTexts.IsConflict(exception))
        {
            await OnConflict.InvokeAsync();
        }
        catch (ApiException exception)
        {
            var message = SchemaTexts.Describe(exception, L);
            switch (exception.Code)
            {
                case "dynamic.display_restricted":
                    _error = (nameof(SchemaRequest.DisplayTemplate), message);
                    break;
                case "dynamic.name_taken" or "dynamic.name_fixed" or DynamicNames.Invalid:
                    _error = (nameof(SchemaRequest.Key), message);
                    break;
                default:
                    _problem = message;
                    break;
            }
        }
        finally
        {
            _saving = false;
            await OnBusy.InvokeAsync(false);
        }
    }

    private sealed record TenantName(Guid Id, string Name);
}
