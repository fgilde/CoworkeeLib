using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace Coworkee.Widgets;

/// <summary>
/// Base of every widget: the <see cref="Group"/> attribute, the API client, events to and from the page (<see cref="Emit{TEvent}"/>,
/// <see cref="On{TEvent}"/>), the sign-in state, realtime (<see cref="SubscribeAsync"/>) and texts. Render the outermost element with
/// <c>@ref="Root"</c> and <c>class="cw-root …"</c>; an override of <see cref="OnAfterRenderAsync"/> calls the base.
/// </summary>
public abstract class CoworkeeWidget : ComponentBase, IAsyncDisposable
{
    internal const string HttpClientName = "coworkee-widgets";

    private readonly Dictionary<string, Func<JsonElement, Task>> _handlers = [];
    private readonly List<int> _subscriptions = [];
    private readonly List<IAsyncDisposable> _realtime = [];
    private bool _disposed;
    private DotNetObjectReference<CoworkeeWidget>? _self;
    private HttpClient? _api;

    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] private WidgetConfig Config { get; set; } = default!;
    [Inject] private IWidgetSession Session { get; set; } = default!;
    [Inject] private WidgetRegistry Registry { get; set; } = default!;
    [Inject] private WidgetLocalizer Localizer { get; set; } = default!;
    [Inject] private IServiceProvider Services { get; set; } = default!;

    /// <summary>Widgets of the same group talk to each other; no group is the group <c>default</c>.</summary>
    [Parameter] public string? Group { get; set; }

    /// <summary>The outermost element; events are dispatched from here and bubble to the custom element.</summary>
    protected ElementReference Root;

    /// <summary>The app's API with the signed-in user's token or the page's key.</summary>
    protected HttpClient Api => _api ??= HttpClients.CreateClient(HttpClientName);

    protected CultureInfo Culture => WidgetCulture.From(Config.Culture);

    protected string Theme => Config.Theme;

    /// <summary>Neither a key nor a sign-in: the widget shows its anonymous view.</summary>
    protected bool IsAnonymous => string.IsNullOrEmpty(Config.Key) && !Session.IsSignedIn;

    protected IStringLocalizer L => Localizer;

    /// <summary>Sends <paramref name="e"/> as DOM event on the element and to the widgets and page listeners of the group.</summary>
    protected ValueTask Emit<TEvent>(TEvent e) =>
        JS.InvokeVoidAsync("cw._emit", Root, WidgetEventName.Of(typeof(TEvent)), Group, JsonSerializer.SerializeToElement(e, Registry.JsonOptions.GetTypeInfo(typeof(TEvent))));

    /// <summary>Calls <paramref name="handler"/> for <typeparamref name="TEvent"/> of the group, then renders again; register in <c>OnInitialized</c>.</summary>
    protected void On<TEvent>(Func<TEvent, Task> handler) =>
        _handlers[WidgetEventName.Of(typeof(TEvent))] = detail => handler((TEvent)detail.Deserialize(Registry.JsonOptions.GetTypeInfo(typeof(TEvent)))!);

    /// <summary>True when signed in, else signs in (from a click: the loader opens a popup).</summary>
    protected async Task<bool> RequireLoginAsync() => Session.IsSignedIn || await Session.LoginAsync();

    /// <summary>
    /// Calls <paramref name="changed"/> for every realtime message on <paramref name="topic"/> (e.g. <c>RealtimeTopics.Type("Order")</c>), then renders
    /// again; ends with the widget. Null without a sign-in, when the host offers no <see cref="IWidgetRealtime"/> or the hub cannot be reached:
    /// subscribe again when the sign-in changes (<see cref="OnSessionChangedAsync"/>).
    /// </summary>
    protected async Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed)
    {
        if (Services.GetService<IWidgetRealtime>() is not { } realtime) return null;
        var subscription = await realtime.SubscribeAsync(topic, () => InvokeAsync(async () =>
        {
            await changed();
            StateHasChanged();
        }));
        if (subscription is null) return null;
        if (_disposed)
        {
            await subscription.DisposeAsync();
            return null;
        }

        _realtime.Add(subscription);
        return subscription;
    }

    /// <summary>The user signed in or out, or the page's key was refused; runs before the widget renders again.</summary>
    protected virtual Task OnSessionChangedAsync() => Task.CompletedTask;

    /// <summary>
    /// The token of the widget captcha for an anonymous write, sent in the header <see cref="WidgetCaptchaDto.Header"/>; null when none is chosen, the
    /// visitor closed it, or the captcha call failed (refused origin 403, rate limit 429, no network). Shows the provider's widget in the overlay:
    /// call it right before the write, a token is good for one request.
    /// </summary>
    protected async Task<string?> CaptchaTokenAsync()
    {
        string json;
        try
        {
            json = await Api.GetStringAsync("api/v1/widgets/captcha");
        }
        catch (HttpRequestException)
        {
            return null; // the write goes without a token, and the server answers what it requires
        }

        if (json.Length == 0 || JsonSerializer.Deserialize(json, CoworkeeWidgetsJson.Default.WidgetCaptchaDto) is not { } challenge) return null;
        // the address with the widget's language (reCAPTCHA, hCaptcha); cw._captcha sets it on the element for the others
        var script = CaptchaProviderInfo.For(challenge.Type).ScriptFor(challenge.SiteKey, Culture.TwoLetterISOLanguageName);
        return await JS.InvokeAsync<string?>("cw._captcha",
            JsonSerializer.SerializeToElement(challenge with { ScriptUrl = script }, CoworkeeWidgetsJson.Default.WidgetCaptchaDto), L["Cancel"].Value);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        Session.Changed += OnSessionChanged;
        _self = DotNetObjectReference.Create(this);
        foreach (var name in _handlers.Keys)
            _subscriptions.Add(await JS.InvokeAsync<int>("cw._on", _self, name, Group));
        await JS.InvokeVoidAsync("cw._rendered", Root);
    }

    [JSInvokable]
    public Task OnBusEvent(string name, JsonElement detail) =>
        _handlers.TryGetValue(name, out var handler)
            ? InvokeAsync(async () =>
            {
                await handler(detail);
                StateHasChanged();
            })
            : Task.CompletedTask;

    private void OnSessionChanged() => _ = InvokeAsync(async () =>
    {
        await OnSessionChangedAsync();
        StateHasChanged();
    });

    public virtual async ValueTask DisposeAsync()
    {
        _disposed = true;
        Session.Changed -= OnSessionChanged;
        foreach (var subscription in _realtime) await subscription.DisposeAsync();
        try
        {
            foreach (var id in _subscriptions) await JS.InvokeVoidAsync("cw._off", id);
        }
        catch (JSDisconnectedException)
        {
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }
}
