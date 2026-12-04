using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Settings.Midway;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.Tests;

/// <summary>
/// Midway of the app host: the setting exists only while it is wired, switches the clients' proxy at runtime, and a proxied handler accepts Midway's
/// certificates only when they chain to the CA of that Midway.
/// </summary>
public sealed class MidwayRoutingTests(SettingsApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public async ValueTask DisposeAsync()
    {
        await SetAsync(app.As(_setup.AdminUserId, _setup.TenantId), false);
        await RefreshAsync(app.App.Services.GetRequiredService<MidwayRouting>());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IOptions<CoworkeeMidwayOptions> Wired(string proxy = "http://midway:9000", bool routeByDefault = false) =>
        Options.Create(new CoworkeeMidwayOptions { Url = "http://midway:8080", ProxyUrl = proxy, CaptureUrl = "http://midway:9001", RouteOutgoingRequests = routeByDefault });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void The_setting_exists_only_while_midway_is_wired_and_takes_its_default_from_the_code(bool wired, bool routeByDefault)
    {
        var context = new SettingDefinitionContext();

        new MidwaySettingDefinitions(wired ? Wired(routeByDefault: routeByDefault) : Options.Create(new CoworkeeMidwayOptions { RouteOutgoingRequests = routeByDefault })).Define(context);

        var setting = context.Definitions.SingleOrDefault(d => d.Name == MidwaySettings.RouteOutgoingRequests);
        if (!wired)
        {
            setting.ShouldBeNull();
            return;
        }

        setting!.DefaultValue.ShouldBe(routeByDefault ? "true" : "false");
        setting.Scopes.ShouldBe([SettingScope.Global]);
        setting.Description!.ShouldContain("personal data");
    }

    [Fact]
    public async Task Administrators_of_the_system_tenant_see_and_switch_the_setting_others_get_403()
    {
        var admin = app.As(_setup.AdminUserId, _setup.TenantId);
        var groups = await admin.GetFromJsonAsync<SettingGroupDto[]>("/api/v1/settings/definitions", Ct);
        groups!.Single(g => g.Name == MidwaySettings.Group).Settings.Single().Name.ShouldBe(MidwaySettings.RouteOutgoingRequests);

        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        (await SetAsync(app.As(otherAdmin, otherTenant), true)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var routing = app.App.Services.GetRequiredService<MidwayRouting>();
        await RefreshAsync(routing);
        routing.IsActive.ShouldBeFalse();

        (await SetAsync(admin, true)).EnsureSuccessStatusCode();
        await RefreshAsync(routing);
        routing.IsActive.ShouldBeTrue();
        routing.Routes(new Uri("https://api.example.com/orders")).ShouldBeTrue();

        (await SetAsync(admin, false)).EnsureSuccessStatusCode();
        await RefreshAsync(routing);
        routing.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Calls_leave_the_system_through_midway_while_the_setting_is_on_and_directly_after_it_is_switched_off()
    {
        using var proxy = new FakeProxy();
        var routing = new MidwayRouting(Wired(proxy.Url), NullLogger<MidwayRouting>.Instance) { DownloadCa = (_, _) => Task.FromResult(Ca.Pem) };
        var services = new ServiceCollection();
        services.AddSingleton(routing);
        services.AddSingleton<Microsoft.Extensions.Http.IHttpMessageHandlerBuilderFilter, MidwayHandlerFilter>();
        services.AddHttpClient("partner");
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("partner");

        await routing.RefreshAsync(new FixedSetting(true), Ct);
        (await client.GetStringAsync("http://partner.example.invalid/orders?id=1", Ct)).ShouldBe("proxied");
        proxy.Requests.ShouldHaveSingleItem().ShouldBe("GET http://partner.example.invalid/orders?id=1 HTTP/1.1");

        // the same client, no restart: straight to the (unresolvable) host, Midway sees nothing
        await routing.RefreshAsync(new FixedSetting(false), Ct);
        await Should.ThrowAsync<HttpRequestException>(() => client.GetStringAsync("http://partner.example.invalid/orders?id=2", Ct));
        proxy.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Calls_inside_the_system_and_to_midway_itself_never_go_through_it()
    {
        var routing = new MidwayRouting(Wired(), NullLogger<MidwayRouting>.Instance) { DownloadCa = (_, _) => Task.FromResult(Ca.Pem) };
        routing.Routes(new Uri("https://api.example.com")).ShouldBeFalse("off by default");

        await routing.RefreshAsync(new FixedSetting(true), Ct);

        routing.Routes(new Uri("https://api.example.com")).ShouldBeTrue();
        foreach (var inside in new[] { "http://localhost:5000", "http://127.0.0.1:5000", "http://demo-api:8080", "https://demo-api.internal.nicefield.westeurope.azurecontainerapps.io", "http://api.svc.cluster.local", "http://midway:9001/webhooks" })
        {
            routing.Routes(new Uri(inside)).ShouldBeFalse(inside);
        }

        routing.IsProxy("midway", 9000).ShouldBeTrue();
        routing.IsProxy("midway", 9001).ShouldBeFalse();
        routing.IsProxy("other", 9000).ShouldBeFalse();
    }

    [Fact]
    public async Task A_certificate_is_accepted_only_while_routing_and_only_when_it_chains_to_the_ca_of_this_midway()
    {
        var routing = new MidwayRouting(Wired(), NullLogger<MidwayRouting>.Instance) { DownloadCa = (_, _) => Task.FromResult(Ca.Pem) };
        using var leaf = Ca.Issue("api.example.com");
        using var rogue = new TestCa("Rogue CA");
        using var foreign = rogue.Issue("api.example.com");

        routing.Accepts(leaf, SslPolicyErrors.RemoteCertificateChainErrors).ShouldBeFalse("not routing");

        await routing.RefreshAsync(new FixedSetting(true), Ct);

        routing.Accepts(leaf, SslPolicyErrors.RemoteCertificateChainErrors).ShouldBeTrue();
        routing.Accepts(foreign, SslPolicyErrors.RemoteCertificateChainErrors).ShouldBeFalse("another CA");
        routing.Accepts(leaf, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch).ShouldBeFalse("name mismatch");
        routing.Accepts(leaf, SslPolicyErrors.None).ShouldBeFalse("the normal check decides without errors");

        await routing.RefreshAsync(new FixedSetting(false), Ct);
        routing.Accepts(leaf, SslPolicyErrors.RemoteCertificateChainErrors).ShouldBeFalse("switched off");
    }

    [Fact]
    public async Task Without_the_ca_of_midway_nothing_is_accepted_and_the_clients_keep_their_own_check()
    {
        var routing = new MidwayRouting(Wired(), NullLogger<MidwayRouting>.Instance) { DownloadCa = (_, _) => throw new HttpRequestException("down") };
        using var leaf = Ca.Issue("api.example.com");
        await routing.RefreshAsync(new FixedSetting(true), Ct);

        routing.IsActive.ShouldBeTrue();
        routing.Accepts(leaf, SslPolicyErrors.RemoteCertificateChainErrors).ShouldBeFalse();

        // a client's own check still runs first
        using var handler = new SocketsHttpHandler();
        handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        routing.Attach(handler);
        handler.SslOptions.RemoteCertificateValidationCallback!(new object(), leaf, null, SslPolicyErrors.RemoteCertificateChainErrors).ShouldBeTrue();
        handler.UseProxy.ShouldBeTrue();
        handler.Proxy!.GetProxy(new Uri("https://api.example.com")).ShouldBe(new Uri("http://midway:9000"));
    }

    private static readonly TestCa Ca = new("Midway Development CA");

    private async Task RefreshAsync(MidwayRouting routing)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        await routing.RefreshAsync(scope.ServiceProvider.GetRequiredService<ISettingProvider>(), Ct);
    }

    private static Task<HttpResponseMessage> SetAsync(HttpClient client, bool on) =>
        client.PutAsJsonAsync("/api/v1/settings/global",
            new SetSettingsRequest(new Dictionary<string, string?> { [MidwaySettings.RouteOutgoingRequests] = on ? "true" : "false" }), Ct);

    private sealed class FixedSetting(bool on) : ISettingProvider
    {
        public Task<string?> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult<string?>(on ? "true" : "false");

        public Task<T> GetAsync<T>(string name, CancellationToken cancellationToken = default) => Task.FromResult((T)(object)on);

        public Task<string?> GetForScopeAsync(string name, SettingScope scope, bool storedOnly = false, CancellationToken cancellationToken = default) => GetAsync(name, cancellationToken);

        public Task<IReadOnlyDictionary<string, string?>> GetClientValuesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(new Dictionary<string, string?>());
    }

    /// <summary>A certificate authority like Midway's and the certificates it issues.</summary>
    private sealed class TestCa : IDisposable
    {
        private readonly X509Certificate2 _ca;

        public TestCa(string name)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            _ca = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        }

        public string Pem => _ca.ExportCertificatePem();

        public X509Certificate2 Issue(string host)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest($"CN={host}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(host);
            request.CertificateExtensions.Add(names.Build());
            return request.Create(_ca, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(30), RandomNumberGenerator.GetBytes(8));
        }

        public void Dispose() => _ca.Dispose();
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

                    Requests.Add(head.ToString().Split("\r\n")[0]);
                    await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 7\r\nConnection: close\r\n\r\nproxied"u8.ToArray());
                }
            });
        }

        public List<string> Requests { get; } = [];

        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public void Dispose() => _listener.Stop();
    }
}
