using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Forwarder;

namespace Coworkee.Bff.Tests;

public sealed class ForwardingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_bff_appends_the_client_to_x_forwarded_for()
    {
        var api = new Api();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:Bff:Authority"] = "https://auth.test",
            ["Coworkee:Bff:ClientId"] = "web",
            ["Coworkee:Bff:ApiAddress"] = "http://api.test",
            ["Coworkee:Bff:AuthorizationEndpoint"] = "https://auth.test/connect/authorize",
        });
        builder.AddCoworkeeBff();
        builder.Services.AddSingleton<IForwarderHttpClientFactory>(new StubClients(api));
        await using var app = builder.Build();
        // the test server has no peer address of its own: this is the client a proxy in front would have seen
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
            return next(context);
        });
        app.MapCoworkeeBff();
        await app.StartAsync(Ct);

        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/things");
        request.Headers.Add("X-Forwarded-For", "198.51.100.1");
        request.Headers.Add("X-Forwarded-Host", "spoofed.example");
        request.Headers.Add("X-Forwarded-Proto", "spoofed");
        request.Headers.Add("X-Forwarded-Prefix", "/spoofed");
        request.Headers.Host = "public.example";
        await client.SendAsync(request, Ct);

        api.ForwardedFor.ShouldBe("198.51.100.1,203.0.113.7");
        api.ForwardedHost.ShouldBe("public.example");
        api.ForwardedProto.ShouldBe("http");
        api.ForwardedPrefix.ShouldBeNull(); // the app has no path base, so the client's prefix is dropped, not passed on
    }

    private sealed class Api : HttpMessageHandler
    {
        public string? ForwardedFor { get; private set; }

        public string? ForwardedHost { get; private set; }

        public string? ForwardedProto { get; private set; }

        public string? ForwardedPrefix { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ForwardedFor = request.Headers.TryGetValues("X-Forwarded-For", out var f) ? string.Join(",", f) : null;
            ForwardedHost = request.Headers.TryGetValues("X-Forwarded-Host", out var h) ? string.Join(",", h) : null;
            ForwardedProto = request.Headers.TryGetValues("X-Forwarded-Proto", out var p) ? string.Join(",", p) : null;
            ForwardedPrefix = request.Headers.TryGetValues("X-Forwarded-Prefix", out var x) ? string.Join(",", x) : null;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class StubClients(HttpMessageHandler handler) : IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(handler, disposeHandler: false);
    }
}
