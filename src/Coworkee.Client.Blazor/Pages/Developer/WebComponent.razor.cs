using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Pages.Developer;

/// <summary>
/// A web component at <c>/developer/web-components/{Tag}</c>: its attributes in an editor, a live preview on a blank page of the API with theme,
/// language, publishable key and hostile CSS to choose, the HTML to copy with exactly the attributes that differ from their defaults, its events with a
/// live log and the CSS a page may use.
/// </summary>
public partial class WebComponent
{
    internal const int LogSize = 100;

    private WidgetsInfoDto? _info;
    private WidgetDto? _widget;
    private IReadOnlyDictionary<string, object?> _values = new Dictionary<string, object?>();
    private IReadOnlyList<ApiKeyDto> _keys = [];
    private readonly List<(DateTimeOffset At, string Name, string Detail)> _log = [];
    private bool _notFound;
    private bool _failed;
    private bool _signedIn;
    private string? _theme = "light";
    private string? _culture;
    private Guid? _keyId;
    private bool _hostile;

    [Inject] private WidgetsInfoStore Widgets { get; set; } = null!;

    [Inject] private IApiKeysApi Keys { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    [Parameter] public string Tag { get; set; } = string.Empty;

    private ApiKeyDto? Key => _keys.FirstOrDefault(k => k.Id == _keyId);

    private string Snippet => WidgetSnippet.Build(_info!.BaseUrl, _widget!, _values, Key?.PublishableKey, _culture, _theme);

    protected override async Task OnParametersSetAsync()
    {
        if (_widget is null || !string.Equals(_widget.Tag, Tag, StringComparison.OrdinalIgnoreCase))
        {
            await LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        _failed = false;
        try
        {
            _info = await Widgets.GetAsync();
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
            _failed = true;
            return;
        }

        _widget = _info?.Manifest.Widgets.FirstOrDefault(w => string.Equals(w.Tag, Tag, StringComparison.OrdinalIgnoreCase));
        _notFound = _widget is null;
        if (_widget is null)
        {
            return;
        }

        _values = WidgetPropertyEditor.FromAttributes(_widget, new Dictionary<string, string?>());
        _log.Clear();
        _signedIn = AuthenticationState is not null && (await AuthenticationState).User.Identity?.IsAuthenticated == true;
        _keys = _signedIn ? await PublishableKeysAsync() : [];
    }

    // the keys the preview and the snippet can use: the user's own publishable ones that still work
    private async Task<IReadOnlyList<ApiKeyDto>> PublishableKeysAsync()
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            return [.. (await Keys.GetMineAsync()).Where(k => k is { Kind: ApiKeyKind.Publishable, RevokedAt: null, PublishableKey.Length: > 0 } && k.ExpiresAt > now)];
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
            return [];
        }
    }

    private void Logged((string Name, string Detail) e)
    {
        _log.Insert(0, (DateTimeOffset.UtcNow, e.Name, e.Detail));
        if (_log.Count > LogSize)
        {
            _log.RemoveRange(LogSize, _log.Count - LogSize);
        }
    }

    private string CultureName(string? culture) =>
        culture is null ? L["Like the browser"] : L.Languages.FirstOrDefault(l => l.Culture == culture)?.Name ?? culture;

    private string KeyName(Guid? id) => _keys.FirstOrDefault(k => k.Id == id)?.Name ?? L["None (anonymous)"];
}
