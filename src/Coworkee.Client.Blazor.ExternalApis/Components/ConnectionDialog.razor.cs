using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

/// <summary>A connection: address (or a service of the directory) and sign-in; the secret is written, never read back.</summary>
public partial class ConnectionDialog
{
    private string _title = "";
    private string _key = "";
    private string? _service;
    private string? _baseUrl;
    private ExternalApiAuth _auth;
    private string? _authName;
    private ExternalApiKeyLocation _keyLocation;
    private string? _tokenUrl;
    private string? _scope;
    private string? _secret;
    private IReadOnlyList<ServiceDto> _services = [];
    private string? _problem;
    private bool _busy;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private ICoworkeeApi Coworkee { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public ExternalApiConnectionDto? Connection { get; set; }

    public static async Task<ExternalApiConnectionDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, ExternalApiConnectionDto? connection)
    {
        var title = connection is null ? l["New connection"] : l["Edit {0}", connection.Title];
        var dialog = await dialogs.ShowExAsync<ConnectionDialog>(title, new DialogParameters { [nameof(Connection)] = connection }, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: ExternalApiConnectionDto saved } ? saved : null;
    }

    private string AuthNameLabel => _auth switch
    {
        ExternalApiAuth.ApiKey => L["Name of the header or parameter"],
        ExternalApiAuth.Basic => L["User"],
        _ => L["Client id"],
    };

    private string SecretLabel => _auth switch
    {
        ExternalApiAuth.ApiKey => L["Key"],
        ExternalApiAuth.Basic => L["Password"],
        ExternalApiAuth.OAuthClientCredentials => L["Client secret"],
        _ => L["Token"],
    };

    // as the server decides it: another destination or sign-in needs the secret again
    private bool Moved => Connection is { } c && (Blank(_baseUrl) != c.BaseUrl || Blank(_service) != c.Service || Blank(_tokenUrl) != c.TokenUrl || _auth != c.Auth
        || Blank(_authName) != c.AuthName || _keyLocation != c.KeyLocation);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    protected override async Task OnInitializedAsync()
    {
        if (Connection is { } c)
        {
            (_title, _key, _service, _baseUrl, _auth, _authName, _keyLocation, _tokenUrl, _scope) =
                (c.Title, c.Key, c.Service, c.BaseUrl, c.Auth, c.AuthName, c.KeyLocation, c.TokenUrl, c.Scope);
        }

        try
        {
            _services = (await Coworkee.GetServicesAsync()).Services;
        }
        catch (ApiException)
        {
            // without the directory the address is typed
        }
    }

    private async Task SaveAsync()
    {
        _busy = true;
        _problem = null;
        try
        {
            // an empty field keeps a stored secret
            var secret = string.IsNullOrEmpty(_secret) ? (Connection?.HasSecret == true ? null : _auth == ExternalApiAuth.None ? null : "") : _secret;
            var request = new ExternalApiConnectionRequest(_key.Trim(), _title.Trim(), _baseUrl, _service, _auth, _authName, _keyLocation, _tokenUrl, _scope, secret);
            Dialog.Close(DialogResult.Ok(await Api.SaveConnectionAsync(Connection?.Id, request)));
        }
        catch (ApiException exception)
        {
            _problem = L[exception.Message];
        }

        _busy = false;
    }
}
