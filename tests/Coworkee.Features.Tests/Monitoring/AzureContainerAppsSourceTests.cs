using System.Net;
using System.Text;
using Coworkee.Contracts.Monitoring;
using Coworkee.Features.Monitoring;

namespace Coworkee.Features.Tests.Monitoring;

public sealed class AzureContainerAppsSourceTests
{
    private const string Rg = "/subscriptions/sub-1/resourceGroups/rg-1";
    private const string Arm = "https://management.azure.com" + Rg + "/providers/Microsoft.App/";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_apps_and_jobs_with_plain_values_secret_references_and_key_vault_urls()
    {
        var arm = new FakeArm();

        var resources = await Source(arm).ListAsync(Ct);

        resources.Select(r => (r.Name, r.Kind, r.Image)).ShouldBe(
        [
            ("demo-api", EnvironmentResourceKind.Project, "fakeacr.azurecr.io/demo-api:1"),
            ("rabbitmq", EnvironmentResourceKind.Container, "docker.io/library/rabbitmq:4"),
            ("demo-migrations", EnvironmentResourceKind.Job, "fakeacr.azurecr.io/demo-migrations:1"),
        ], ignoreOrder: true);
        var api = resources.Single(r => r.Name == "demo-api");
        api.Variables.Single(v => v.Name == "ASPNETCORE_ENVIRONMENT").Value.ShouldBe("Production");
        var db = api.Variables.Single(v => v.Name == "ConnectionStrings__db");
        (db.SecretRef, db.Value).ShouldBe(("connectionstrings--db", null));
        api.Variables.Single(v => v.Name == "KV_SECRET").KeyVaultUrl.ShouldBe("https://fake.vault.azure.net/secrets/x");
        resources.Single(r => r.Name == "demo-migrations").Variables.Single(v => v.Name == "ConnectionStrings__db").SecretRef.ShouldBe("connectionstrings--db");
        arm.Requests.ShouldNotContain(r => r.Contains("listSecrets"));
    }

    [Fact]
    public async Task Reads_a_secret_only_for_the_resource_asked()
    {
        var arm = new FakeArm();
        var source = Source(arm);
        var resources = await source.ListAsync(Ct);
        var api = resources.Single(r => r.Name == "demo-api");
        var job = resources.Single(r => r.Name == "demo-migrations");

        (await source.ValueAsync(api, api.Variables.Single(v => v.Name == "ConnectionStrings__db"), Ct)).ShouldBe("Server=fake;Password=fake");
        arm.Requests.Where(r => r.Contains("listSecrets")).ShouldBe([$"POST {Arm}containerApps/demo-api/listSecrets?api-version=2024-03-01"]);

        (await source.ValueAsync(job, job.Variables.Single(v => v.Name == "ConnectionStrings__db"), Ct)).ShouldBe("Server=fake-job");
        arm.Requests.Last(r => r.Contains("listSecrets")).ShouldBe($"POST {Arm}jobs/demo-migrations/listSecrets?api-version=2024-03-01");
    }

    [Fact]
    public async Task Asks_the_managed_identity_for_an_arm_token()
    {
        var arm = new FakeArm();

        await Source(arm).ListAsync(Ct);

        arm.Requests.ShouldContain("GET http://identity.test/msi/token?resource=https%3A%2F%2Fmanagement.azure.com%2F&api-version=2019-08-01&client_id=client-1");
        arm.IdentityHeaders.ShouldAllBe(h => h == "header-1");
        arm.Authorizations.ShouldNotBeEmpty();
        arm.Authorizations.ShouldAllBe(a => a == "Bearer fake-token");
    }

    [Fact]
    public async Task Follows_next_links()
    {
        var arm = new FakeArm { Paged = true };

        var resources = await Source(arm).ListAsync(Ct);

        resources.ShouldContain(r => r.Name == "keycloak");
    }

    [Theory]
    [InlineData(null, Rg)]
    [InlineData("demo-api", null)]
    public void Is_available_only_in_container_apps_with_a_resource_group(string? app, string? rg) =>
        new AzureContainerAppsSource(new HttpClient(new FakeArm()), ProcessEnvironmentSourceTests.Configuration(
            ("CONTAINER_APP_NAME", app), ("IDENTITY_ENDPOINT", "http://identity.test/msi/token"), ("Coworkee:EnvironmentView:ResourceGroupId", rg))).IsAvailable.ShouldBeFalse();

