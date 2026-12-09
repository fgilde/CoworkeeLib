using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// The developer portal at <c>/developer</c> (on with <c>Coworkee:OpenApi:Portal</c>): the API's address and versions, how to authenticate, the
/// reference UIs (the default one framed in the page), SDK downloads and the OpenAPI documents. The page is open to everyone; the API decides
/// (setting Developer.PortalAccess) whether this visitor may read it. At <c>/api-docs</c>, the address of the navigation entry, it stays the portal
/// while that is on and else moves on to the default reference UI.
/// </summary>
public partial class DeveloperPortal : IDisposable
{
    private ApiDocsDto? _docs;
    private bool _notFound;
    private bool _refused;
    private bool _failed;
    private bool _signedIn;
    private DeveloperSdksDto? _sdks;
    private bool _sdksFailed;
    private int _version;
    private string? _downloading;
    // a link to a section (/developer#sdks, the navigation entry SDKs) scrolls there once it shows
    private string? _scrollTo;
    private static readonly string[] Sections = ["authentication", "reference", "sdks", "openapi"];

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private FileDownloader Files { get; set; } = null!;

    [Inject] private ThemeService Themes { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    // the web host forwards the API, so clients call the address of the app
    private string BaseUrl => Nav.BaseUri.TrimEnd('/');

    private IReadOnlyList<int> Versions => _docs?.Versions is { Count: > 0 } versions ? versions : [1];

    private string DefaultUi => _docs!.Url.Trim('/');

    private IReadOnlyList<string> Uis => _docs?.Uis is { Count: > 0 } uis ? uis : [DefaultUi];

    private static string KeyHeader => $"{ApiKeyDefaults.Header}: {ApiKeyDefaults.Prefix}…";

    private static string BearerHeader => $"Authorization: Bearer {ApiKeyDefaults.Prefix}…";

    private string Curl => $"curl -H \"{ApiKeyDefaults.Header}: $API_KEY\" {BaseUrl}/{Document(Versions[^1])}";

    private string Slug => new string([.. Options.AppTitle.ToLowerInvariant().Where(char.IsLetterOrDigit)]) is { Length: > 0 } slug ? slug : "app";

    // Swagger UI and Redoc follow the app's colour mode (?theme), Scalar has its own switch
    private string Frame => ReferencePage(DefaultUi) + (DefaultUi != "scalar" && Themes.Mode is "dark" or "light" ? $"?theme={Themes.Mode}" : string.Empty);

    protected override void OnInitialized()
    {
        Themes.Changed += Changed;
        _scrollTo = PageSections.Requested(Nav, Sections);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // the sections show once the docs loaded, the SDKs once they are listed
        if (_scrollTo is { } id && _docs is not null && (id != "sdks" || _sdks is not null || _sdksFailed))
        {
            _scrollTo = null;
            await PageSections.ScrollAsync(JS, id);
        }
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _signedIn = AuthenticationState is not null && (await AuthenticationState).User.Identity?.IsAuthenticated == true;
        try
        {
            _docs = await Api.GetApiDocsAsync();
            _refused = false;
            _notFound = !_docs.Portal && !AtEntry;
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
            // 404: the docs are off; 401/403: not for this visitor; anything else (a 500, the API down behind the web host) passes, so it may be tried again
            var status = (e as ApiException)?.Status;
            _docs = null;
            _refused = status is 401 or 403;
            _notFound = status is 404;
            _failed = !_refused && !_notFound;
            return;
        }

        _failed = false;

        if (_docs is not null && AtEntry)
        {
            // the API's address of the default UI is relative to the app (base address); a reference UI is a page of the server
            var portal = _docs.Portal && !WantsReference;
            Nav.NavigateTo(portal ? "developer" : _docs.Url.TrimStart('/'), forceLoad: !portal, replace: true);
            if (!portal)
            {
                // the progress shows until the reference UI has loaded
                _docs = null;
                return;
            }
        }

        if (_docs is { Portal: true } && !_refused)
        {
            _version = _version == 0 || !Versions.Contains(_version) ? Versions[^1] : _version;
            await LoadSdksAsync();
        }
    }

    // /api-docs?reference (the navigation entry Reference) wants the reference UI also while the portal is on, like the API's own redirect
    private bool WantsReference => new Uri(Nav.Uri).Query.TrimStart('?').Split('&').Any(part => part.Split('=')[0] == "reference");

    private bool AtEntry => Nav.ToBaseRelativePath(Nav.Uri).Split('?', '#')[0].Trim('/') == "api-docs";

    // without the developer module the API has no SDK addresses (404): the section stays away
    private async Task LoadSdksAsync()
    {
        try
        {
            _sdks = await Api.GetDeveloperSdksAsync(_version);
            _sdksFailed = false;
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
            _sdks = null;
            _sdksFailed = (e as ApiException)?.Status != 404;
        }
    }

    private async Task RetryAsync()
    {
        _failed = false;
        await LoadAsync();
    }

    private async Task SelectVersionAsync(int version)
    {
        _version = version;
        await LoadSdksAsync();
    }

    private async Task DownloadAsync(SdkLanguageDto sdk)
    {
        _downloading = sdk.Id;
        try
        {
            var zip = await Api.GetSdkAsync(sdk.Id, _version);
            // the server names the file, as it does for a direct download of the SDK address
            await Files.DownloadAsync(sdk.FileName ?? $"{Slug}-sdk-{sdk.Id}-v{_version}.zip", "application/zip", zip);
        }
        catch (ApiException e)
        {
            Snackbar.Add(SnackbarApiExtensions.Describe(e), Severity.Error);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["The SDK could not be downloaded. Try again in a moment."], Severity.Error);
        }
        finally
        {
            _downloading = null;
        }
    }

