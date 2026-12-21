using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Modularity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.Tests;

/// <summary>The PDF tools of the app host: their permission and <c>/api/v1/pdf-tools</c> exist only while <c>Coworkee:Services</c> lists Stirling.</summary>
public sealed class PdfToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_stirling_an_app_has_neither_the_permission_nor_the_address()
    {
        await using var app = await StartAsync(null);

        app.Services.GetRequiredService<IPermissionDefinitionManager>().Exists(PdfToolsPermissions.Use).ShouldBeFalse();
        (await Client(app, granted: true).GetAsync("/api/v1/pdf-tools", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task With_stirling_users_with_the_permission_are_sent_to_its_sign_in_proxy_and_others_refused()
    {
        await using var app = await StartAsync("https://pdf.example.test");

        app.Services.GetRequiredService<IPermissionDefinitionManager>().Exists(PdfToolsPermissions.Use).ShouldBeTrue();
        var allowed = await Client(app, granted: true).GetAsync("/api/v1/pdf-tools", Ct);
        allowed.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        allowed.Headers.Location!.ShouldBe(new Uri("https://pdf.example.test"));
        (await Client(app, granted: false).GetAsync("/api/v1/pdf-tools", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.GetTestClient().GetAsync("/api/v1/pdf-tools", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Open_names_the_page_of_stirling_that_takes_a_pdf_to_users_with_the_permission_only()
    {
        await using var app = await StartAsync("https://pdf.example.test/");

        var allowed = await Client(app, granted: true).GetFromJsonAsync<PdfToolsPage>("/api/v1/pdf-tools/open", Ct);
        allowed!.Url.ShouldBe("https://pdf.example.test/coworkee-open.html");
        (await Client(app, granted: false).GetAsync("/api/v1/pdf-tools/open", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.GetTestClient().GetAsync("/api/v1/pdf-tools/open", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Without_stirling_there_is_no_open_address_either()
    {
        await using var app = await StartAsync(null);

        (await Client(app, granted: true).GetAsync("/api/v1/pdf-tools/open", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static HttpClient Client(WebApplication app, bool granted)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add(TestAuth.Header, granted ? "granted" : "plain");
        return client;
    }

    private static async Task<WebApplication> StartAsync(string? stirlingUrl)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        if (stirlingUrl is not null)
        {
            builder.Configuration["Coworkee:Services:stirlingpdf-signin:Url"] = stirlingUrl;
        }

        builder.AddCoworkee<EmptyModule>();
        builder.Services.AddAuthentication(TestAuth.Scheme).AddScheme<AuthenticationSchemeOptions, TestAuth>(TestAuth.Scheme, null);
        builder.Services.AddScoped<IPermissionChecker, HeaderPermissions>();
        var app = builder.Build();
        app.UseCoworkee();
        await app.StartAsync(Ct);
        return app;
    }

    [DependsOn(typeof(Coworkee.Application.CoworkeeApplicationModule))]
    private sealed class EmptyModule : CoworkeeModule;

    // signed in when the header is there; "granted" holds every permission
    private sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string Scheme = "test";
        public const string Header = "X-Test-User";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(Request.Headers.TryGetValue(Header, out var user)
                ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user.ToString())], Scheme)), Scheme))
                : AuthenticateResult.NoResult());
    }

    private sealed class HeaderPermissions(Microsoft.AspNetCore.Http.IHttpContextAccessor http) : IPermissionChecker
    {
        private bool Granted => http.HttpContext?.Request.Headers[TestAuth.Header].ToString() == "granted";

        public Task<IReadOnlyCollection<string>> GetGrantedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<string>>(Granted ? [PdfToolsPermissions.Use] : []);

        public Task<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken) => Task.FromResult(Granted);

        public Task<bool> IsGrantedAsync(string permission, string resourceType, Guid resourceId, CancellationToken cancellationToken) => Task.FromResult(Granted);

        public Task<IReadOnlyCollection<Guid>> GetGrantedResourcesAsync(string permission, string resourceType, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<Guid>>([]);
    }
}