    private static AzureContainerAppsSource Source(FakeArm arm)
    {
        var source = new AzureContainerAppsSource(new HttpClient(arm), ProcessEnvironmentSourceTests.Configuration(
            ("CONTAINER_APP_NAME", "demo-api"), ("IDENTITY_ENDPOINT", "http://identity.test/msi/token"), ("IDENTITY_HEADER", "header-1"),
            ("AZURE_CLIENT_ID", "client-1"), ("Coworkee:EnvironmentView:ResourceGroupId", Rg)));
        source.IsAvailable.ShouldBeTrue();
        source.State.ShouldBe(EnvironmentSourceState.Azure);
        return source;
    }

    /// <summary>The identity endpoint and ARM, answering with recorded shapes (fake values only).</summary>
    private sealed class FakeArm : HttpMessageHandler
    {
        public bool Paged { get; init; }

        public List<string> Requests { get; } = [];

        public List<string?> IdentityHeaders { get; } = [];

        public List<string?> Authorizations { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add($"{request.Method} {url}");
            if (url.StartsWith("http://identity.test/", StringComparison.Ordinal))
            {
                IdentityHeaders.Add(request.Headers.TryGetValues("X-IDENTITY-HEADER", out var h) ? h.Single() : null);
                return Json("""{"access_token":"fake-token","expires_on":"1999999999","resource":"https://management.azure.com/","token_type":"Bearer"}""");
            }

            Authorizations.Add(request.Headers.Authorization?.ToString());
            return url switch
            {
                Arm + "containerApps?api-version=2024-03-01" => Json(Paged
                    ? $$"""{"value":[{{Api}}],"nextLink":"{{Arm}}containerApps?api-version=2024-03-01&$skiptoken=2"}"""
                    : $$"""{"value":[{{Api}},{{Rabbit}}]}"""),
                Arm + "containerApps?api-version=2024-03-01&$skiptoken=2" => Json($$"""{"value":[{{Keycloak}}]}"""),
                Arm + "jobs?api-version=2024-03-01" => Json($$"""{"value":[{{Job}}]}"""),
                Arm + "containerApps/demo-api/listSecrets?api-version=2024-03-01" =>
                    Json("""{"value":[{"name":"connectionstrings--db","value":"Server=fake;Password=fake"},{"name":"kv","keyVaultUrl":"https://fake.vault.azure.net/secrets/x"}]}"""),
                Arm + "jobs/demo-migrations/listSecrets?api-version=2024-03-01" => Json("""{"value":[{"name":"connectionstrings--db","value":"Server=fake-job"}]}"""),
                _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)),
            };
        }

        private static Task<HttpResponseMessage> Json(string body) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

        private const string Api = """
            {"id":"/subscriptions/sub-1/resourceGroups/rg-1/providers/Microsoft.App/containerApps/demo-api","name":"demo-api","type":"Microsoft.App/containerApps",
             "properties":{"configuration":{"secrets":[{"name":"connectionstrings--db"},{"name":"kv","keyVaultUrl":"https://fake.vault.azure.net/secrets/x","identity":"/fake"}]},
             "template":{"containers":[{"name":"demo-api","image":"fakeacr.azurecr.io/demo-api:1","env":[
               {"name":"ASPNETCORE_ENVIRONMENT","value":"Production"},{"name":"ConnectionStrings__db","secretRef":"connectionstrings--db"},{"name":"KV_SECRET","secretRef":"kv"}]}]}}}
            """;

        private const string Rabbit = """
            {"name":"rabbitmq","properties":{"configuration":{},"template":{"containers":[{"name":"rabbitmq","image":"docker.io/library/rabbitmq:4","env":[{"name":"RABBITMQ_DEFAULT_USER","value":"guest"}]}]}}}
            """;

        private const string Keycloak = """
            {"name":"keycloak","properties":{"configuration":{"secrets":null},"template":{"containers":[{"name":"keycloak","image":"quay.io/keycloak/keycloak:26","env":null}]}}}
            """;

        private const string Job = """
            {"name":"demo-migrations","type":"Microsoft.App/jobs","properties":{"configuration":{"secrets":[{"name":"connectionstrings--db"}]},
             "template":{"containers":[{"name":"demo-migrations","image":"fakeacr.azurecr.io/demo-migrations:1","env":[{"name":"ConnectionStrings__db","secretRef":"connectionstrings--db"}]}]}}}
            """;
    }
}
