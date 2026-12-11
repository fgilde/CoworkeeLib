using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Localization;
using Microsoft.JSInterop;

namespace Coworkee.Widgets;

/// <summary>
/// The languages of widgets on foreign pages. The list comes with the overlay's boot call; a switch goes through the loader (<c>cw.setCulture</c>, also
/// called by the page), which keeps it in the page's <c>localStorage</c>, raises <c>cw-culture-changed</c> on the document and tells this service: it
/// loads the texts of the language, sets the culture and the widgets render again, without a reload.
/// </summary>
/// <remarks>
/// ponytail: number and date formats of a language whose ICU data the runtime did not load at the start (another shard, e.g. Japanese after English)
/// stay English until the next load; the texts switch at once.
/// </remarks>
public sealed class LoaderWidgetLanguages : IWidgetLanguages, IDisposable
{
    private readonly IJSRuntime _js;
    private readonly WidgetConfig _config;
    private readonly WidgetLocalizer _texts;
    private readonly IHttpClientFactory _clients;
    private readonly DotNetObjectReference<LoaderWidgetLanguages> _self;
    private int _switches;

    public LoaderWidgetLanguages(IJSRuntime js, WidgetConfig config, WidgetLocalizer texts, IHttpClientFactory clients)
    {
        (_js, _config, _texts, _clients) = (js, config, texts, clients);
        Culture = config.Culture;
        _self = DotNetObjectReference.Create(this);
        Register();
    }

    public IReadOnlyList<LanguageDto> Languages { get; private set; } = [];

    public string Culture { get; private set; }

    public event Action? Changed;

    /// <summary>The overlay's boot brought the languages.</summary>
    internal void Load(IReadOnlyList<LanguageDto>? languages)
    {
        Languages = languages ?? [];
        Changed?.Invoke();
        Register();
    }

    // the loader drops a stored choice the app no longer offers and forwards a switch made before this service existed
    private void Register() =>
        ((IJSInProcessRuntime)_js).InvokeVoid("cw._languages", _self, Culture, Languages.Count == 0 ? null : Languages.Select(l => l.Culture).ToArray());

    public async Task UseAsync(string culture) => await _js.InvokeVoidAsync("cw.setCulture", culture);

    /// <summary>The loader switched to <paramref name="culture"/> (a widget or the page called <c>cw.setCulture</c>).</summary>
    [JSInvokable]
    public async Task OnCultureChanged(string culture)
    {
        // of two quick switches the later one wins, whichever answer comes last
        var mine = ++_switches;
        try
        {
            var url = $"api/v1/widgets/boot?culture={Uri.EscapeDataString(culture)}&theme={Uri.EscapeDataString(_config.Theme)}";
            if (await _clients.CreateClient(CoworkeeWidget.HttpClientName).GetFromJsonAsync(url, CoworkeeWidgetsJson.Default.WidgetBootDto) is { } boot
                && mine == _switches)
            {
                _texts.Load(boot.Texts);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException or TaskCanceledException or InvalidOperationException)
        {
            // the texts stay as they were; formats follow the new culture
        }

        if (mine != _switches)
        {
            return;
        }

        Culture = culture;
        var info = WidgetCulture.From(culture);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = info;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = info;
        Changed?.Invoke();
    }

    public void Dispose() => _self.Dispose();
}
