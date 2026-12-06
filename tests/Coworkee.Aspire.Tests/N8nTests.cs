using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Nextended.Aspire.Hosting.N8n.Resources;

namespace Coworkee.Aspire.Tests;

/// <summary>UseN8n: n8n with its database, the sign-in proxy with the auto-login, what n8n knows of the system and the webhooks of a local run.</summary>
public sealed class N8nTests
{
    private static async Task StartAsync(IDistributedApplicationBuilder builder)
    {
        foreach (var resource in builder.Resources.OfType<IResourceWithEndpoints>())
        {
            RedisToolsTests.Allocated(resource);
        }

        // the subscribers of the event want the orchestrator's options, which nothing here starts
        builder.Configuration["DcpPublisher:CliPath"] = "dcp";
        builder.Configuration["DcpPublisher:DashboardPath"] = "dashboard";
        var host = builder.Build();
        await builder.Eventing.PublishAsync(new BeforeStartEvent(host.Services, host.Services.GetRequiredService<DistributedApplicationModel>()), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void N8n_comes_only_when_asked_and_takes_a_database_on_the_app_server()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.AddCoworkeeApp("demo", o => o.UseN8n().WithoutN8n()).AddProjects();
        builder.Resources.OfType<N8nResource>().ShouldBeEmpty();

        builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseN8n()).AddProjects();
        var n8n = app.N8n!.Resource;
        var database = builder.Resources.OfType<PostgresDatabaseResource>().Single(d => d.Name == "n8n-db");
        database.DatabaseName.ShouldBe("n8n");
        database.Parent.Name.ShouldBe("postgres");
        builder.Resources.Select(r => r.Name).ShouldNotContain("n8n-pg");
        n8n.Annotations.OfType<ContainerImageAnnotation>().Last().Tag.ShouldBe("3.4.3");
        // behind its sign-in: no fixed host port
        n8n.Annotations.OfType<EndpointAnnotation>().Single().Port.ShouldBeNull();
        n8n.Annotations.OfType<ContainerMountAnnotation>().Single(m => m.Target == "/home/node/.n8n").Type.ShouldBe(ContainerMountType.Volume);
    }

    [Fact]
    public async Task Next_to_sql_server_and_sqlite_n8n_keeps_its_sqlite_in_its_volume()
    {
        var builder = DistributedApplication.CreateBuilder();
        var sqlServer = builder.AddCoworkeeApp("demo", o => o.UseSqlServer().UseN8n()).AddProjects();
        builder.Resources.OfType<PostgresServerResource>().ShouldBeEmpty();
        sqlServer.N8n!.Resource.Annotations.OfType<ContainerMountAnnotation>().Single(m => m.Target == "/home/node/.n8n").Type.ShouldBe(ContainerMountType.Volume);

        builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseSqlite().UseN8n()).AddProjects();
        builder.Resources.OfType<PostgresServerResource>().ShouldBeEmpty();
        foreach (var resource in builder.Resources.OfType<IResourceWithEndpoints>())
        {
            RedisToolsTests.Allocated(resource);
        }

