using System.Net;
using System.Net.Sockets;
using System.Text;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Modularity;
using Coworkee.Settings;
using Coworkee.Settings.Midway;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks.Tests;

/// <summary>Midway of the app host and the network protection of the webhooks: exactly its capture listener and, while routing, its forward proxy are let through.</summary>
public sealed class WebhookMidwayTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ServiceProvider Webhooks(bool midway, string capture = "http://midway:9001")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(midway
            ? new Dictionary<string, string?> { ["Coworkee:Midway:Url"] = "http://midway:8080", ["Coworkee:Midway:ProxyUrl"] = "http://midway:9000", ["Coworkee:Midway:CaptureUrl"] = capture }
            : []).Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration);
        new CoworkeeWebhooksModule().ConfigureServices(new ModuleServiceContext(services, configuration));
        return services.BuildServiceProvider();
    }

    [Fact]
    public void The_capture_listener_of_midway_is_a_trusted_test_target_and_nothing_else_of_it()
    {
        using var provider = Webhooks(midway: true);
        var options = provider.GetRequiredService<IOptions<WebhookOptions>>();
        var guard = new WebhookUrlGuard(options);

        options.Value.TrustedUrls.ShouldBe(["http://midway:9001/"]);
        WebhookMidway.CaptureUrl(provider).ShouldBe("http://midway:9001/webhooks");
        guard.Check("http://midway:9001/webhooks").ShouldBeNull();
        guard.Check("http://midway:9000/webhooks").ShouldNotBeNull("the forward proxy");
        guard.Check("http://midway:8080/api/exchanges").ShouldNotBeNull("the API");
        guard.Check("http://other:9001/webhooks").ShouldNotBeNull();
    }

    [Fact]
    public void The_capture_path_on_the_port_of_midways_ui_is_trusted_but_not_the_ui_and_api_beside_it()
    {
        using var provider = Webhooks(midway: true, capture: "http://midway:8080/capture/capture");
        var options = provider.GetRequiredService<IOptions<WebhookOptions>>();
        var guard = new WebhookUrlGuard(options);

        options.Value.TrustedUrls.ShouldBe(["http://midway:8080/capture/capture/"]);
        WebhookMidway.CaptureUrl(provider).ShouldBe("http://midway:8080/capture/capture/webhooks");
        guard.Check("http://midway:8080/capture/capture/webhooks").ShouldBeNull();
        guard.Check("http://midway:8080/api/exchanges").ShouldNotBeNull("the API");
        guard.Check("http://midway:8080/capture/capturex/webhooks").ShouldNotBeNull("another listener's name");
    }

    [Fact]
    public void Without_midway_nothing_is_trusted_and_the_dialog_offers_no_capture_target()
    {
        using var provider = Webhooks(midway: false);

        provider.GetRequiredService<IOptions<WebhookOptions>>().Value.TrustedUrls.ShouldBeEmpty();
        WebhookMidway.CaptureUrl(provider).ShouldBeNull();
    }

    [Fact]
    public async Task While_routing_a_delivery_connects_to_the_forward_proxy_only_for_a_destination_the_guard_allows()
    {
        using var proxy = new FakeProxy();
        // nothing listens at the API: the CA download fails fast and only HTTPS would need it
        var routing = new MidwayRouting(Options.Create(new CoworkeeMidwayOptions { Url = "http://127.0.0.1:1", ProxyUrl = proxy.Url }), NullLogger<MidwayRouting>.Instance);
        var guard = new WebhookUrlGuard(Options.Create(new WebhookOptions { RequireHttps = false }), routing);
        using var handler = new SocketsHttpHandler { ConnectCallback = (context, ct) => guard.ConnectAsync(context, allowPrivate: false, ct), UseProxy = false };
        routing.Attach(handler);
        using var client = new HttpClient(handler);

        // off: the handler connects to the destination itself, the proxy's loopback address is refused like any other
        (await Should.ThrowAsync<HttpRequestException>(() => client.GetStringAsync($"{proxy.Url}/hook", Ct))).InnerException.ShouldBeOfType<WebhookBlockedException>();

        await routing.RefreshAsync(new FixedSetting(true), Ct);
        (await client.GetStringAsync("http://93.184.216.34/hook", Ct)).ShouldBe("proxied");
        proxy.Requests.ShouldHaveSingleItem().ShouldBe("GET http://93.184.216.34/hook HTTP/1.1");
        // a private destination stays refused although the connection would go to the proxy
        (await Should.ThrowAsync<HttpRequestException>(() => client.GetStringAsync("http://10.0.0.5/hook", Ct))).InnerException.ShouldBeOfType<WebhookBlockedException>();
        proxy.Requests.Count.ShouldBe(1);

        // https opens a tunnel: a CONNECT to the proxy that names the destination in its Host header, checked the same way
        await Should.ThrowAsync<HttpRequestException>(() => client.GetStringAsync("https://93.184.216.34/hook", Ct)); // the fake proxy speaks no TLS
        proxy.Requests.Last().ShouldBe("CONNECT 93.184.216.34:443 HTTP/1.1");
        (await Should.ThrowAsync<HttpRequestException>(() => client.GetStringAsync("https://10.0.0.5/hook", Ct))).InnerException.ShouldBeOfType<WebhookBlockedException>();
        proxy.Requests.Count.ShouldBe(2);
    }

    private sealed class FixedSetting(bool on) : ISettingProvider
    {
        public Task<string?> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult<string?>(on ? "true" : "false");

        public Task<T> GetAsync<T>(string name, CancellationToken cancellationToken = default) => Task.FromResult((T)(object)on);

        public Task<string?> GetForScopeAsync(string name, SettingScope scope, bool storedOnly = false, CancellationToken cancellationToken = default) => GetAsync(name, cancellationToken);

        public Task<IReadOnlyDictionary<string, string?>> GetClientValuesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(new Dictionary<string, string?>());
    }

    /// <summary>A forward proxy that answers every request itself and keeps its request line.</summary>
    private sealed class FakeProxy : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public FakeProxy()
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    using var socket = await _listener.AcceptTcpClientAsync();
                    var stream = socket.GetStream();
                    var head = new StringBuilder();
                    var buffer = new byte[4096];
                    while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                    {
                        var read = await stream.ReadAsync(buffer);
                        if (read == 0)
                        {
                            break;
                        }

                        head.Append(Encoding.ASCII.GetString(buffer, 0, read));
                    }

                    if (head.Length > 0)
                    {
                        Requests.Add(head.ToString().Split("\r\n")[0]);
                        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 7\r\nConnection: close\r\n\r\nproxied"u8.ToArray());
                    }
                }
            });
        }

        public List<string> Requests { get; } = [];

        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public void Dispose() => _listener.Stop();
    }
}
