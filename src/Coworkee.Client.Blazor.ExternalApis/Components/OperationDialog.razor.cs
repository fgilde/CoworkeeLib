using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.ExternalApis;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

/// <summary>An operation: the call (method, path, parameters, body) and how its answer is read (directly, or by asking for the status).</summary>
public partial class OperationDialog
{
    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    private sealed class Row
    {
        public string Name { get; set; } = "";

        public ExternalApiParameterLocation In { get; set; } = ExternalApiParameterLocation.Query;

        public bool Required { get; set; }

        public string? Value { get; set; }

        public string? Description { get; set; }
    }

    private Guid _connectionId;
    private string _title = "";
    private string _key = "";
    private string _method = "POST";
    private string _path = "/";
    private List<Row> _parameters = [];
    private ExternalApiBodyMode _bodyMode = ExternalApiBodyMode.PerRecord;
    private string? _itemsPath;
    private string? _bodyFields;
    private ExternalApiResponseMode _responseMode;
    private string? _resultIdPath;
    private string? _statusPath;
    private string? _statusField;
    private string? _doneValues;
    private string? _failedValues;
    private Guid? _followUpOf;
    private bool _idempotencyKey;
    private string? _problem;
    private bool _busy;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public ExternalApiOperationDto? Operation { get; set; }

    [Parameter] public IReadOnlyList<ExternalApiConnectionDto> Connections { get; set; } = [];

    [Parameter] public IReadOnlyList<ExternalApiOperationDto> Operations { get; set; } = [];

    public static async Task<ExternalApiOperationDto?> ShowAsync(
        IDialogService dialogs, CoworkeeLocalizer l, ExternalApiOperationDto? operation, IReadOnlyList<ExternalApiConnectionDto> connections, IReadOnlyList<ExternalApiOperationDto> operations)
    {
        var title = operation is null ? l["New operation"] : l["Edit {0}", operation.Title];
        var parameters = new DialogParameters { [nameof(Operation)] = operation, [nameof(Connections)] = connections, [nameof(Operations)] = operations };
        var dialog = await dialogs.ShowExAsync<OperationDialog>(title, parameters, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: ExternalApiOperationDto saved } ? saved : null;
    }

    protected override void OnInitialized()
    {
        _connectionId = Connections.FirstOrDefault()?.Id ?? Guid.Empty;
        if (Operation is { } o)
        {
            (_connectionId, _title, _key, _method, _path, _bodyMode, _itemsPath, _responseMode, _resultIdPath, _statusPath, _statusField, _followUpOf, _idempotencyKey) =
                (o.ConnectionId, o.Title, o.Key, o.Method, o.Path, o.BodyMode, o.ItemsPath, o.ResponseMode, o.ResultIdPath, o.StatusPath, o.StatusField, o.FollowUpOf, o.IdempotencyKey);
            _parameters = [.. o.Parameters.Select(p => new Row { Name = p.Name, In = p.In, Required = p.Required, Value = p.Value, Description = p.Description })];
            (_bodyFields, _doneValues, _failedValues) = (string.Join(", ", o.BodyFields), string.Join(", ", o.DoneValues), string.Join(", ", o.FailedValues));
        }
    }

    private static List<string> Split(string? text) => [.. (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private async Task SaveAsync()
    {
        _busy = true;
        _problem = null;
        try
        {
            var request = new ExternalApiOperationRequest(
                _connectionId, _key.Trim(), _title.Trim(), _method, _path.Trim(),
                [.. _parameters.Where(p => !string.IsNullOrWhiteSpace(p.Name)).Select(p => new ExternalApiParameter(p.Name.Trim(), p.In, p.Required, string.IsNullOrEmpty(p.Value) ? null : p.Value, p.Description))],
                _bodyMode, Split(_bodyFields), _itemsPath, _responseMode, _resultIdPath, _statusPath, _statusField, Split(_doneValues), Split(_failedValues), _followUpOf, _idempotencyKey);
            Dialog.Close(DialogResult.Ok(await Api.SaveOperationAsync(Operation?.Id, request)));
        }
        catch (ApiException exception)
        {
            _problem = L[exception.Message];
        }

        _busy = false;
    }
}
