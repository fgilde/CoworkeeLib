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
/// <c>@ref="Root"</c> and <c>class="cw-root …"</c>. The bus starts after the first render before <see cref="ComponentBase.OnAfterRenderAsync"/> runs,
/// so an override needs no call to the base.
/// </summary>
public abstract class CoworkeeWidget : ComponentBase, IAsyncDisposable, IHandleAfterRender
{
    internal const string HttpClientName = "coworkee-widgets";

    private readonly Dictionary<string, Func<JsonElement, Task>> _handlers = [];
    private readonly List<int> _subscriptions = [];
    private readonly List<IAsyncDisposable> _realtime = [];
    private bool _disposed;
    private bool _rendered;
    private DotNetObjectReference<CoworkeeWidget>? _self;
    private HttpClient? _api;
    private IWidgetLanguages? _languages;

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

    /// <summary>The culture the widget formats with: the page's (or the app's) language, also after a switch (<see cref="IWidgetLanguages"/>).</summary>
    protected CultureInfo Culture => WidgetCulture.From(Languages?.Culture ?? Config.Culture);

    // optional: an app that hosts widgets in its own runtime may offer no languages
    private IWidgetLanguages? Languages => _languages ??= Services.GetService<IWidgetLanguages>();

    protected string Theme => Config.Theme;

    /// <summary>Neither a key nor a sign-in: the widget shows its anonymous view.</summary>
    protected bool IsAnonymous => string.IsNullOrEmpty(Config.Key) && !Session.IsSignedIn;

    protected IStringLocalizer L => Localizer;

    /// <summary>Sends <paramref name="e"/> as DOM event on the element and to the widgets and page listeners of the group.</summary>
    protected ValueTask Emit<TEvent>(TEvent e) =>
        JS.InvokeVoidAsync("cw._emit", Root, WidgetEventName.Of(typeof(TEvent)), Group, JsonSerializer.SerializeToElement(e, Registry.JsonOptions.GetTypeInfo(typeof(TEvent))));

    /// <summary>Calls <paramref name="handler"/> for <typeparamref name="TEvent"/> of the group, then renders again; register in <c>OnInitialized</c>, or in <c>OnInitializedAsync</c> before its first <c>await</c> (the first render happens there).</summary>
    /// <exception cref="InvalidOperationException">Called after the first render, when the bus has already subscribed the widget's events.</exception>
    protected void On<TEvent>(Func<TEvent, Task> handler)
    {
        if (_rendered)
            throw new InvalidOperationException($"{GetType().Name}: register On<{typeof(TEvent).Name}> in OnInitialized, or in OnInitializedAsync before its first await; after the first render the bus does not hear it.");
        _handlers[WidgetEventName.Of(typeof(TEvent))] = detail => handler((TEvent)detail.Deserialize(Registry.JsonOptions.GetTypeInfo(typeof(TEvent)))!);
    }

    /// <summary>True when signed in, else signs in (from a click: the loader opens a popup).</summary>
    protected async Task<bool> RequireLoginAsync() => Session.IsSignedIn || await Session.LoginAsync();

    /// <summary>
    /// Calls <paramref name="changed"/> for every realtime message on <paramref name="topic"/> (e.g. <c>RealtimeTopics.Type("Order")</c>), then renders
    /// again; ends with the widget or when disposed. Null without a sign-in, when the host offers no <see cref="IWidgetRealtime"/> or the hub cannot be
    /// reached. A sign-out drops every topic, and another user gets only what the hub allows them: in <see cref="OnSessionChangedAsync"/> dispose the
    /// old subscription and subscribe again when signed in.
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

        var owned = new Owned(subscription, _realtime);
        _realtime.Add(owned);
        return owned;
    }

    /// <summary>Tests: the realtime subscriptions the widget still holds.</summary>
    internal int RealtimeCount => _realtime.Count;

    /// <summary>The user signed in or out, or the page's key was refused; runs before the widget renders again.</summary>
    protected virtual Task OnSessionChangedAsync() => Task.CompletedTask;

    /// <summary>
    /// The token of the widget captcha for an anonymous write, sent in the header <see cref="WidgetCaptchaDto.Header"/>; null when none is chosen, the
    /// visitor closed it, or the captcha call failed (refused origin 403, rate limit 429, no network). Shows the provider's widget in the overlay (the
    /// self-hosted proof of work: its progress while the browser solves the puzzle): call it right before the write, a token is good for one request.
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
        // the widget's language: in the script's address (reCAPTCHA, hCaptcha), on the element for the others; cw._captcha is the loader's (cw.js) or,
        // inside an app, cw-bus.js's: the same dialog and solver (cw-captcha.js)
        var language = Culture.TwoLetterISOLanguageName;
        var script = CaptchaProviderInfo.For(challenge.Type).ScriptFor(challenge.SiteKey, language);
        return await JS.InvokeAsync<string?>("cw._captcha",
            JsonSerializer.SerializeToElement(challenge with { ScriptUrl = script }, CoworkeeWidgetsJson.Default.WidgetCaptchaDto), L["Cancel"].Value, L["Security check"].Value,
            L["Verifying…"].Value, L["Verified"].Value, language);
    }

    // replaces ComponentBase's own after-render step, so the bus starts even when an override forgets to call the base
    async Task IHandleAfterRender.OnAfterRenderAsync()
    {
        var first = !_rendered;
        _rendered = true;
        if (first) await StartBusAsync();
        OnAfterRender(first);
        await OnAfterRenderAsync(first);
    }

    private async Task StartBusAsync()
    {
        Session.Changed += OnSessionChanged;
        if (Languages is { } languages) languages.Changed += OnLanguageChanged;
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

    // another language: the texts and formats of the widget follow at once
    private void OnLanguageChanged() => _ = InvokeAsync(StateHasChanged);

    public virtual async ValueTask DisposeAsync()
    {
        _disposed = true;
        Session.Changed -= OnSessionChanged;
        if (_languages is { } languages) languages.Changed -= OnLanguageChanged;
        foreach (var subscription in _realtime.ToList()) await subscription.DisposeAsync();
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

    // leaves the widget's list when disposed, so a widget that subscribes again after each sign-in does not collect ended ones
    private sealed class Owned(IAsyncDisposable inner, List<IAsyncDisposable> list) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            list.Remove(this);
            return inner.DisposeAsync();
        }
    }
}
