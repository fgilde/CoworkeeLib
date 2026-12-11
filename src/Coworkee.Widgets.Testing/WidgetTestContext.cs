using System.Text.Json;
using Bunit;
using Coworkee.Contracts.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;

namespace Coworkee.Widgets.Testing;

/// <summary>
/// bUnit context for widgets: a fake sign-in, the page's key or none (<see cref="Anonymous"/>), the widget's API client (<see cref="Api"/>),
/// recorded events (<see cref="Emitted"/>), events from the page or other widgets (<see cref="PublishAsync{TEvent}"/>) and realtime messages
/// (<see cref="PushAsync"/>), the languages switched on (<see cref="Languages"/>) and the switches to another one (<see cref="CultureSwitches"/>).
/// Set <see cref="Api"/>, <see cref="Anonymous"/>, <see cref="Culture"/> and <see cref="Theme"/> before the first <c>Render</c>: a widget keeps the
/// client and the config it got.
/// </summary>
public sealed class WidgetTestContext : BunitContext
{
    private readonly FakeSession _session = new();
    private readonly FakeRealtime _realtime;
    private readonly FakeLanguages _languages;
    private HttpClient? _api;

    public WidgetTestContext(Action<WidgetRegistry>? register = null)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _realtime = new FakeRealtime(_session);
        _languages = new FakeLanguages(this);
        Services.AddMudServices();
        Services.AddCoworkeeWidgetComponents(register ?? (_ => { }));
        Services.AddSingleton<IWidgetSession>(_session);
        Services.AddSingleton<IWidgetRealtime>(_realtime);
        Services.AddSingleton<IWidgetLanguages>(_languages);
        Services.AddTransient(_ => new WidgetConfig("http://localhost/", Anonymous ? null : "pk_test", Culture, Theme));
        Services.AddSingleton<IHttpClientFactory>(new ClientFactory(() => _api ??= new HttpClient(new NotFound()) { BaseAddress = new Uri("http://localhost/") }));
    }

    /// <summary>The widget's <c>Api</c>; without one every call answers 404. Set it before the first <c>Render</c>.</summary>
    public HttpClient? Api { set => _api = value; }

    /// <summary>The page's <c>data-culture</c> (default <c>en</c>).</summary>
    public string Culture { get; set; } = "en";

    /// <summary>The languages switched on in the app (default English and German); <c>cw-language-switch</c> offers them.</summary>
    public IReadOnlyList<LanguageDto> Languages { get; set; } =
        [new(null, "en", "English", true, true), new(null, "de", "Deutsch", true, false)];

    /// <summary>The cultures the widgets switched to, in order (<see cref="IWidgetLanguages.UseAsync"/>); each one renders the widgets again.</summary>
    public IReadOnlyList<string> CultureSwitches => _languages.Switches;

    /// <summary>The page's <c>data-theme</c> (default <c>light</c>).</summary>
    public string Theme { get; set; } = "light";

    /// <summary>The realtime topics the widgets follow; only signed-in widgets get any and signing out ends them, as with the real hub.</summary>
    public IReadOnlyList<string> RealtimeSubscriptions => _realtime.All.Select(s => s.Topic).ToList();

    /// <summary>No key (the default); false gives the widgets a publishable key.</summary>
    public bool Anonymous { get; set; } = true;

    /// <summary>The events the widgets emitted, in order.</summary>
    public IReadOnlyList<(string Name, string? Group, JsonElement Detail)> Emitted =>
        JSInterop.Invocations["cw._emit"].Select(i => ((string)i.Arguments[1]!, (string?)i.Arguments[2], (JsonElement)i.Arguments[3]!)).ToList();

    /// <summary>How often a widget asked to sign in.</summary>
    public int LoginRequests => _session.LoginRequests;

    public int LogoutRequests => _session.LogoutRequests;

    /// <summary>Signs in as <paramref name="name"/>: an open sign-in request returns true and the widgets render again.</summary>
    public void CompleteLogin(string name, string token) => _session.Complete(name, token);

    /// <summary>The open sign-in request returns false (the user closed the popup or denied).</summary>
    public void RefuseLogin() => _session.Refuse();

    /// <summary>Sends <paramref name="e"/> to the widgets of <paramref name="group"/> that listen to it, as the page or another widget would.</summary>
    public async Task PublishAsync<TEvent>(TEvent e, string? group = null)
    {
        var name = WidgetEventName.Of(typeof(TEvent));
        var detail = JsonSerializer.SerializeToElement(e, Services.GetRequiredService<WidgetRegistry>().JsonOptions.GetTypeInfo(typeof(TEvent)));
        foreach (var subscription in JSInterop.Invocations["cw._on"].ToList())
        {
            if ((string?)subscription.Arguments[1] != name || ((string?)subscription.Arguments[2] ?? "default") != (group ?? "default")) continue;
            CoworkeeWidget widget;
            try
            {
                widget = ((DotNetObjectReference<CoworkeeWidget>)subscription.Arguments[0]!).Value;
            }
            catch (ObjectDisposedException)
            {
                continue; // the widget is gone
            }

            await widget.OnBusEvent(name, detail);
        }
    }

    /// <summary>Sends a realtime message on <paramref name="topic"/> to the widgets that follow it, as the app's hub would after a change.</summary>
    public async Task PushAsync(string topic)
    {
        foreach (var subscription in _realtime.All.Where(s => s.Topic == topic).ToList())
            await subscription.Changed();
    }

    // like the loader's realtime: nothing without a sign-in, and signing out ends every subscription
    private sealed class FakeRealtime : IWidgetRealtime
    {
        private readonly FakeSession _session;

        public FakeRealtime(FakeSession session)
        {
            _session = session;
            session.Changed += () =>
            {
                if (!session.IsSignedIn) All.Clear();
            };
        }

        public List<Subscription> All { get; } = [];

        public Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed)
        {
            if (!_session.IsSignedIn) return Task.FromResult<IAsyncDisposable?>(null);
            var subscription = new Subscription(topic, changed, All);
            All.Add(subscription);
            return Task.FromResult<IAsyncDisposable?>(subscription);
        }
    }

    private sealed class Subscription(string topic, Func<Task> changed, List<Subscription> all) : IAsyncDisposable
    {
        public string Topic => topic;

        public Func<Task> Changed => changed;

        public ValueTask DisposeAsync()
        {
            all.Remove(this);
            return ValueTask.CompletedTask;
        }
    }

    // like the loader: the page's culture until a widget switches, then every widget renders again
    private sealed class FakeLanguages(WidgetTestContext context) : IWidgetLanguages
    {
        private string? _switched;

        public List<string> Switches { get; } = [];

        public IReadOnlyList<LanguageDto> Languages => context.Languages;

        public string Culture => _switched ?? context.Culture;

        public event Action? Changed;

        public Task UseAsync(string culture)
        {
            Switches.Add(culture);
            _switched = culture;
            Changed?.Invoke();
            return Task.CompletedTask;
        }
    }

    private sealed class ClientFactory(Func<HttpClient> client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client();
    }

    private sealed class NotFound : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { RequestMessage = request });
    }

    private sealed class FakeSession : IWidgetSession
    {
        private TaskCompletionSource<bool>? _login;

        public string? AccessToken { get; private set; }

        public bool IsSignedIn => AccessToken is not null;

        public string? UserName { get; private set; }

        public bool KeyRefused { get; private set; }

        public int LoginRequests { get; private set; }

        public int LogoutRequests { get; private set; }

        public event Action? Changed;

        public void RefuseKey()
        {
            KeyRefused = true;
            Changed?.Invoke();
        }

        public Task<bool> LoginAsync(bool silent = false)
        {
            LoginRequests++;
            _login = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _login.Task;
        }

        public Task LogoutAsync()
        {
            LogoutRequests++;
            AccessToken = UserName = null;
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        public void Complete(string name, string token)
        {
            (UserName, AccessToken) = (name, token);
            Changed?.Invoke();
            _login?.TrySetResult(true);
        }

        public void Refuse() => _login?.TrySetResult(false);
    }
}