    // a setting reached this user (e.g. Developer.PortalAccess, or the colour mode the frame follows)
    private void Changed() => _ = InvokeAsync(async () =>
    {
        await LoadAsync();
        StateHasChanged();
    });

    private string Anchor(string id) => $"{Nav.ToBaseRelativePath(Nav.Uri).Split('#')[0]}#{id}";

    private static string Document(int version) => $"openapi/v{version}.json";

    private string DocumentFile(int version) => $"{Slug}-openapi-v{version}.json";

    // addresses relative to the app: they hold under a path base
    private static string ReferencePage(string ui) => ui switch
    {
        "scalar" => "scalar/",
        _ => $"{ui}/index.html",
    };

    // the API knows only these three (Coworkee:OpenApi:Uis)
    private static string ReferenceName(string ui) => ui switch
    {
        "scalar" => "Scalar",
        "redoc" => "Redoc",
        _ => "Swagger UI",
    };

    private static string ReferenceIcon(string ui) => ui switch
    {
        "scalar" => Icons.Material.Outlined.Bolt,
        "redoc" => Icons.Material.Outlined.ChromeReaderMode,
        _ => Icons.Material.Outlined.Api,
    };

    private static string ReferenceDescription(string ui) => ui switch
    {
        "scalar" => "A modern reference with search, code samples for many languages and a request client of its own.",
        "redoc" => "A calm three-column reading view, made for reading the API from end to end.",
        _ => "The classic reference: every endpoint with its schemas, tried out right in the page.",
    };

    private static (string Text, string Color) Badge(string language) => language switch
    {
        "typescript" => ("TS", "#3178c6"),
        "csharp" => ("C#", "#68217a"),
        "python" => ("Py", "#3776ab"),
        "go" => ("Go", "#00a7d0"),
        _ => (language.Length > 1 ? language[..2].ToUpperInvariant() : language.ToUpperInvariant(), "#5f6368"),
    };

    public void Dispose() => Themes.Changed -= Changed;
}
