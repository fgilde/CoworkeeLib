using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.ApiDocs;

namespace Coworkee.Identity.Tests;

public sealed class ApiDocsTests(IdentityApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/scalar/")]
    [InlineData("/redoc/index.html")]
    [InlineData("/api-docs/docs.js")]
    [InlineData("/api/v1/api-docs")]
    public async Task Every_reference_ui_requires_the_permission_while_the_document_stays_anonymous(string path)
    {
        await app.ResetAllAsync();
        var setup = await app.SetupAsync();

        (await app.Anonymous().GetAsync("/openapi/v1.json", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await app.Anonymous().GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await app.As(Guid.CreateVersion7(), setup.TenantId).GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.As(setup.AdminUserId, setup.TenantId).GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Signed_in_readers_try_requests_out_with_their_session()
    {
        await app.ResetAllAsync();
        var setup = await app.SetupAsync();
        var admin = app.As(setup.AdminUserId, setup.TenantId);

        (await admin.GetFromJsonAsync<ApiDocsDto>("/api/v1/api-docs", Ct))!.Url.ShouldBe("/swagger");
        (await admin.GetStringAsync("/api-docs/docs.js", Ct)).ShouldStartWith("window.coworkeeSession = true;");
        (await admin.GetStringAsync("/swagger/index.html", Ct)).ShouldContain("<script src=\"../api-docs/docs.js\" data-theme></script>");

        // the UI embeds the interceptors as a JSON object literal: parsed, it must still be the function we wrote
        var script = await admin.GetStringAsync("/swagger/index.js", Ct);
        var json = System.Text.RegularExpressions.Regex.Match(script, @"var interceptors = (\{.*\});").Groups[1].Value;
        var function = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("RequestInterceptorFunction").GetString()!;
        function.ShouldStartWith("function (request) { const url = new URL(request.url, location.href);");
        function.ShouldContain("request.headers['X-CSRF'] = '1';");
        function.ShouldNotContain("\n");
    }

    [Fact]
    public async Task Openapi_document_declares_the_bearer_scheme() =>
        (await app.Anonymous().GetStringAsync("/openapi/v1.json", Ct)).ShouldContain("\"bearerFormat\": \"JWT\"");
}