        (await RedisToolsTests.Environment(app.N8n!.Resource))["DB_TYPE"].ShouldBe("sqlite");
    }

    [Fact]
    public async Task N8n_signs_in_once_through_its_proxy_and_signs_out_at_the_auth_server()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o =>
        {
            o.Administrator = new("admin@demo.test", "Secret123!");
            o.UseN8n(n => n.WithEnvironment("MINE", "1"));
        }).AddProjects();
        await StartAsync(builder);

        var proxy = app.N8nSignIn!.Resource;
        proxy.Name.ShouldBe("n8n-signin");
        var proxyEnv = await RedisToolsTests.Environment(proxy);
        proxyEnv["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{n8n.bindings.http.url}");
        proxyEnv["OAUTH2_PROXY_SKIP_AUTH_ROUTES"].ShouldBe("^/webhook/,^/webhook-test/,^/webhook-waiting/,^/form/,^/form-test/,^/form-waiting/,^/mcp/,^/mcp-test/,^/healthz,^/static/og_image.png");
        proxyEnv["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-n8n");

        var env = await RedisToolsTests.Callbacks(builder, app.N8n!.Resource);
        env["MINE"].ShouldBe("1");
        env["N8N_INSTANCE_OWNER_MANAGED_BY_ENV"].ShouldBe("true");
        (await ((IValueProvider)env["N8N_INSTANCE_OWNER_EMAIL"]).GetValueAsync(TestContext.Current.CancellationToken)).ShouldBe("admin@demo.test");
        env["N8N_BLOCK_ENV_ACCESS_IN_NODE"].ShouldBe("false");
        env["NODE_FUNCTION_ALLOW_BUILTIN"].ShouldBe("crypto");
        env["N8N_PROXY_HOPS"].ShouldBe("1");
        // n8n's own database role on the app's server, not the server's admin
        env["N8N_ASPIRE_DB_ROLE"].ShouldBe("n8n");
        ((IManifestExpressionProvider)env["N8N_ASPIRE_DB_ROLE_PASSWORD"]).ValueExpression.ShouldBe("{demo-n8n-db-password.value}");
        // the proxy re-checks the session at the auth server every few minutes
        proxyEnv["OAUTH2_PROXY_SCOPE"].ShouldBe("openid profile email offline_access");
        proxyEnv["OAUTH2_PROXY_COOKIE_REFRESH"].ShouldBe("5m");
        env["N8N_EDITOR_BASE_URL"].ShouldBe("http://localhost:8180");
        env["N8N_WEBHOOK_URL"].ShouldBe("http://localhost:8180");
        env["N8N_ASPIRE_LOGIN_SIGNOUT_URL"].ShouldBe("https://localhost:8180/connect/endsession?client_id=demo-n8n&post_logout_redirect_uri=http://localhost:8180/oauth2/sign_out");
        ((IManifestExpressionProvider)env["N8N_ASPIRE_LOGIN_VERIFY_URL"]).ValueExpression.ShouldBe("{n8n-signin.bindings.http.url}/oauth2/auth");
        ((IManifestExpressionProvider)env["N8N_ENCRYPTION_KEY"]).ValueExpression.ShouldBe("{demo-n8n-encryption-key.value}");
        env.ShouldContainKey("N8N_ASPIRE_HOOK");

        // the auth server may send the browser back to the proxy's sign-out
        var auth = await RedisToolsTests.Environment(app.AuthServer!.Resource);
        var client = auth.Single(e => e.Value == "demo-n8n").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__PostLogoutRedirectUris__0"].ShouldBe("{n8n-signin.bindings.http.url}/oauth2/sign_out");
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");
    }

    [Fact]
    public async Task N8n_knows_the_addresses_of_the_system_and_gets_an_api_key_credential()
    {
        var builder = DistributedApplication.CreateBuilder();
        var ollama = builder.AddContainer("ollama", "ollama/ollama").WithHttpEndpoint(targetPort: 11434, name: "http");
        var app = builder.AddCoworkeeApp("demo", o => o.UseN8n().UseRabbitMq().WithN8nPermissions("Catalog.Products.Edit", "Catalog.Products.Edit")).AddProjects();
        await StartAsync(builder);

        var env = await RedisToolsTests.Callbacks(builder, app.N8n!.Resource);
        env["APP_NAME"].ShouldBe("demo");
        ((EndpointReference)env["APP_API_URL"]).Resource.Name.ShouldBe("demo-api");
        env["APP_WEB_URL"].ShouldBe("https://localhost:8180");
        env["APP_AUTH_URL"].ShouldBe("https://localhost:8180");
        env["APP_N8N_URL"].ShouldBe("http://localhost:8180");
        ((EndpointReference)env["APP_OLLAMA_URL"]).Resource.ShouldBe(ollama.Resource);
        env.ShouldContainKey("APP_RABBITMQ_HOST");
        env.ShouldContainKey("APP_REDIS_HOST");
        env.ShouldNotContainKey(CoworkeeApp.N8nWebhookSecretVariable);

        using var credentials = JsonDocument.Parse((string)env["N8N_ASPIRE_CREDENTIALS"]);
        var byId = credentials.RootElement.EnumerateArray().ToDictionary(c => c.GetProperty("id").GetString()!);
        byId.Keys.ShouldBe([CoworkeeApp.N8nApiCredentialId, CoworkeeApp.N8nOllamaCredentialId, CoworkeeApp.N8nRabbitMqCredentialId], ignoreOrder: true);
        byId[CoworkeeApp.N8nApiCredentialId].GetProperty("type").GetString().ShouldBe("httpHeaderAuth");
        byId[CoworkeeApp.N8nApiCredentialId].GetProperty("data").GetProperty("name").GetString().ShouldBe("X-Api-Key");
        var keyVariable = byId[CoworkeeApp.N8nApiCredentialId].GetProperty("data").GetProperty("value").GetProperty("env").GetString()!;
        ((IManifestExpressionProvider)env[keyVariable]).ValueExpression.ShouldBe("cwk_{demo-n8n-api-key.value}");
        byId[CoworkeeApp.N8nRabbitMqCredentialId].GetProperty("type").GetString().ShouldBe("rabbitmq");

        // the migrations keep the same key for n8n's service user with the permissions of WithN8nPermissions; the api renews it without the secret
        var migrations = await RedisToolsTests.Callbacks(builder, app.Migrations!.Resource);
        ((IManifestExpressionProvider)migrations["Coworkee__ApiKeys__Provisioned__n8n__Secret"]).ValueExpression.ShouldBe("cwk_{demo-n8n-api-key.value}");
        migrations["Coworkee__ApiKeys__Provisioned__n8n__ServiceUser"].ShouldBe("n8n@service.invalid");
        migrations["Coworkee__ApiKeys__Provisioned__n8n__Permissions__0"].ShouldBe("Catalog.Products.Edit");
        var api = await RedisToolsTests.Callbacks(builder, app.Apis[0].Resource);
        api["Coworkee__ApiKeys__Provisioned__n8n__ServiceUser"].ShouldBe("n8n@service.invalid");
        api["Coworkee__ApiKeys__Provisioned__n8n__Permissions__0"].ShouldBe("Catalog.Products.Edit");
        api.ShouldNotContainKey("Coworkee__ApiKeys__Provisioned__n8n__Secret");
        migrations.Keys.ShouldNotContain(k => k.StartsWith("Coworkee__Webhooks__Provisioned", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_api_gets_n8ns_address_and_a_key_of_its_api_that_writes_credentials_only()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseN8n()).AddProjects();
        await StartAsync(builder);

        var api = await RedisToolsTests.Callbacks(builder, app.Apis[0].Resource);
        ((EndpointReference)api["Coworkee__N8n__Url"]).Resource.ShouldBe(app.N8n!.Resource);
        ((IManifestExpressionProvider)api["Coworkee__N8n__ApiKey"]).ValueExpression.ShouldBe("n8n_api_{demo-n8n-public-api-key.value}");

        // n8n keeps the same value as a key of its owner, limited to credentials; the setup hides it from $env
        var env = await RedisToolsTests.Callbacks(builder, app.N8n!.Resource);
        ((IManifestExpressionProvider)env["N8N_ASPIRE_API_KEY"]).ValueExpression.ShouldBe("n8n_api_{demo-n8n-public-api-key.value}");
        env["N8N_ASPIRE_API_KEY_LABEL"].ShouldBe("demo services");
        env["N8N_ASPIRE_API_KEY_SCOPES"].ShouldBe("credential:create,credential:update,credential:delete");

        // the web app and the migrations write no credentials
        (await RedisToolsTests.Callbacks(builder, app.Migrations!.Resource)).ShouldNotContainKey("Coworkee__N8n__ApiKey");
    }

    [Fact]
    public async Task Without_n8n_the_api_gets_no_n8n_address()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", _ => { }).AddProjects();
        await StartAsync(builder);

        builder.Resources.OfType<ParameterResource>().ShouldNotContain(p => p.Name.Contains("n8n", StringComparison.Ordinal));
        (await RedisToolsTests.Callbacks(builder, app.Apis[0].Resource)).Keys.ShouldNotContain(k => k.StartsWith("Coworkee__N8n__", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_local_run_sends_the_named_webhooks_to_n8n_and_trusts_its_address()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseN8n().SendWebhooksToN8n("/products/", "products.created", "products.updated")).AddProjects();
        await StartAsync(builder);

        var migrations = await RedisToolsTests.Callbacks(builder, app.Migrations!.Resource);
        const string prefix = "Coworkee__Webhooks__Provisioned__n8n-products__";
        ((IManifestExpressionProvider)migrations[prefix + "Url"]).ValueExpression.ShouldBe("{n8n-signin.bindings.http.url}/webhook/products");
        migrations[prefix + "Events__0"].ShouldBe("products.created");
        migrations[prefix + "Events__1"].ShouldBe("products.updated");
        ((IManifestExpressionProvider)migrations[prefix + "Secret"]).ValueExpression.ShouldBe("{demo-n8n-webhook-secret.value}");
        migrations[prefix + "Owner"].ShouldBe("n8n@service.invalid");
        ((IManifestExpressionProvider)migrations[prefix + "Description"]).ValueExpression.ShouldBe("n8n workflow /webhook/products (app host, development)");

        foreach (var service in new IResource[] { app.Apis[0].Resource, app.Migrations.Resource })
        {
            var env = await RedisToolsTests.Callbacks(builder, service);
            ((IManifestExpressionProvider)env["Coworkee__Webhooks__TrustedUrls__0"]).ValueExpression.ShouldBe("{n8n-signin.bindings.http.url}/webhook/");
        }

        var n8n = await RedisToolsTests.Callbacks(builder, app.N8n!.Resource);
        ((IManifestExpressionProvider)n8n[CoworkeeApp.N8nWebhookSecretVariable]).ValueExpression.ShouldBe("{demo-n8n-webhook-secret.value}");
    }

    [Fact]
    public void Webhooks_to_n8n_need_at_least_one_event()
    {
        Should.Throw<ArgumentException>(() => new CoworkeeAppOptions().SendWebhooksToN8n("x"));
    }

    [Fact]
    public async Task The_services_list_n8n_by_its_sign_in_with_its_name()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseN8n()).AddProjects();

        var env = await RedisToolsTests.Callbacks(builder, app.Apis[0].Resource);
        env.Keys.ShouldContain("Coworkee__Services__n8n-signin__Url");
        env.Keys.ShouldNotContain("Coworkee__Services__n8n__Url");
        env["Coworkee__Services__n8n-signin__Title"].ShouldBe("n8n");
    }
}
