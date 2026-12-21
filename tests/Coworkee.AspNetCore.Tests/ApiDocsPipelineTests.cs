using System.Net;
using System.Net.Http.Json;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Core.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AspNetCore.Tests;

public sealed class ApiDocsPipelineTests
{
    private const string AllUis = "swagger,scalar,redoc";

    private static readonly string[] Pages = ["/swagger/index.html", "/scalar/", "/redoc/index.html", "/api-docs", "/api/v1/api-docs"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Docs_off_in_production_answer_404_for_every_ui_and_the_entry()
    {
        await using var app = await StartAsync("Production", new() { ["Uis"] = AllUis }, publicDocs: true);
        var client = app.GetTestClient();

        foreach (var path in Pages.Append("/openapi/v1.json").Append("/api-docs/docs.js"))
        {
            (await client.GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }
    }

    [Fact]
    public async Task Without_configuration_an_app_keeps_swagger_only_and_signed_out_visitors_are_refused()
    {
        await using var app = await StartAsync("Development", []);
        var client = app.GetTestClient();

        (await client.GetAsync("/swagger/index.html", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api-docs", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/v1/api-docs", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/scalar/", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/redoc/index.html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/openapi/v1.json", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Public_docs_open_every_ui_to_visitors_who_are_not_signed_in_without_a_session()
    {
        await using var app = await StartAsync("Production", new() { ["Enabled"] = "true", ["Uis"] = AllUis }, publicDocs: true);
        var client = app.GetTestClient();

        foreach (var path in Pages.Where(p => p != "/api-docs"))
        {
            (await client.GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK, path);
        }

        (await client.GetFromJsonAsync<ApiDocsDto>("/api/v1/api-docs", Ct))!.Url.ShouldBe("/swagger");
        var script = await client.GetAsync("/api-docs/docs.js", Ct);
        script.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await script.Content.ReadAsStringAsync(Ct)).ShouldStartWith("window.coworkeeSession = false;");
        // the try-it of Swagger UI and Scalar sends cookies only for a signed-in visitor
        Interceptor(await client.GetStringAsync("/swagger/index.js", Ct)).ShouldContain("if (window.coworkeeSession) { request.headers['X-CSRF'] = '1'; } else { request.credentials = 'omit'; }");
        var scalar = await client.GetStringAsync("/api-docs/scalar.js", Ct);
        scalar.ShouldContain("credentials: window.coworkeeSession ? 'same-origin' : 'omit'");
        System.Text.RegularExpressions.Regex.IsMatch(scalar, @"if \(window\.coworkeeSession\) \{\s+headers\.set\('X-CSRF', '1'\);\s+\}").ShouldBeTrue();
    }

    [Fact]
    public async Task Scalar_brings_a_content_security_policy_with_the_nonce_of_its_inline_script()
    {
        await using var app = await StartAsync("Development", new() { ["Uis"] = "scalar" }, publicDocs: true);

        var page = await app.GetTestClient().GetAsync("/scalar/", Ct);

        var html = await page.Content.ReadAsStringAsync(Ct);
        var nonce = System.Text.RegularExpressions.Regex.Match(html, "nonce=\"([^\"]+)\"").Groups[1].Value;
        nonce.ShouldNotBeEmpty();
        page.Headers.GetValues("Content-Security-Policy").Single().ShouldContain($"script-src 'self' 'nonce-{nonce}'");
        html.ShouldContain("/api-docs/docs.js");
        html.ShouldContain("'api-docs/scalar.js'");
        html.ShouldNotContain("proxy.scalar.com");
    }

    [Fact]
    public async Task The_entry_leads_to_the_configured_default_ui()
    {
        await using var app = await StartAsync("Development", new() { ["Uis:0"] = "scalar", ["Uis:1"] = "redoc", ["DefaultUi"] = "Redoc" }, publicDocs: true);
        var client = app.GetTestClient();

        var docs = await client.GetFromJsonAsync<ApiDocsDto>("/api/v1/api-docs", Ct);
        (docs!.Url, docs.Portal).ShouldBe(("/redoc", false));
        var entry = await client.GetAsync("/api-docs", Ct);
        entry.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        entry.Headers.Location!.OriginalString.ShouldBe("/redoc");
        (await client.GetAsync("/swagger/index.html", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task With_the_portal_the_entry_leads_to_it_and_the_client_learns_the_uis_and_versions()
    {
        await using var app = await StartAsync("Development", new() { ["Uis"] = "scalar,swagger", ["Portal"] = "true" }, publicDocs: true, version2: true, pathBase: "/base");
        var client = app.GetTestClient();

        (await client.GetAsync("/base/api-docs", Ct)).Headers.Location!.OriginalString.ShouldBe("/base/developer");
        // AirWorks has no portal page: it asks for the reference itself
        (await client.GetAsync("/base/api-docs?reference", Ct)).Headers.Location!.OriginalString.ShouldBe("/base/scalar");
        var docs = await client.GetFromJsonAsync<ApiDocsDto>("/base/api/v1/api-docs", Ct);
        docs.ShouldBe(new ApiDocsDto("/scalar", docs!.Uis, docs.Versions, Portal: true));
        docs.Uis.ShouldBe(["scalar", "swagger"]);
        docs.Versions.ShouldBe([1, 2]);
    }

    [Fact]
    public async Task The_portal_frames_swagger_ui_and_redoc_in_its_colour_mode()
    {
        await using var app = await StartAsync("Development", [], publicDocs: true);

        var script = await app.GetTestClient().GetStringAsync("/api-docs/docs.js", Ct);

        script.ShouldContain("asked = new URLSearchParams(location.search).get('theme')");
        script.ShouldContain("let dark = asked ? asked === 'dark' :");
    }

    [Fact]
    public async Task Only_the_asked_mode_counts_not_the_dark_mode_swagger_ui_and_scalar_take_from_the_system()
    {
        await using var app = await StartAsync("Development", new() { ["Uis"] = AllUis }, publicDocs: true);
        var client = app.GetTestClient();

        // Swagger UI 5 adds html.dark-mode when the system prefers dark; under the invert filter that turned the page light again
        (await client.GetStringAsync("/api-docs/docs.js", Ct)).ShouldContain("new MutationObserver(() => root.classList.contains('dark-mode') && root.classList.remove('dark-mode'))");
        (await client.GetStringAsync("/swagger/index.html", Ct)).ShouldContain(".swagger-ui .topbar .dark-mode-toggle { display: none; }");
        // Scalar starts in the system's mode or its stored one: ?theme holds it
        var scalar = await client.GetStringAsync("/api-docs/scalar.js", Ct);
        scalar.ShouldContain("const theme = new URLSearchParams(location.search).get('theme');");
        scalar.ShouldContain("{ forceDarkModeState: theme, hideDarkModeToggle: true }");
    }

    [Fact]
    public async Task Redoc_changes_its_colour_mode_by_loading_again_and_draws_every_chevron_light_in_the_dark()
    {
        await using var app = await StartAsync("Development", new() { ["Uis"] = "redoc" }, publicDocs: true);
        var client = app.GetTestClient();

        var script = await client.GetStringAsync("/api-docs/docs.js", Ct);
        // checked in Chromium: Redoc cannot unmount (Redoc.destroy makes a new React root), a second init kept the first one running behind a detached node
        script.ShouldNotContain("replaceWith");
        script.Split("Redoc.init(").Length.ShouldBe(2);
        script.ShouldContain("location.replace(url.href);");
        script.ShouldContain("url.searchParams.set('theme', dark ? 'dark' : 'light');");
        // the chevron of "Authorizations" has no colour of Redoc's theme
        (await client.GetStringAsync("/redoc/index.html", Ct)).ShouldContain("html.redoc-dark h5 + svg polygon { fill: #a8abb0; }");
    }

    [Fact]
    public async Task Every_ui_lists_every_version_document()
    {
        await using var app = await StartAsync("Development", new() { ["Uis"] = AllUis }, publicDocs: true, version2: true);
        var client = app.GetTestClient();

        var swagger = await client.GetStringAsync("/swagger/index.js", Ct);
        swagger.ShouldContain("/openapi/v1.json");
        swagger.ShouldContain("/openapi/v2.json");
        var scalar = await client.GetStringAsync("/scalar/", Ct);
        scalar.ShouldContain("""{"title":"v1","url":"openapi/v1.json"},{"title":"v2","url":"openapi/v2.json"}""");
        (await client.GetStringAsync("/redoc/index.html", Ct)).ShouldContain("<script src=\"../api-docs/docs.js\" data-theme data-redoc=\"../openapi/v1.json\" data-versions=\"1,2\">");
        var redoc = await client.GetStringAsync("/redoc/v2/index.html", Ct);
        redoc.ShouldContain("<script src=\"../../api-docs/docs.js\" data-theme data-redoc=\"../../openapi/v2.json\" data-versions=\"1,2\">");
        redoc.ShouldNotContain("fonts.googleapis.com");
    }

    [Fact]
    public async Task Under_a_path_base_the_entry_and_the_pages_stay_inside_it()
    {
        await using var app = await StartAsync("Development", new() { ["Uis"] = "swagger,scalar" }, publicDocs: true, pathBase: "/base");
        var client = app.GetTestClient();

        (await client.GetAsync("/base/api-docs", Ct)).Headers.Location!.OriginalString.ShouldBe("/base/swagger");
        (await client.GetStringAsync("/base/swagger/index.html", Ct)).ShouldContain("<script src=\"../api-docs/docs.js\" data-theme>");
        (await client.GetStringAsync("/base/swagger/index.js", Ct)).ShouldContain("\"../openapi/v1.json\"");
        (await client.GetStringAsync("/base/scalar/", Ct)).ShouldContain("<script src=\"../api-docs/docs.js\"></script>");
        var document = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync("/base/openapi/v1.json", Ct)).RootElement;
        document.GetProperty("servers").EnumerateArray().Select(s => s.GetProperty("url").GetString()).ShouldBe(["/base"]);
    }

    [Theory]
    [InlineData(null, "/base")]
    [InlineData("/app", "/app")]
    [InlineData("/app/", "/app")]
    [InlineData("//evil.test", "/base")]
    [InlineData("https://evil.test", "/base")]
    [InlineData("/a,/b", "/base")]
    public async Task Behind_a_web_host_under_a_path_base_the_document_names_the_path_the_browser_calls(string? forwardedPrefix, string server)
    {
        // Swagger UI's try-it sent its requests to the page origin with the API's path: the web host's sub-path (/app) was missing
        await using var app = await StartAsync("Development", new() { ["Uis"] = "swagger" }, publicDocs: true, pathBase: "/base");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/base/openapi/v1.json");
        if (forwardedPrefix is not null)
        {
            request.Headers.Add("X-Forwarded-Prefix", forwardedPrefix);
        }

        var response = await app.GetTestClient().SendAsync(request, Ct);

        var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
        document.GetProperty("servers").EnumerateArray().Select(s => s.GetProperty("url").GetString()).ShouldBe([server]);
    }

    [Fact]
    public async Task The_document_offers_a_token_or_an_api_key()
    {
        await using var app = await StartAsync("Development", []);

        var document = System.Text.Json.JsonDocument.Parse(await app.GetTestClient().GetStringAsync("/openapi/v1.json", Ct)).RootElement;

        var key = document.GetProperty("components").GetProperty("securitySchemes").GetProperty("ApiKey");
        (key.GetProperty("type").GetString(), key.GetProperty("in").GetString(), key.GetProperty("name").GetString()).ShouldBe(("apiKey", "header", "X-Api-Key"));
        document.GetProperty("security").EnumerateArray().Select(r => r.EnumerateObject().Single().Name).ShouldBe(["Bearer", "ApiKey"]);
        // no API host in the servers: the reference UIs stay on the page's origin
        document.GetProperty("servers").EnumerateArray().Select(s => s.GetProperty("url").GetString()).ShouldBe(["/"]);
    }

    [Theory]
    [InlineData("swagger,graphiql", null)]
    [InlineData("swagger", "redoc")]
    public async Task An_unknown_or_unlisted_ui_stops_the_start(string uis, string? defaultUi)
    {
        var start = () => StartAsync("Development", new() { ["Uis"] = uis, ["DefaultUi"] = defaultUi });

        (await start.ShouldThrowAsync<InvalidOperationException>()).Message.ShouldContain(ApiDocsOptions.Section);
    }

    // the UI embeds the interceptors as a JSON object literal
    private static string Interceptor(string script) => System.Text.Json.JsonDocument
        .Parse(System.Text.RegularExpressions.Regex.Match(script, @"var interceptors = (\{.*\});").Groups[1].Value)
        .RootElement.GetProperty("RequestInterceptorFunction").GetString()!;

    private static async Task<WebApplication> StartAsync(string environment, Dictionary<string, string?> openApi, bool publicDocs = false, bool version2 = false, string? pathBase = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        foreach (var (key, value) in openApi)
        {
            builder.Configuration[$"{ApiDocsOptions.Section}:{key}"] = value;
        }

        builder.AddCoworkee<DocsModule>();
        if (publicDocs)
        {
            builder.Services.AddSingleton<IApiDocsAccess>(new PublicDocs());
        }

        if (version2)
        {
            builder.Services.AddCoworkeeApiVersion(2);
        }

        var app = builder.Build();
        try
        {
            if (pathBase is not null)
            {
                app.UsePathBase(pathBase);
                app.UseRouting();
            }

            app.UseCoworkee();
            await app.StartAsync(Ct);
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    private sealed class PublicDocs : IApiDocsAccess
    {
        public Task<bool> IsPublicAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class DocsModule : CoworkeeModule, IWebModule
    {
        public void ConfigureApplication(WebApplication app) => app.MapCoworkeeApi("/api/v2/things").MapGet("/", () => "two");
    }
}
