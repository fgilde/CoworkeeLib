using System.Buffers.Text;
using System.Security.Cryptography.X509Certificates;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class DeployCommandTests
{
    private const string Env = """
        # Parameter postgres-password
        POSTGRES_PASSWORD=

        # Container image name for shop-api
        SHOP_API_IMAGE=

        # Default container port for shop-api
        SHOP_API_PORT=

        # Parameter shop-signing-certificate
        SHOP_SIGNING_CERTIFICATE=

        # Parameter shop-setup-token
        SHOP_SETUP_TOKEN=

        # Parameter shop-web-url
        SHOP_WEB_URL=

        # Parameter shop-push-public-key
        SHOP_PUSH_PUBLIC_KEY=

        # Parameter shop-push-private-key
        SHOP_PUSH_PRIVATE_KEY=

        # Parameter shop-admin-email
        SHOP_ADMIN_EMAIL=

        # Parameter shop-admin-password
        SHOP_ADMIN_PASSWORD=

        # Parameter shop-smtp-port
        SHOP_SMTP_PORT=

        # Parameter shop-smtp-password
        SHOP_SMTP_PASSWORD=

        # Container image name for grafana
        GRAFANA_IMAGE=
        """;

    [Fact]
    public void Deploy_publishes_the_app_host_for_the_target_into_deploy_by_default()
    {
        using var folder = new TempFolder();
        var appHost = folder.File("src/Shop.AppHost/Shop.AppHost.csproj");
        var api = folder.File("src/Shop.Api/Shop.Api.csproj");
        folder.File("Shop.slnx");
        var solution = Solution.Find(folder.Path);

        var output = DeployCommand.OutputFolder(solution, "k8s", null);

        output.ShouldBe(Path.Combine(folder.Path, "deploy", "k8s"));
        DeployCommand.OutputFolder(solution, "k8s", "out").ShouldBe(Path.GetFullPath("out"));
        DeployCommand.PublishArgs(solution, "k8s", output).ShouldBe(
        [
            "dotnet", "run", "--project", appHost, "--no-launch-profile", "-p:_AspireSuppressCliRunHook=true", "--",
            "--operation", "publish", "--step", "publish", "--output-path", output, "--environment", "Production", "--Coworkee:Deploy:Target=k8s",
        ]);
        DeployCommand.BuildImageArgs(solution, "shop-api")[..3].ShouldBe(["dotnet", "publish", api]);
        DeployCommand.BuildImageArgs(solution, "shop-api").ShouldContain("-p:ContainerRepository=shop-api");
        Should.Throw<CliException>(() => DeployCommand.BuildImageArgs(solution, "shop-worker"));
    }

    [Fact]
    public void Tool_switches_reach_the_app_host_and_the_administrator_and_mail_server_are_asked_for()
    {
        using var folder = new TempFolder();
        var appHost = folder.File("src/Shop.AppHost/Shop.AppHost.csproj");
        folder.File("Shop.slnx");
        var solution = Solution.Find(folder.Path);

        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["grafana"], ["mailpit"]))[^2..]
            .ShouldBe(["--Coworkee:Deploy:Tools:grafana=false", "--Coworkee:Deploy:Tools:mailpit=true"]);
        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["signoz"], []))[^1..]
            .ShouldBe(["--Coworkee:Deploy:Tools:signoz=false"]);
        DeployCommand.Tools.ShouldContain("signoz"); // --without signoz is accepted
        // the tools of Coworkee.Aspire's CoworkeeTools.All
        DeployCommand.Tools.ShouldBe(["keycloak", "mailpit", "libretranslate", "grafana", "signoz", "webdatastudio", "ollama", "aspireui", "kibana", "openwebui", "elsastudio",
            "rediscommander", "redisinsight", "rabbitmq", "prometheus", "n8n", "midway", "uptimekuma", "stirlingpdf"]);
        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["uptimekuma"], []))[^1..].ShouldBe(["--Coworkee:Deploy:Tools:uptimekuma=false"]);
        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["stirlingpdf"], []))[^1..].ShouldBe(["--Coworkee:Deploy:Tools:stirlingpdf=false"]);
        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["midway"], []))[^1..].ShouldBe(["--Coworkee:Deploy:Tools:midway=false"]);
        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["n8n"], []))[^1..].ShouldBe(["--Coworkee:Deploy:Tools:n8n=false"]);
        DeployCommand.PublishArgs(solution, "compose", "out", DeployCommand.ToolSwitches(["rediscommander", "redisinsight", "rabbitmq", "prometheus"], []))[^4..]
            .ShouldBe(["--Coworkee:Deploy:Tools:rediscommander=false", "--Coworkee:Deploy:Tools:redisinsight=false", "--Coworkee:Deploy:Tools:rabbitmq=false", "--Coworkee:Deploy:Tools:prometheus=false"]);

        var asked = new List<string>();
        var known = DeploySummary.Known(["SHOP_ADMIN_EMAIL", "SHOP_SMTP_HOST", "SHOP_SMTP_PORT", "POSTGRES_PASSWORD"], new Dictionary<string, string> { ["SHOP_SMTP_PORT"] = "587" },
            k => k == "SHOP_SMTP_HOST" ? "smtp.example.com" : null, null, k => { asked.Add(k); return "ada@example.com"; });

        known["SHOP_ADMIN_EMAIL"].ShouldBe("ada@example.com");
        known["SHOP_SMTP_HOST"].ShouldBe("smtp.example.com");
        known["SHOP_SMTP_PORT"].ShouldBe("587");
        asked.ShouldBe(["SHOP_ADMIN_EMAIL"]);
        DeploySummary.Known(["SHOP_ADMIN_EMAIL"], new Dictionary<string, string>(), _ => null, "grace@example.com", null)["SHOP_ADMIN_EMAIL"].ShouldBe("grace@example.com");
    }

    [Theory]
    [InlineData("componentType: 'AspireDashboard'", "https://aspire-dashboard.ext.happy-hill-1a2b.germanywestcentral.azurecontainerapps.io")]
    [InlineData("componentType: 'Other'", null)]
    public void The_record_of_a_container_apps_deployment_names_its_dashboard_when_the_bicep_deploys_one(string component, string? expected)
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("aca/aca.bicep"), $@"resource aspireDashboard 'Microsoft.App/managedEnvironments/dotNetComponents@2025-10-02-preview' = {{
  properties: {{
    {component}
  }}
}}");
        var urls = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["shop-web"] = "https://shop-web.happy-hill-1a2b.germanywestcentral.azurecontainerapps.io" };

        AzureDeploy.AddDashboard(urls, folder.Path);

        urls.GetValueOrDefault(Deployments.DashboardKey).ShouldBe(expected);
        urls.Count.ShouldBe(expected is null ? 1 : 2);
    }

    [Fact]
    public void A_one_replica_app_with_files_on_a_share_gets_its_old_revisions_stopped_so_the_newest_can_start()
    {
        // Loki's new revision failed on the WAL its old revision still wrote, and Container Apps kept the old one until the new one was ready
        const string active = """
            [{"name":"loki--0000074","created":"2026-12-22T03:55:46+00:00"},{"name":"loki--0000073","created":"2026-12-21T21:48:49+00:00"},
             {"name":"loki--0000072","created":"2026-12-20T19:30:35+00:00"}]
            """;

        var (old, newest) = AzureDeploy.Superseded(active);

        newest.ShouldBe("loki--0000074");
        old.ShouldBe(["loki--0000072", "loki--0000073"], ignoreOrder: true);
        AzureDeploy.Superseded("""[{"name":"loki--0000074","created":"2026-12-22T03:55:46+00:00"}]""").Old.ShouldBeEmpty();
        AzureDeploy.Superseded("").Old.ShouldBeEmpty();
    }

    [Fact]
    public async Task Empty_parameters_stay_out_of_the_deployment_state_because_aspire_would_wait_for_them()
    {
        using var folder = new TempFolder();
        folder.File("src/Shop.AppHost/Shop.AppHost.csproj");
        folder.File("Shop.slnx");
        var solution = Solution.Find(folder.Path);
        var state = AzureDeploy.StatePath(solution);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(state)!);
            await File.WriteAllTextAsync(state, """{ "Parameters:shop-smtp-host": "", "Parameters:shop-smtp-from": "" }""", TestContext.Current.CancellationToken);

            await AzureDeploy.PrepareStateAsync(solution, new Dictionary<string, string> { ["shop-smtp-host"] = "", ["shop-admin-email"] = "ada@example.com" },
                TestContext.Current.CancellationToken);

            var text = await File.ReadAllTextAsync(state, TestContext.Current.CancellationToken);
            text.ShouldContain("\"Parameters:shop-admin-email\": \"ada@example.com\"");
            text.ShouldNotContain("shop-smtp-host");
            text.ShouldNotContain("shop-smtp-from");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(state)!, recursive: true);
        }
    }

    [Fact]
    public void The_summary_lists_each_loopback_port_with_its_public_address_and_how_to_sign_in()
    {
        const string compose = """
            services:
              keycloak:
                ports:
                  - "127.0.0.1:8090:8080"
              shop-web:
                ports:
                  - "127.0.0.1:8082:8080"
              postgres:
                expose:
                  - "5432"
            """;
        var values = new Dictionary<string, string>
        {
            ["SHOP_WEB_URL"] = "https://shop.example.com", ["SHOP_KEYCLOAK_URL"] = "", ["SHOP_ADMIN_EMAIL"] = "ada@example.com", ["SHOP_ADMIN_PASSWORD"] = "Pw1-x", ["KEYCLOAK_PASSWORD"] = "k",
        };

        var lines = DeploySummary.Addresses(compose, values, "Shop").ToList();

        lines.Count.ShouldBe(2);
        lines[0].ShouldContain("127.0.0.1:8090");
        lines[0].ShouldContain("SHOP_KEYCLOAK_URL=(not set yet)");
        lines[1].ShouldContain("SHOP_WEB_URL=https://shop.example.com");
        var credentials = string.Join(' ', DeploySummary.Credentials(values));
        credentials.ShouldContain("ada@example.com");
        credentials.ShouldContain("Pw1-x");
        credentials.ShouldContain("KEYCLOAK_PASSWORD");
        credentials.ShouldNotContain("setup token");
        string.Join(' ', DeploySummary.Credentials(new Dictionary<string, string> { ["SHOP_ADMIN_EMAIL"] = "", ["SHOP_SETUP_TOKEN"] = "tok-1" }))
            .ShouldContain("setup token tok-1 (SHOP_SETUP_TOKEN");
    }

    [Fact]
    public void The_public_addresses_of_a_bicep_or_helm_output_are_listed()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("grafana/grafana.bicep"), "param shop_grafana_url_value string param shop_keycloak_url_value string");
        File.WriteAllText(folder.File("values.yaml"), "shop_web_url: \"\"");

        DeploySummary.PublicAddresses(folder.Path).ShouldBe(["shop_grafana_url", "shop_keycloak_url", "shop_web_url"]);
    }

    [Theory]
    [InlineData("deploy compose --without grafana webdatastudio --with mailpit --admin-email ada@example.com")]
    [InlineData("deploy")]
    [InlineData("deploy compose -o out --no-build")]
    [InlineData("deploy azure")]
    [InlineData("deploy k8s")]
    [InlineData("deploy azure --apply -g rg-shop -l westeurope --subscription sub-3 --own-azure-sign-in")]
    [InlineData("deploy azure --apply -g rg-shop -l westeurope --own-azure-sign-in false")]
    public void Deploy_accepts_the_targets(string args) => CliApp.Build().Parse(args).Errors.ShouldBeEmpty();

    [Fact]
    public void The_own_azure_sign_in_of_an_app_lives_under_the_user_profile_one_folder_per_app()
    {
        using var folder = new TempFolder();
        var shop = Directory.CreateDirectory(Path.Combine(folder.Path, "Shop")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(folder.Path, "Other", "Shop")).FullName;

        var dir = Deployments.AzureConfigDir(shop);

        dir.ShouldStartWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".coworkee", "azure", "Shop-"));
        dir.ShouldNotStartWith(shop);
        Deployments.AzureConfigDir(shop + Path.DirectorySeparatorChar).ShouldBe(dir);
        Deployments.AzureConfigDir(other).ShouldNotBe(dir);
    }

    [Fact]
    public async Task The_record_keeps_the_own_sign_in_and_an_update_without_the_switch_uses_it_again()
    {
        using var folder = new TempFolder();
        folder.File("src/Shop.AppHost/Shop.AppHost.csproj");
        folder.File("Shop.slnx");
        var solution = Solution.Find(folder.Path);
        await Deployments.WriteAsync(solution.Root, new DeploymentRecord("prod", "azure", "sub-3", "tenant-2", "rg-shop", "westeurope", "guest@customer.com", DateTimeOffset.Now,
            new Dictionary<string, string>()) { OwnAzureSignIn = true }, TestContext.Current.CancellationToken);
        File.ReadAllText(Deployments.RecordPath(solution.Root, "prod")).ShouldContain("\"ownAzureSignIn\": true");
        File.ReadAllText(Deployments.RecordPath(solution.Root, "prod")).ShouldNotContain(".coworkee");
        var before = Environment.GetEnvironmentVariable(Deployments.AzureConfigDirVariable);
        try
        {
            Environment.SetEnvironmentVariable(Deployments.AzureConfigDirVariable, null);
            AzureDeploy.UseSignIn(solution, new AzureDeploy.Target("rg-shop", "westeurope", "sub-3", "prod", OwnSignIn: false)).OwnSignIn.ShouldBe(false);
            Environment.GetEnvironmentVariable(Deployments.AzureConfigDirVariable).ShouldBeNull();
            AzureDeploy.UseSignIn(solution, new AzureDeploy.Target("rg-shop", "westeurope", "sub-3", "other")).OwnSignIn.ShouldBe(false);
            Environment.GetEnvironmentVariable(Deployments.AzureConfigDirVariable).ShouldBeNull();

            // every process the CLI starts (az, the app host and its Azure CLI credential) inherits the folder
            AzureDeploy.UseSignIn(solution, new AzureDeploy.Target("rg-shop", "westeurope", "sub-3", "prod")).OwnSignIn.ShouldBe(true);
            Environment.GetEnvironmentVariable(Deployments.AzureConfigDirVariable).ShouldBe(Deployments.AzureConfigDir(solution.Root));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Deployments.AzureConfigDirVariable, before);
        }
    }

    [Fact]
    public void A_record_written_before_the_own_sign_in_uses_the_global_one()
    {
        using var folder = new TempFolder();
        var file = folder.File("prod.json");
        File.WriteAllText(file, """{ "name": "prod", "target": "azure", "subscriptionId": "sub-1", "tenantId": "t", "resourceGroup": "rg", "location": "l", "account": "a", "deployedAt": "2026-11-08T10:15:00+01:00", "urls": {} }""");

        Deployments.Read(file)!.OwnAzureSignIn.ShouldBeFalse();
    }

    [Fact]
    public void Deploy_rejects_unknown_targets() => CliApp.Build().Parse("deploy heroku").Errors.ShouldNotBeEmpty();

    [Fact]
    public void Deploy_rejects_unknown_tools() => CliApp.Build().Parse("deploy --without jenkins").Errors.ShouldNotBeEmpty();

    [Fact]
    public void The_env_gets_secrets_ports_images_and_certificates_but_no_guessed_addresses()
    {
        var values = ComposeEnv.Values(ComposeEnv.Fill(Env, new Dictionary<string, string>(), "Shop"));

        values["POSTGRES_PASSWORD"].Length.ShouldBe(40);
        values["SHOP_SETUP_TOKEN"].Length.ShouldBe(40);
        values["SHOP_API_IMAGE"].ShouldBe("shop-api:latest");
        values["SHOP_API_PORT"].ShouldBe("8080");
        values["SHOP_WEB_URL"].ShouldBeEmpty();
        using var certificate = X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(values["SHOP_SIGNING_CERTIFICATE"]), null);
        certificate.HasPrivateKey.ShouldBeTrue();
        ComposeEnv.Images(Env).ShouldBe(["shop-api", "grafana"]);
        values["GRAFANA_IMAGE"].ShouldBe("shop-grafana:latest");
        values["SHOP_ADMIN_EMAIL"].ShouldBe("admin@shop.local");
        values["SHOP_ADMIN_PASSWORD"].ShouldSatisfyAllConditions(p => p.Any(char.IsUpper).ShouldBeTrue(), p => p.Any(char.IsLower).ShouldBeTrue(),
            p => p.Any(char.IsDigit).ShouldBeTrue(), p => p.Any(c => !char.IsLetterOrDigit(c)).ShouldBeTrue());
        values["SHOP_SMTP_PORT"].ShouldBeEmpty();
        values["SHOP_SMTP_PASSWORD"].ShouldBeEmpty();
        Base64Url.DecodeFromChars(values["SHOP_PUSH_PUBLIC_KEY"]).Length.ShouldBe(65);
        Base64Url.DecodeFromChars(values["SHOP_PUSH_PRIVATE_KEY"]).Length.ShouldBe(32);
    }

    [Fact]
    public void Cookie_secrets_of_the_sign_in_proxies_have_a_length_oauth2_proxy_takes()
    {
        var values = ComposeEnv.Generate(["SIGNOZ_SIGNIN_COOKIE_SECRET", "SHOP_KIBANA_COOKIE_SECRET", "SHOP_SIGNOZ_SECRET"], "Shop");

        values["SIGNOZ_SIGNIN_COOKIE_SECRET"].Length.ShouldBe(32);
        values["SHOP_KIBANA_COOKIE_SECRET"].Length.ShouldBe(32);
        values["SHOP_SIGNOZ_SECRET"].Length.ShouldBe(40);
    }

    [Fact]
    public void The_livekit_server_of_chat_calls_gets_a_generated_key_and_a_secret_long_enough_for_livekit()
    {
        var values = ComposeEnv.Generate(["SHOP_LIVEKIT_KEY", "SHOP_LIVEKIT_SECRET", "SHOP_LIVEKIT_URL"], "Shop");

        values["SHOP_LIVEKIT_KEY"].ShouldMatch("^API[0-9a-f]{16}$");
        values["SHOP_LIVEKIT_SECRET"].Length.ShouldBeGreaterThanOrEqualTo(32);
        values["SHOP_LIVEKIT_URL"].ShouldBeEmpty("the public address behind the host's TLS proxy is asked for");
        AzureDeploy.Generated("shop-livekit-key").ShouldBeTrue();
        AzureDeploy.Generated("shop-livekit-secret").ShouldBeTrue();
    }

    [Theory]
    [InlineData("shop-n8n-encryption-key")]
    [InlineData("shop-n8n-api-key")]
    [InlineData("shop-n8n-public-api-key")]
    [InlineData("shop-openwebui-secret-key")]
    [InlineData("shop-keycloak-client-secret")]
    public void Azure_generates_the_keys_and_secrets_of_the_tools(string parameter)
    {
        AzureDeploy.Generated(parameter).ShouldBeTrue();
        var key = parameter.ToUpperInvariant().Replace('-', '_');
        ComposeEnv.Generate([key], "Shop")[key].ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void Values_of_an_earlier_run_and_set_values_are_kept()
    {
        var env = Env.Replace("SHOP_WEB_URL=", "SHOP_WEB_URL=https://shop.example.com");

        var values = ComposeEnv.Values(ComposeEnv.Fill(env, new Dictionary<string, string> { ["POSTGRES_PASSWORD"] = "kept" }, "Shop"));

        values["POSTGRES_PASSWORD"].ShouldBe("kept");
        values["SHOP_WEB_URL"].ShouldBe("https://shop.example.com");
    }

    [Fact]
    public void The_helm_chart_reads_dotted_keys_with_index_and_runs_the_migrations_as_a_job()
    {
        KubernetesChart.IndexDottedKeys("a: \"{{ .Values.config.shop_api.Coworkee__Settings__Defaults__Ai.Provider }}\" b: \"{{ .Values.config.shop_api.HTTP_PORTS }}\"")
            .ShouldBe("a: \"{{ index .Values.config.shop_api \"Coworkee__Settings__Defaults__Ai.Provider\" }}\" b: \"{{ .Values.config.shop_api.HTTP_PORTS }}\"");

        var job = KubernetesChart.AsJob("""
            ---
            apiVersion: "apps/v1"
            kind: "Deployment"
            metadata:
              name: "shop-migrations-deployment"
            spec:
              template:
                metadata:
                  labels:
                    app: "x"
                spec:
                  containers:
                    - name: "shop-migrations"
              selector:
                matchLabels:
                  app: "x"
              replicas: 1
            """);

        job.ShouldContain("kind: \"Job\"");
        job.ShouldContain("name: \"shop-migrations-job\"");
        job.ShouldContain("restartPolicy: \"OnFailure\"");
        job.ShouldContain("helm.sh/hook: \"post-install,post-upgrade\"");
        job.ShouldNotContain("replicas");
        job.ShouldNotContain("selector");
        Should.Throw<CliException>(() => KubernetesChart.AsJob("kind: Service"));
    }
}
