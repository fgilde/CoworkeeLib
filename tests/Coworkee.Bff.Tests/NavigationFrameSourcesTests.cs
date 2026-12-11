using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Bff.Tests;

/// <summary>The navigation's own links to other sites in the layout are allowed as <c>frame-src</c> of the app's pages.</summary>
public sealed class NavigationFrameSourcesTests
{
    private const string Navigation = """[{"key":"link:1","href":"https://grafana.test/d/1","openMode":"InLayout"},{"key":"link:2","href":"https://status.test"}]""";

    private const string Header = """[{"id":"link:1","placement":"Bar","link":{"title":"Wiki","icon":"x","href":"https://wiki.test/a","openMode":"InLayout"}}]""";

    [Fact]
    public void Sources_join_the_frame_src_of_the_policy_once_and_a_policy_without_one_stays()
    {
        SecurityHeaders.WithFrameSources("default-src 'self'; frame-src 'self' https://a.test; frame-ancestors 'self'", ["https://a.test", "https://b.test"])
            .ShouldBe("default-src 'self'; frame-src 'self' https://a.test https://b.test; frame-ancestors 'self'");
        SecurityHeaders.WithFrameSources("default-src 'none'", ["https://b.test"]).ShouldBe("default-src 'none'");
        SecurityHeaders.WithFrameSources("frame-src 'self'", []).ShouldBe("frame-src 'self'");
    }

    [Fact]
    public async Task A_signed_in_visitor_reads_them_from_the_api_once_for_everyone_and_a_signed_out_one_gets_none()
    {
        var api = new Answering(Navigation, Header);
        await using var app = await StartAsync(api);
        var sources = app.Services.GetRequiredService<NavigationFrameSources>();

        // the navigation's and the app bar's
        (await sources.GetAsync(SignedIn(app))).ShouldBe(["https://grafana.test", "https://wiki.test"]);
        (await sources.GetAsync(SignedIn(app))).ShouldBe(["https://grafana.test", "https://wiki.test"]);
        (await sources.GetAsync(new DefaultHttpContext { RequestServices = app.Services })).ShouldBeEmpty();

        api.Requests.ShouldBe(["http://api.test/api/v1/settings/client"]);
    }

    [Fact]
    public async Task The_pages_of_a_signed_in_visitor_may_frame_them_other_answers_keep_the_policy()
    {
        await using var app = await StartAsync(new Answering(Navigation), web =>
        {
            web.Use((context, next) =>
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada")], "test"));
                return next(context);
            });
            web.MapGet("/page", () => Results.Content("<html></html>", "text/html"));
            web.MapGet("/data", () => Results.Json(new { }));
        });
        var client = app.GetTestClient();

        var page = await client.GetAsync("/page", TestContext.Current.CancellationToken);
        var data = await client.GetAsync("/data", TestContext.Current.CancellationToken);

        page.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem().ShouldContain("https://auth.test https://grafana.test;");
        data.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem().ShouldNotContain("grafana");
    }

    private static HttpContext SignedIn(WebApplication app) => new DefaultHttpContext
    {
        RequestServices = app.Services,
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada")], "test")),
    };

    private static async Task<WebApplication> StartAsync(HttpMessageHandler api, Action<WebApplication>? map = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:Bff:Authority"] = "https://auth.test";
        builder.Configuration["Coworkee:Bff:ApiAddress"] = "http://api.test";
        builder.Configuration["Coworkee:Bff:ClientId"] = "web";
        builder.AddCoworkeeBff();
        builder.Services.AddHttpClient(LoadingScreenSource.Client).ConfigurePrimaryHttpMessageHandler(() => api);
        var app = builder.Build();
        app.UseCoworkeeSecurityHeaders();
        map?.Invoke(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private sealed class Answering(string navigation, string? header = null) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!.ToString());
            }

            var json = JsonSerializer.Serialize(new Dictionary<string, string?> { [NavigationSettings.Items] = navigation, [HeaderSettings.Items] = header }, JsonSerializerOptions.Web);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
