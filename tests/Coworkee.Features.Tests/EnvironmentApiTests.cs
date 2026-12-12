using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Monitoring;
using Coworkee.Infrastructure.Auditing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Features.Tests;

public sealed class EnvironmentApiTests(FeaturesApp app) : IAsyncLifetime
{
    private const string Url = "/api/v1/admin/environment";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        app.AzureSource.Available = false;
        app.AzureSource.Fail = false;
        app.AzureSource.ResourceName = "demo-api";
        app.ProcessSource.ResourceName = "demo-api";
        app.ProcessSource.WithJob = false;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Fresh => "auth_time=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static string Old => "auth_time=" + DateTimeOffset.UtcNow.AddMinutes(-6).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    // the app's own web client (FeaturesApp names it in Coworkee:EnvironmentView:Clients)
    private const string Web = "client_id=" + FeaturesApp.WebClient;

    private HttpClient Admin(params string[] claims) => app.As(_setup.AdminUserId, _setup.TenantId, [Web, .. claims]);

    [Fact]
    public async Task A_tenant_admin_is_refused_even_with_a_fresh_sign_in()
    {
        var other = await app.CreateTenantAdminAsync();

        var response = await app.As(other.UserId, other.TenantId, Fresh).GetAsync(Url, Ct);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, EnvironmentErrorCodes.SystemAdminOnly);
        var entry = (await EntriesAsync(SecurityActions.EnvironmentViewed)).ShouldHaveSingleItem();
        entry.Succeeded.ShouldBeFalse();
        entry.Reason.ShouldBe("system_admin_only");
        entry.UserId.ShouldBe(other.UserId);
    }

    [Fact]
    public async Task A_host_user_without_the_admin_role_is_refused()
    {
        var user = await app.CreateHostUserAsync(_setup.TenantId);

        var response = await app.As(user, _setup.TenantId, Fresh).GetAsync(Url, Ct);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, EnvironmentErrorCodes.SystemAdminOnly);
    }

    [Fact]
    public async Task Someone_signed_in_as_the_admin_is_refused()
    {
        var response = await Admin(Fresh, $"impersonator={Guid.NewGuid()}").GetAsync(Url, Ct);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, EnvironmentErrorCodes.SystemAdminOnly);
    }

    // an API key or a service client is no way in, with a fresh sign-in time neither
    [Fact]
    public async Task API_keys_and_service_clients_are_refused()
    {
        var admin = _setup.AdminUserId.ToString();
        string[][] callers =
        [
            [Fresh, Web, $"{ApiKeyDefaults.IdClaim}={Guid.NewGuid()}"],
            [Fresh, $"client_id={admin}"],
        ];

        foreach (var claims in callers)
        {
            await ShouldBeProblemAsync(await app.As(_setup.AdminUserId, _setup.TenantId, claims).GetAsync(Url, Ct), HttpStatusCode.Forbidden,
                EnvironmentErrorCodes.SystemAdminOnly);
            (await app.As(_setup.AdminUserId, _setup.TenantId, claims).PostAsJsonAsync($"{Url}/demo-api/value",
                new EnvironmentValueRequest("ConnectionStrings__db", "reveal", EnvironmentResourceKind.Project), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, string.Join(';', claims));
        }
    }

    // the administrator in another app of the deployment (a frontend of AddBffClient, a partner's app) learns where the page works
    [Fact]
    public async Task The_administrator_with_a_token_of_another_client_is_sent_to_the_administration_app()
    {
        foreach (var claims in new[] { new[] { Fresh, "client_id=demo-portal" }, [Fresh] })
        {
            var client = app.As(_setup.AdminUserId, _setup.TenantId, claims);
            await ShouldBeProblemAsync(await client.GetAsync(Url, Ct), HttpStatusCode.Forbidden, EnvironmentErrorCodes.WrongClient);
            await ShouldBeProblemAsync(await client.PostAsJsonAsync($"{Url}/demo-api/value",
                new EnvironmentValueRequest("ConnectionStrings__db", "reveal", EnvironmentResourceKind.Project), Ct), HttpStatusCode.Forbidden, EnvironmentErrorCodes.WrongClient);
        }

        (await EntriesAsync(SecurityActions.EnvironmentViewed)).ShouldAllBe(e => !e.Succeeded && e.Reason == "wrong_client");
        // others still hear only that the page is for the administrators of the system tenant
        var other = await app.CreateTenantAdminAsync();
        await ShouldBeProblemAsync(await app.As(other.UserId, other.TenantId, Fresh, "client_id=demo-portal").GetAsync(Url, Ct), HttpStatusCode.Forbidden,
            EnvironmentErrorCodes.SystemAdminOnly);
    }

    [Fact]
    public async Task An_old_sign_in_asks_for_a_fresh_one()
    {
        foreach (var client in new[] { Admin(Old), Admin() })
        {
            var response = await client.GetAsync(Url, Ct);

            await ShouldBeProblemAsync(response, HttpStatusCode.Unauthorized, EnvironmentErrorCodes.StepUpRequired);
            response.Headers.WwwAuthenticate.ToString().ShouldContain(StepUp.Error);
            response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        }

        (await Admin(Old).PostAsJsonAsync($"{Url}/demo-api/value", new EnvironmentValueRequest("ConnectionStrings__db", "reveal", EnvironmentResourceKind.Project), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_fresh_sign_in_lists_the_resources_without_secret_values()
    {
        var response = await Admin(Fresh).GetAsync(Url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var text = await response.Content.ReadAsStringAsync(Ct);
        text.ShouldContain("Production");
        text.ShouldNotContain(FakeEnvironmentSource.MailPassword);
        text.ShouldNotContain(FakeEnvironmentSource.DbPassword);
        var listing = JsonSerializer.Deserialize<EnvironmentListingDto>(text, CoworkeeJson.Web)!;
        listing.State.ShouldBe(EnvironmentSourceState.ProcessOnly);
        listing.SecondsLeft.ShouldBeInRange(295, 300);
        var variables = listing.Resources.ShouldHaveSingleItem().Variables;
        variables.Select(v => v.Name).ShouldBe(["ASPNETCORE_ENVIRONMENT", "ConnectionStrings__db", "KV_SECRET", "Mail__Smtp__Password"]);
        variables.Single(v => v.Name == "Mail__Smtp__Password").ShouldSatisfyAllConditions(v => v.Secret.ShouldBeTrue(), v => v.Value.ShouldBeNull());
        variables.Single(v => v.Name == "ConnectionStrings__db").ShouldSatisfyAllConditions(
            v => v.Source.ShouldBe(EnvironmentValueSource.Secret), v => v.Secret.ShouldBeTrue(), v => v.Value.ShouldBeNull());
        variables.Single(v => v.Name == "KV_SECRET").ShouldSatisfyAllConditions(
            v => v.Source.ShouldBe(EnvironmentValueSource.KeyVault), v => v.Value.ShouldBe("https://fake.vault.azure.net/secrets/x"));
        variables.Single(v => v.Name == "ASPNETCORE_ENVIRONMENT").ShouldSatisfyAllConditions(v => v.Secret.ShouldBeFalse(), v => v.Value.ShouldBe("Production"));
        (await EntriesAsync(SecurityActions.EnvironmentViewed)).ShouldHaveSingleItem().Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task A_value_is_returned_once_per_call_and_logged_without_it()
    {
        var response = await Admin(Fresh).PostAsJsonAsync($"{Url}/demo-api/value", new EnvironmentValueRequest("ConnectionStrings__db", "reveal", EnvironmentResourceKind.Project), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await response.Content.ReadFromJsonAsync<EnvironmentValueDto>(Ct))!.Value.ShouldBe($"Server=fake;Password={FakeEnvironmentSource.DbPassword}");
        var details = (await EntriesAsync(SecurityActions.EnvironmentValueRead)).ShouldHaveSingleItem().Details!;
        details.ShouldContain("demo-api");
        details.ShouldContain("ConnectionStrings__db");
        details.ShouldContain("reveal");
        details.ShouldNotContain(FakeEnvironmentSource.DbPassword);
        app.Logs.Lines.ShouldNotContain(l => l.Contains(FakeEnvironmentSource.DbPassword));
    }

    // an app and a job may share a name: the kind picks the one, and a secret the resource no longer has is missing, not empty
    [Fact]
    public async Task The_kind_picks_the_resource_and_a_missing_secret_is_not_found()
    {
        app.ProcessSource.WithJob = true;

        async Task<HttpResponseMessage> ReadAsync(string name, EnvironmentResourceKind kind) =>
            await Admin(Fresh).PostAsJsonAsync($"{Url}/demo-api/value", new EnvironmentValueRequest(name, "copy", kind), Ct);

        (await (await ReadAsync("ConnectionStrings__db", EnvironmentResourceKind.Job)).Content.ReadFromJsonAsync<EnvironmentValueDto>(Ct))!.Value.ShouldBe("Server=fake-job");
        (await (await ReadAsync("ConnectionStrings__db", EnvironmentResourceKind.Project)).Content.ReadFromJsonAsync<EnvironmentValueDto>(Ct))!.Value
            .ShouldBe($"Server=fake;Password={FakeEnvironmentSource.DbPassword}");
        await ShouldBeProblemAsync(await ReadAsync("GONE_SECRET", EnvironmentResourceKind.Job), HttpStatusCode.NotFound, EnvironmentErrorCodes.NotFound);
        await ShouldBeProblemAsync(await ReadAsync("ConnectionStrings__db", EnvironmentResourceKind.Container), HttpStatusCode.NotFound, EnvironmentErrorCodes.NotFound);
    }

    [Fact]
    public async Task Unknown_variables_and_purposes_are_refused()
    {
        await ShouldBeProblemAsync(
            await Admin(Fresh).PostAsJsonAsync($"{Url}/demo-api/value", new EnvironmentValueRequest("NOPE", "reveal", EnvironmentResourceKind.Project), Ct), HttpStatusCode.NotFound, EnvironmentErrorCodes.NotFound);
        await ShouldBeProblemAsync(
            await Admin(Fresh).PostAsJsonAsync($"{Url}/nope/value", new EnvironmentValueRequest("ASPNETCORE_ENVIRONMENT", "copy", EnvironmentResourceKind.Project), Ct), HttpStatusCode.NotFound, EnvironmentErrorCodes.NotFound);
        (await Admin(Fresh).PostAsJsonAsync($"{Url}/demo-api/value", new EnvironmentValueRequest("ConnectionStrings__db", "steal", EnvironmentResourceKind.Project), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await EntriesAsync(SecurityActions.EnvironmentValueRead)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failing_source_falls_back_to_the_own_process_with_a_notice()
    {
        app.AzureSource.Available = true;
        app.AzureSource.Fail = true;
        app.ProcessSource.ResourceName = "own-process";

        var listing = await Admin(Fresh).GetFromJsonAsync<EnvironmentListingDto>(Url, CoworkeeJson.Web, Ct);

        listing!.State.ShouldBe(EnvironmentSourceState.AzureFailed);
        listing.Resources.ShouldHaveSingleItem().Name.ShouldBe("own-process");
    }

    [Fact]
    public async Task The_azure_source_answers_when_it_is_available()
    {
        app.AzureSource.Available = true;
        app.AzureSource.ResourceName = "azure-app";

        var listing = await Admin(Fresh).GetFromJsonAsync<EnvironmentListingDto>(Url, CoworkeeJson.Web, Ct);

        listing!.State.ShouldBe(EnvironmentSourceState.Azure);
        listing.Resources.ShouldHaveSingleItem().Name.ShouldBe("azure-app");
    }

    [Fact]
    public void The_environment_endpoints_stay_out_of_the_request_log()
    {
        var endpoints = app.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.TrimStart('/').StartsWith("api/v1/admin/environment", StringComparison.Ordinal) == true).ToList();

        endpoints.Count.ShouldBe(2);
        endpoints.ShouldAllBe(e => e.Metadata.GetMetadata<SkipRequestLogAttribute>() != null);
    }

    // the TypeScript client and the SDKs are generated from this document
    [Fact]
    public async Task The_OpenAPI_document_describes_the_environment_endpoints()
    {
        var document = await app.App.GetTestClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);

        var paths = document.GetProperty("paths");
        paths.GetProperty(Url).TryGetProperty("get", out _).ShouldBeTrue();
        paths.GetProperty(Url + "/{resource}/value").TryGetProperty("post", out _).ShouldBeTrue();
        document.GetProperty("components").GetProperty("schemas").TryGetProperty(nameof(EnvironmentListingDto), out _).ShouldBeTrue();
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe(code);
    }

    private Task<List<SecurityEvent>> EntriesAsync(string action) =>
        app.InDbAsync(db => db.Set<SecurityEvent>().IgnoreQueryFilters().Where(e => e.Action == action).ToListAsync());
}
