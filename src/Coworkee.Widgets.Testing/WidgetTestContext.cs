using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;

namespace Coworkee.Widgets.Testing;

/// <summary>
/// bUnit context for widgets: a fake sign-in, the page's key or none (<see cref="Anonymous"/>), the widget's API client (<see cref="Api"/>),
/// recorded events (<see cref="Emitted"/>) and events from the page or other widgets (<see cref="PublishAsync{TEvent}"/>).
/// </summary>
public sealed class WidgetTestContext : BunitContext
{
    private readonly FakeSession _session = new();
    private HttpClient? _api;

    public WidgetTestContext(Action<WidgetRegistry>? register = null)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddCoworkeeWidgetComponents(register ?? (_ => { }));
        Services.AddSingleton<IWidgetSession>(_session);
        Services.AddTransient(_ => new WidgetConfig("http://localhost/", Anonymous ? null : "pk_test", "en", "light"));
        Services.AddSingleton<IHttpClientFactory>(new ClientFactory(() => _api ??= new HttpClient(new NotFound()) { BaseAddress = new Uri("http://localhost/") }));
    }

    /// <summary>The widget's <c>Api</c>; without one every call answers 404.</summary>
    public HttpClient? Api { set => _api = value; }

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
