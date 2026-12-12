using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Aspire.Tests;

public sealed class PublishTests
{
    [Fact]
    public async Task Docker_compose_writes_a_compose_file_with_services_and_containers()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-compose").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output]);
        builder.AddCoworkeeApp("demo", o => o.PublishToDockerCompose()).AddProjects();

        using var app = builder.Build();
        await app.RunAsync(TestContext.Current.CancellationToken);

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("demo-web:");
        compose.ShouldContain("postgres:");
        compose.ShouldContain("ConnectionStrings__demo:");
        compose.ShouldContain("service_completed_successfully");
    }

    [Fact]
    public async Task A_published_app_takes_public_addresses_secrets_the_administrator_and_the_mail_server_from_parameters()
    {
        var (compose, env) = await PublishAsync("compose", _ => { });

        compose.ShouldContain("Coworkee__Bff__Authority: \"${DEMO_AUTH_URL}\"");
        compose.ShouldContain("Coworkee__Auth__Issuer: \"${DEMO_AUTH_URL}\"");
        compose.ShouldContain("Coworkee__Auth__Clients__0__RedirectUris__0: \"${DEMO_WEB_URL}/signin-oidc\"");
        compose.ShouldContain("Coworkee__Auth__SigningCertificate__Base64: \"${DEMO_SIGNING_CERTIFICATE}\"");
        compose.ShouldContain("Coworkee__SetupToken: \"${DEMO_SETUP_TOKEN}\"");
        compose.ShouldContain("Coworkee__InitialAdmin__Email: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("Coworkee__InitialAdmin__Password: \"${DEMO_ADMIN_PASSWORD}\"");
        compose.ShouldContain("Coworkee__Settings__Defaults__Mail.Smtp.Host: \"${DEMO_SMTP_HOST}\"");
        compose.ShouldContain("Coworkee__Settings__Defaults__Mail.Smtp.Password: \"${DEMO_SMTP_PASSWORD}\"");
        compose.ShouldContain("Coworkee__Settings__Defaults__Mail.From: \"${DEMO_SMTP_FROM}\"");
        compose.ShouldContain("Coworkee__Storage__FileSystem__Root: \"/home/app/blobs\"");
        compose.ShouldContain("source: \"demo-files\"");
        compose.ShouldContain("source: \"demo-postgres-data\"");
        compose.ShouldContain("127.0.0.1:8080:8080");
        compose.ShouldNotContain("DevelopmentCertificates");
        compose.ShouldNotContain("axllent/mailpit");
        env.ShouldContain("DEMO_WEB_URL=");
    }

    [Fact]
    public async Task Kibana_goes_along_behind_its_sign_in_proxy_at_the_public_address_of_the_auth_server()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseKibana());
        app.AddAuthServer<FakeProjects.Auth>();
        // the api of the demo has the search module
        app.AddApi<Projects.Demo_Api>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken);
        }

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        var env = await File.ReadAllTextAsync(Path.Combine(output, ".env"), TestContext.Current.CancellationToken);

        compose.ShouldContain("quay.io/oauth2-proxy/oauth2-proxy");
        compose.ShouldContain("docker.io/library/kibana");
        compose.ShouldContain("127.0.0.1:8096:4180");
        compose.ShouldContain("OAUTH2_PROXY_PASS_HOST_HEADER: \"false\"");
        compose.ShouldContain("Coworkee__Services__kibana__Url: \"${DEMO_KIBANA_URL}\"");
        Service(compose, "kibana-server").ShouldNotContain("ports:");
        compose.ShouldContain("OAUTH2_PROXY_OIDC_ISSUER_URL: \"${DEMO_AUTH_URL}/\"");
        compose.ShouldContain("OAUTH2_PROXY_REDEEM_URL: \"${DEMO_AUTH_URL}/connect/token\"");
        compose.ShouldContain("OAUTH2_PROXY_REDIRECT_URL: \"${DEMO_KIBANA_URL}/oauth2/callback\"");
        compose.ShouldContain("OAUTH2_PROXY_COOKIE_SECURE: \"true\"");
        compose.ShouldNotContain("OAUTH2_PROXY_SSL_INSECURE_SKIP_VERIFY");
        compose.ShouldContain("__SystemAdministratorsOnly: \"true\"");
        env.ShouldContain("DEMO_KIBANA_URL=");
    }

    [Fact]
    public async Task The_tools_go_along_with_volumes_public_addresses_and_a_realm_the_migrations_reconcile()
    {
        var (compose, env) = await PublishAsync("compose", o => o.UseKeycloak().UseLibreTranslate(["de"]).UseGrafana().UseWebDataStudio());

        compose.ShouldContain("quay.io/keycloak/keycloak");
        compose.ShouldContain("KC_HOSTNAME: \"${DEMO_KEYCLOAK_URL}\"");
        compose.ShouldContain("KC_PROXY_HEADERS: \"xforwarded\"");
        compose.ShouldContain("127.0.0.1:8090:8080");
        compose.ShouldContain("source: \"demo-keycloak-data\"");
        compose.ShouldContain("Coworkee__Auth__External__Providers__keycloak__Authority: \"http://keycloak:8080/realms/demo\"");
        compose.ShouldContain("Coworkee__Auth__External__Providers__keycloak__BrowserUrl: \"${DEMO_KEYCLOAK_URL}\"");
        compose.ShouldContain("Coworkee__KeycloakRealm__Url: \"http://keycloak:8080\"");
        compose.ShouldContain("Coworkee__KeycloakRealm__Clients__0__RedirectUris__0: \"${DEMO_AUTH_URL}/signin-keycloak\"");
        // the tools sign in at the auth server (which hands over to Keycloak), not at the realm
        compose.ShouldNotContain("Coworkee__KeycloakRealm__Clients__1__");
        compose.ShouldContain("GF_AUTH_GENERIC_OAUTH_TOKEN_URL: \"${DEMO_AUTH_URL}/connect/token\"");
        compose.ShouldContain("WDS_OIDC_AUTHORITY: \"${DEMO_AUTH_URL}\"");
        compose.ShouldContain("Coworkee__KeycloakRealm__Users__0__Email: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("GF_SERVER_ROOT_URL: \"${DEMO_GRAFANA_URL}\"");
        compose.ShouldContain("GF_AUTH_GENERIC_OAUTH_AUTH_URL: \"${DEMO_AUTH_URL}/connect/authorize\"");
        compose.ShouldContain("GF_SECURITY_ADMIN_USER: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("127.0.0.1:8091:3000");
        compose.ShouldContain("source: \"demo-prometheus-data\"");
        compose.ShouldContain("GRAFANA_OTLP_ENDPOINT: \"http://otel-collector:4318\"");
        compose.ShouldContain("OTEL_METRIC_EXPORT_INTERVAL: \"10000\"");
        compose.ShouldContain("WDS_USER: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("127.0.0.1:8092:8080");
        compose.ShouldContain("source: \"demo-webdatastudio-data\"");
        compose.ShouldContain("libretranslate/libretranslate");
        compose.ShouldContain("source: \"demo-libretranslate-models\"");
        compose.ShouldContain("Coworkee__Services__grafana__Url: \"${DEMO_GRAFANA_URL}\"");
        env.ShouldContain("GRAFANA_IMAGE=");
    }

    [Fact]
    public async Task Signoz_goes_along_behind_its_sign_in_proxy_with_volumes_and_the_administrator()
    {
        var (compose, env) = await PublishAsync("compose", o => o.UseGrafana().UseSigNoz());

        // built FROM signoz/signoz with its provisioning baked in
        compose.ShouldContain("image: \"${SIGNOZ_IMAGE}\"");
        compose.ShouldContain("SIGNOZ_TELEMETRYSTORE_CLICKHOUSE_DSN: \"tcp://signoz-clickhouse:29000\"");
        compose.ShouldContain("quay.io/oauth2-proxy/oauth2-proxy");
        compose.ShouldContain("127.0.0.1:8098:4180");
        compose.ShouldContain("SIGNOZ_USER_ROOT_EMAIL: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("SIGNOZ_USER_ROOT_PASSWORD: \"${DEMO_ADMIN_PASSWORD}\"");
        compose.ShouldContain("SIGNOZ_GLOBAL_EXTERNAL__URL: \"${DEMO_SIGNOZ_SIGNIN_URL}\"");
        compose.ShouldContain("OAUTH2_PROXY_REDIRECT_URL: \"${DEMO_SIGNOZ_SIGNIN_URL}/oauth2/callback\"");
        compose.ShouldContain("OAUTH2_PROXY_REDEEM_URL: \"${DEMO_AUTH_URL}/connect/token\"");
        compose.ShouldContain("source: \"demo-signoz-data\"");
        compose.ShouldContain("source: \"demo-signoz-clickhouse-data\"");
        // ports of its own next to Grafana's collector
        compose.ShouldContain("SIGNOZ_OTLP_ENDPOINT: \"http://signoz-collector:14318\"");
        compose.ShouldContain("SIGNOZ_OTLP_PROTOCOL: \"http/protobuf\"");
        compose.ShouldContain("GRAFANA_OTLP_ENDPOINT: \"http://otel-collector:4318\"");
        compose.ShouldContain("Coworkee__Services__signoz-signin__Url: \"${DEMO_SIGNOZ_SIGNIN_URL}\"");
        env.ShouldContain("DEMO_SIGNOZ_SIGNIN_URL=");
    }

    [Fact]
    public async Task N8n_goes_along_behind_its_sign_in_with_a_database_on_the_app_server_and_the_owner_of_the_deployment()
    {
        var (compose, env) = await PublishAsync("compose", o => o.UseN8n().SendWebhooksToN8n("sample", "products.created"));

        compose.ShouldContain("image: \"n8nio/n8n:3.4.3\"");
        // only the proxy is published, n8n itself stays inside
        compose.ShouldContain("127.0.0.1:8103:4180");
        compose.ShouldContain("OAUTH2_PROXY_UPSTREAMS: \"http://n8n:5678\"");
        compose.ShouldContain("OAUTH2_PROXY_SKIP_AUTH_ROUTES: \"^/webhook/,^/webhook-test/");
        compose.ShouldContain("DB_POSTGRESDB_HOST: \"postgres\"");
        compose.ShouldContain("DB_POSTGRESDB_DATABASE: \"n8n\"");
        compose.ShouldContain("N8N_ASPIRE_DB_ROLE: \"n8n\"");
        compose.ShouldContain("N8N_ASPIRE_DB_ROLE_PASSWORD: \"${DEMO_N8N_DB_PASSWORD}\"");
        // behind the ingress or reverse proxy and oauth2-proxy
        compose.ShouldContain("N8N_PROXY_HOPS: \"2\"");
        compose.ShouldContain("N8N_INSTANCE_OWNER_EMAIL: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("N8N_ASPIRE_OWNER_PASSWORD: \"${DEMO_ADMIN_PASSWORD}\"");
        compose.ShouldContain("N8N_ENCRYPTION_KEY: \"${DEMO_N8N_ENCRYPTION_KEY}\"");
        compose.ShouldContain("N8N_EDITOR_BASE_URL: \"${DEMO_N8N_SIGNIN_URL}\"");
        compose.ShouldContain("N8N_WEBHOOK_URL: \"${DEMO_N8N_SIGNIN_URL}\"");
        compose.ShouldContain("N8N_ASPIRE_LOGIN_VERIFY_URL: \"http://n8n-signin:4180/oauth2/auth\"");
        compose.ShouldContain("N8N_ASPIRE_LOGIN_SIGNOUT_URL: \"${DEMO_AUTH_URL}/connect/endsession?client_id=demo-n8n&post_logout_redirect_uri=${DEMO_N8N_SIGNIN_URL}/oauth2/sign_out\"");
        compose.ShouldContain("APP_API_URL: \"http://demo-api:8080\"");
        compose.ShouldContain("Coworkee__ApiKeys__Provisioned__n8n__Secret: \"cwk_${DEMO_N8N_API_KEY}\"");
        // the api writes n8n's credential of the AI settings with a key of n8n's API, n8n keeps the same key
        compose.ShouldContain("Coworkee__N8n__Url: \"http://n8n:5678\"");
        compose.ShouldContain("Coworkee__N8n__ApiKey: \"n8n_api_${DEMO_N8N_PUBLIC_API_KEY}\"");
        compose.ShouldContain("N8N_ASPIRE_API_KEY: \"n8n_api_${DEMO_N8N_PUBLIC_API_KEY}\"");
        compose.ShouldContain("source: \"demo-n8n-data\"");
        compose.ShouldContain("Coworkee__Services__n8n-signin__Url: \"${DEMO_N8N_SIGNIN_URL}\"");
        // the endpoints of a local run stay out of a deployment
        compose.ShouldNotContain("Coworkee__Webhooks__Provisioned");
        compose.ShouldNotContain("Coworkee__Webhooks__TrustedUrls");
        compose.ShouldNotContain("APP_WEBHOOK_SECRET");
        env.ShouldContain("DEMO_N8N_ENCRYPTION_KEY=");
        env.ShouldContain("DEMO_N8N_API_KEY=");
        env.ShouldContain("DEMO_N8N_PUBLIC_API_KEY=");
        // with the sign-in proxy n8n has no public address of its own
        env.ShouldNotContain("DEMO_N8N_URL=");
    }

    [Fact]
    public async Task Without_the_auth_server_n8n_itself_gets_the_public_address_of_the_deployment()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseN8n());
        app.AddMigrations<FakeProjects.Migrations>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        var env = await File.ReadAllTextAsync(Path.Combine(output, ".env"), TestContext.Current.CancellationToken);
        compose.ShouldNotContain("n8n-signin");
        compose.ShouldContain("N8N_EDITOR_BASE_URL: \"${DEMO_N8N_URL}\"");
        compose.ShouldContain("127.0.0.1:8103:5678");
        env.ShouldContain("DEMO_N8N_URL=");
    }

    [Fact]
    public async Task N8n_on_azure_gets_room_to_run_and_keeps_its_settings_file_on_azure_files()
    {
        var output = await PublishFolderAsync("azure", o => o.UseSqlServer().UseN8n());

        var bicep = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "n8n.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        bicep.ShouldContain("memory: '2Gi'");
        bicep.ShouldContain("N8N_ENFORCE_SETTINGS_FILE_PERMISSIONS");
        bicep.ShouldContain("external: false");
        // n8n's SQLite in its volume next to SQL Server (Azure Files gets nobrl like every volume)
        bicep.ShouldContain("volumeMounts");
        var written = string.Join("\n", Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        written.ShouldContain("Coworkee__Services__n8n-signin__Url");
        written.ShouldContain("Coworkee__N8n__ApiKey");
        // the api and n8n get the same generated secret (a secret of the container apps)
        written.ShouldContain("value: 'n8n_api_${demo_n8n_public_api_key_value}'");
    }

    [Fact]
    public async Task N8n_can_be_left_out_of_a_deployment()
    {
        var (compose, _) = await PublishAsync("compose", o => o.UseN8n(), $"--{CoworkeeApp.DeployToolsSetting}:n8n=false");

        compose.ShouldNotContain("n8nio/n8n");
        compose.ShouldNotContain("n8n-signin");
    }

    private static readonly (string Tool, int Port, string Upstream)[] SignInTools =
        [("rediscommander", 8099, "http://rediscommander:8081"), ("redisinsight", 8100, "http://redisinsight:5540"), ("prometheus", 8102, "http://prometheus:9090")];

    [Fact]
    public async Task Redis_tools_and_prometheus_go_along_behind_their_sign_in_proxies_and_rabbitmq_management_with_its_own_sign_on()
    {
        var (compose, env) = await PublishAsync("compose", o => o.UseGrafana().UseWebDataStudio().UseRedisCommander().UseRedisInsight().UseRabbitMq());

        compose.ShouldContain("ghcr.io/joeferner/redis-commander:0.9.1");
        compose.ShouldContain("docker.io/redis/redisinsight:3.8");
        compose.ShouldContain("docker.io/library/rabbitmq:4.4-management");
        // Aspire sets Redis Commander's hosts only when it starts the container
        compose.ShouldContain("REDIS_HOST: \"redis\"");
        compose.ShouldContain("REDIS_PASSWORD: \"${REDIS_PASSWORD}\"");
        compose.ShouldContain("WDS_CONN_REDIS", Case.Sensitive);
        foreach (var (tool, port, upstream) in SignInTools)
        {
            var url = $"DEMO_{tool.ToUpperInvariant()}_SIGNIN_URL";
            compose.ShouldContain($"127.0.0.1:{port}:4180");
            // what the proxy really calls: oauth2-proxy refuses tcp://, and RedisInsight serves plain http in its container
            compose.ShouldContain($"OAUTH2_PROXY_UPSTREAMS: \"{upstream}\"");
            compose.ShouldContain($"OAUTH2_PROXY_REDIRECT_URL: \"${{{url}}}/oauth2/callback\"");
            compose.ShouldContain($"Coworkee__Services__{tool}-signin__Url: \"${{{url}}}\"");
            env.ShouldContain($"{url}=");
            // only the proxy is published, the tool itself stays on the container network
            Service(compose, tool).ShouldNotContain("ports:");
        }

        compose.ShouldNotContain("RI_SERVER_TLS");
        compose.ShouldNotContain("rabbitmq-signin");
        var rabbitMq = Service(compose, "rabbitmq");
        rabbitMq.ShouldContain("127.0.0.1:8101:15672");
        rabbitMq.ShouldNotContain(":5672\"");
        rabbitMq.ShouldContain("auth_oauth2.jwks_uri = ${DEMO_AUTH_URL}/.well-known/jwks");
        rabbitMq.ShouldContain("management.oauth_provider_url = ${DEMO_AUTH_URL}");
        rabbitMq.ShouldContain("auth_oauth2.https.peer_verification = verify_peer");
        compose.ShouldContain("Coworkee__Auth__ApiScopes__rabbitmq-admin: \"rabbitmq\"");
        compose.ShouldContain("\"${DEMO_RABBITMQ_URL}/js/oidc-oauth/login-callback.html\"");
        compose.ShouldContain("Coworkee__Services__rabbitmq__Url: \"${DEMO_RABBITMQ_URL}\"");
        env.ShouldContain("DEMO_RABBITMQ_URL=");
        compose.ShouldContain("Coworkee__Services__rabbitmq__Title: \"RabbitMQ\"");
        compose.ShouldContain("Coworkee__Services__rediscommander-signin__Title: \"Redis Commander\"");
        compose.ShouldContain("Coworkee__Services__grafana__Title: \"Grafana\"");
    }

    // the lines of one service of a compose file (the publisher writes the line ends of the platform)
    private static string Service(string compose, string name)
    {
        var lines = compose.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.IndexOf(lines, $"  {name}:");
        start.ShouldBeGreaterThanOrEqualTo(0, $"service {name}");
        return string.Join('\n', lines.Skip(start + 1).TakeWhile(l => l.Length == 0 || l.StartsWith("    ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Without_an_auth_server_a_deployment_leaves_the_tools_without_their_own_sign_in_out()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseGrafana().UseRedisCommander().UseRedisInsight().UseRabbitMq());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddWorker<FakeProjects.Api>("worker");
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("redis:");
        compose.ShouldNotContain("redis-commander");
        compose.ShouldNotContain("redisinsight");
        compose.ShouldNotContain("oauth2-proxy");
        compose.ShouldNotContain("SIGNIN_URL");
        foreach (var port in new[] { 8099, 8100, 8101, 8102 })
        {
            compose.ShouldNotContain($"127.0.0.1:{port}:");
        }
    }

    [Fact]
    public async Task On_azure_only_the_sign_in_proxies_of_the_tools_get_an_external_ingress_and_the_services_list_them()
    {
        var output = await PublishFolderAsync("azure", o => o.UseGrafana().UseRedisCommander().UseRedisInsight().UseRabbitMq());

        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var (tool, _, _) in SignInTools)
        {
            Bicep(output, $"{tool}-signin").ShouldMatch(@"external: true");
            Bicep(output, tool).ShouldNotMatch(@"external: true");
            written.ShouldContain($"Coworkee__Services__{tool}-signin__Url");
        }

        Bicep(output, "prometheus-signin").ShouldContain("'http://prometheus:9090'");
        Bicep(output, "redisinsight-signin").ShouldContain("value: 'https://redisinsight.internal.${aca_outputs_azure_container_apps_environment_default_domain}'");
        Bicep(output, "rediscommander-signin").ShouldContain("value: 'https://rediscommander.internal.${aca_outputs_azure_container_apps_environment_default_domain}'");
    }

    [Theory]
    [InlineData("compose")]
    [InlineData("azure")]
    public async Task Rabbitmq_management_goes_along_at_its_public_address_and_amqp_stays_inside(string target)
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}={target}"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<RabbitMqTests.EventBusApi>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        if (target == "compose")
        {
            var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
            Service(compose, "demo-api").ShouldContain("ConnectionStrings__rabbitmq: \"amqp://guest:${RABBITMQ_PASSWORD}@rabbitmq:5672\"");
            Service(compose, "rabbitmq").ShouldContain("source: \"demo-rabbitmq-data\"");
            return;
        }

        // the management UI is the app's external ingress, AMQP an internal port of the same app
        var rabbitMq = Bicep(output, "rabbitmq");
        rabbitMq.ShouldMatch(@"external: true\s+targetPort: 15672");
        rabbitMq.ShouldMatch(@"additionalPortMappings: \[\s+\{\s+external: false\s+targetPort: 5672");
        rabbitMq.ShouldContain("auth_oauth2.jwks_uri = ${'https://demo-auth.${aca_outputs_azure_container_apps_environment_default_domain}'}/.well-known/jwks");
        // Azure Files (SMB, mode 0777) would keep Erlang from starting: no volume, as with ClickHouse
        rabbitMq.ShouldNotContain("volumeMounts");
        rabbitMq.ShouldNotContain("AzureFile");
        // the configuration is a single line (no escaped line break in the Bicep string) and RabbitMQ checks the auth server's certificate
        var conf = Regex.Match(rabbitMq, @"name: 'COWORKEE_RABBITMQ_CONF'\s+value: '(.*)'").Groups[1].Value;
        conf.ShouldNotBeEmpty();
        conf.ShouldNotContain(@"\n");
        conf.ShouldContain("auth_oauth2.https.peer_verification = verify_peer;auth_oauth2.https.cacertfile = /etc/ssl/certs/ca-certificates.crt;");
        // the environment's certificate is a wildcard one
        conf.ShouldContain(";auth_oauth2.https.hostname_verification = wildcard;");
        Bicep(output, "demo-api").ShouldContain("value: 'amqp://guest:${uriComponent(rabbitmq_password_value)}@rabbitmq:5672'");
    }

    [Fact]
    public async Task On_azure_the_environment_view_gets_a_reader_role_limited_to_the_resource_group()
    {
        var output = await PublishFolderAsync("azure", o => o.EnvironmentView.Azure = true);

        var role = Bicep(output, "demo-environment-reader");
        foreach (var action in new[] { "containerApps/read", "containerApps/listSecrets/action", "jobs/read", "jobs/listSecrets/action" })
        {
            role.ShouldContain($"'Microsoft.App/{action}'");
        }

        Regex.Matches(role, @"'Microsoft\.App/[^']+'").Select(m => m.Value).Distinct().Count().ShouldBe(4);
        role.ShouldMatch(@"assignableScopes:\s*\[\s*resourceGroup\(\)\.id\s*\]");
        role.ShouldNotContain("/write'");
        role.ShouldNotContain("/delete'");
        role.ShouldNotContain("'*'");
        // custom role names are unique in the whole Entra tenant: two subscriptions with a group of the same name get two roles
        role.ShouldContain("Coworkee environment reader (${subscription().subscriptionId}/${resourceGroup().name})");
        role.ShouldContain("Microsoft.Authorization/roleDefinitions");
        role.ShouldMatch(@"name: guid\(resourceGroup\(\)\.id, 'coworkee-environment-reader'\)");
        role.ShouldContain("param location string");
        var access = Bicep(output, "demo-api-environment-access");
        access.ShouldContain("Microsoft.Authorization/roleAssignments");
        access.ShouldContain("principalType: 'ServicePrincipal'");
        access.ShouldContain("param location string");
        var main = File.ReadAllText(Path.Combine(output, "main.bicep"));
        main.ShouldContain("principalId: demo_api_identity.outputs.principalId");
        main.ShouldContain("roleDefinitionId: demo_environment_reader.outputs.roleDefinitionId");
        var api = Bicep(output, "demo-api");
        api.ShouldContain("userAssignedIdentities");
        api.ShouldContain("AZURE_CLIENT_ID");
        api.ShouldContain("Coworkee__EnvironmentView__ResourceGroupId");
    }

    [Fact]
    public async Task Several_apis_share_one_reader_role_and_each_gets_its_own_assignment()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        var app = builder.AddCoworkeeApp("demo", o => o.EnvironmentView.Azure = true);
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddApi<FakeProjects.Api>("reports");
        app.AddWeb<FakeProjects.Web>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        Directory.EnumerateFiles(output, "*environment-reader*.bicep", SearchOption.AllDirectories).Count().ShouldBe(1);
        Directory.EnumerateFiles(output, "*environment-access*.bicep", SearchOption.AllDirectories).Select(Path.GetFileName).Order()
            .ShouldBe(["demo-api-environment-access.bicep", "demo-reports-environment-access.bicep"]);
        // both apis let in the web client, also the one added before AddWeb
        Bicep(output, "demo-api").ShouldContain("Coworkee__EnvironmentView__Clients__0");
        Bicep(output, "demo-reports").ShouldContain("Coworkee__EnvironmentView__Clients__0");
    }

    [Fact]
    public async Task Without_the_option_azure_gets_no_reader_role()
    {
        var output = await PublishFolderAsync("azure", _ => { });

        Directory.EnumerateFiles(output, "*environment-*.bicep", SearchOption.AllDirectories).ShouldBeEmpty();
        Bicep(output, "demo-api").ShouldNotContain("Coworkee__EnvironmentView__ResourceGroupId");
    }

    [Fact]
    public async Task Docker_compose_ignores_the_azure_source()
    {
        var (compose, env) = await PublishAsync("compose", o => o.EnvironmentView.Azure = true);

        compose.ShouldNotContain("EnvironmentView__ResourceGroupId");
        env.ShouldNotContain("EnvironmentView");
        // the web client may open the environment view, on every target
        Service(compose, "demo-api").ShouldContain("Coworkee__EnvironmentView__Clients__0: \"demo-web\"");
    }

    private static string Bicep(string output, string resource) =>
        File.ReadAllText(Directory.EnumerateFiles(output, $"{resource}.bicep", SearchOption.AllDirectories).Single());

    [Fact]
    public async Task On_azure_signoz_gets_two_gigabytes_for_clickhouse_and_ports_of_its_own()
    {
        var output = await PublishFolderAsync("azure", o => o.UseGrafana().UseSigNoz());

        var bicep = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "signoz-clickhouse*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        bicep.ShouldContain("memory: '2Gi'");
        bicep.ShouldContain("29000");
        // Azure Files over SMB breaks ClickHouse's inserts: no volume there
        bicep.ShouldNotContain("volumeMounts");
        var signoz = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "signoz.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        signoz.ShouldContain("volumeMounts");
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        written.ShouldContain("signoz-collector:14318");
        written.ShouldContain("Coworkee__Services__signoz-signin__Url");
    }

    [Fact]
    public async Task Each_tool_can_be_left_out_and_mailpit_comes_along_when_switched_on()
    {
        var (compose, _) = await PublishAsync("compose", o => o.UseKeycloak().UseGrafana().UseWebDataStudio().DeployTool(CoworkeeTools.WebDataStudio, false),
            $"--{CoworkeeApp.DeployToolsSetting}:grafana=false", $"--{CoworkeeApp.DeployToolsSetting}:mailpit=true");

        compose.ShouldContain("quay.io/keycloak/keycloak");
        compose.ShouldNotContain("GRAFANA_IMAGE");
        compose.ShouldNotContain("webdatastudio");
        compose.ShouldContain("axllent/mailpit");
        compose.ShouldContain("127.0.0.1:8094:8025");
        compose.ShouldContain("MP_UI_AUTH: \"${DEMO_ADMIN_EMAIL}:${DEMO_ADMIN_PASSWORD}\"");
        compose.ShouldContain("Coworkee__Settings__Defaults__Mail.Smtp.Host: \"mail\"");
        compose.ShouldContain("Coworkee__Settings__Defaults__Mail.Smtp.Port: \"1025\"");
        compose.ShouldNotContain("DEMO_SMTP_HOST");
    }

    [Theory]
    [InlineData("azure", "main.bicep")]
    [InlineData("k8s", "Chart.yaml")]
    public async Task The_deploy_target_picks_the_publisher_and_takes_the_tools_along(string target, string file)
    {
        var output = await PublishFolderAsync(target, o => o.UseKeycloak().UseLibreTranslate(["de"]).UseGrafana().UseWebDataStudio());

        File.Exists(Path.Combine(output, file)).ShouldBeTrue();
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var tool in new[] { "keycloak", "grafana", "webdatastudio", "demo-translate" })
        {
            written.ShouldContain(tool);
        }

        // Container Apps resolves no app named otel-collector inside the environment; the services send to the collector by its name
        if (target == "azure")
        {
            written.ShouldNotContain("otel-collector");
            written.ShouldContain($"http://{CoworkeeApp.AzureCollectorName}:4318");
            // nor keycloak:8080 (an app name answers on port 80 only): the auth server reaches the realm at Keycloak's public address, like the migrations
            written.ShouldNotContain("http://keycloak:8080");
            written.ShouldContain("Coworkee__Auth__External__Providers__keycloak__Authority");
        }

        // the services page of the deployment lists the tools at their public addresses
        written.ShouldContain("Coworkee__Services__grafana__Url");

        // and the dashboard Container Apps runs as a component of the environment; Kubernetes runs one inside the cluster only, with no public address
        if (target == "azure")
        {
            written.ShouldContain("componentType: 'AspireDashboard'");
            written.ShouldContain("value: 'https://aspire-dashboard.ext.${aca_outputs_azure_container_apps_environment_default_domain}'");
        }
        else
        {
            written.ShouldNotContain("Coworkee__Services__dashboard__Url");
        }

        // Container Apps gives every app its own address, so only other targets ask for the public addresses
        foreach (var parameter in new[] { "demo_grafana_url", "demo_keycloak_url" })
        {
            if (target == "azure")
            {
                written.ShouldNotContain(parameter);
            }
            else
            {
                written.ShouldContain(parameter);
            }
        }
    }

    [Fact]
    public async Task On_azure_sql_server_gets_the_two_gigabytes_it_needs()
    {
        var output = await PublishFolderAsync("azure", o => o.UseSqlServer());

        var bicep = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "sqlserver*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        bicep.ShouldContain("memory: '2Gi'");
        bicep.ShouldMatch(@"cpu: 1\s");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task On_azure_services_scale_out_behind_redis_with_sticky_sessions_and_run_as_one_replica_without_it(bool redis)
    {
        // without Redis every replica kept its own hub connections: an event reached the clients of its own replica only
        var output = await PublishFolderAsync("azure", o =>
        {
            if (!redis)
            {
                o.WithoutRedis();
            }
        });

        foreach (var service in new[] { "demo-api", "demo-web" })
        {
            var bicep = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, $"{service}.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
            bicep.Contains("maxReplicas: 1").ShouldBe(!redis, service);
            // clients that negotiate reach the replica that answered the negotiate request
            bicep.Contains("stickySessions").ShouldBe(redis, service);
        }
    }

    [Fact]
    public async Task On_azure_parameters_without_a_value_start_empty_and_optional_so_the_publish_does_not_wait_for_them()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure",
            "--Parameters:demo-smtp-host=smtp.example.com"]);
        var app = builder.AddCoworkeeApp("demo", _ => { });
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddWeb<FakeProjects.Web>();

        using (var host = builder.Build())
        {
            // Aspire 17 prompts for a required parameter whose value is empty; without the Aspire CLI nobody answers and the publish never ends
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var parameters = builder.Resources.OfType<ParameterResource>().ToDictionary(p => p.Name);
        parameters["demo-admin-email"].Required.ShouldBeFalse();
        (await parameters["demo-admin-email"].GetValueAsync(TestContext.Current.CancellationToken)).ShouldBe(string.Empty);
        parameters["demo-smtp-host"].Required.ShouldBeTrue("a value from the configuration stays required");
        Directory.EnumerateFiles(output, "*.bicep", SearchOption.AllDirectories).ShouldNotBeEmpty();
    }

    [Fact]
    public void Runs_without_compose_environment_unless_asked()
    {
        var builder = DistributedApplication.CreateBuilder();

        builder.AddCoworkeeApp("demo");

        builder.Resources.ShouldBeEmpty();
    }

    private static async Task<(string Compose, string Env)> PublishAsync(string target, Action<CoworkeeAppOptions> configure, params string[] args)
    {
        var output = await PublishFolderAsync(target, configure, args);
        return (await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml")), await File.ReadAllTextAsync(Path.Combine(output, ".env")));
    }

    [Theory]
    [InlineData("AzureCli", "sub-2")]
    [InlineData(null, null)]
    public void The_azure_cli_credential_of_a_deployment_takes_the_account_of_its_subscription(string? source, string? subscription)
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", $"--{CoworkeeApp.DeployTargetSetting}=azure",
            "--Azure:SubscriptionId=sub-2", "--Azure:TenantId=tenant-1", .. source is null ? Array.Empty<string>() : [$"--Azure:CredentialSource={source}"]]);
        builder.AddCoworkeeApp("demo", _ => { });

        using var host = builder.Build();
        var credential = host.Services.GetRequiredService<global::Aspire.Hosting.Azure.ITokenCredentialProvider>().TokenCredential
            .ShouldBeOfType<global::Azure.Identity.AzureCliCredential>();

        // az account get-access-token --subscription: the account az keeps for that subscription, not the one of its default subscription
        typeof(global::Azure.Identity.AzureCliCredential).GetProperty("Subscription", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(credential).ShouldBe(subscription);
    }

    private static async Task<string> PublishFolderAsync(string target, Action<CoworkeeAppOptions> configure, params string[] args)
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}={target}", .. args]);
        var app = builder.AddCoworkeeApp("demo", configure);
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddWeb<FakeProjects.Web>();

        using var host = builder.Build();
        await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        return output;
    }
}
