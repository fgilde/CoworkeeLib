using System.Net.Sockets;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace Coworkee.Aspire.Tests;

/// <summary>UseChatCalls: the app's own LiveKit server, as dev container, Azure Container Instance or Compose container, or one of its own from parameters.</summary>
public sealed class ChatCallsTests
{
    private const string Url = "Coworkee__Chat__Calls__Url";
    private const string Csp = "Coworkee__Bff__SecurityHeaders__Sources__connect-src__100";

    [Fact]
    public async Task Locally_the_chat_services_get_the_livekit_dev_container()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseChatCalls());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ChatApi>();
        app.AddWeb<FakeProjects.Web>();

        var livekit = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == "livekit");
        livekit.Annotations.OfType<ContainerImageAnnotation>().Single().ShouldSatisfyAllConditions(
            image => image.Image.ShouldBe("livekit/livekit-server"), image => image.Tag.ShouldBe("v1.13"));
        (await Args(livekit)).ShouldBe(["--dev", "--bind", "0.0.0.0", "--node-ip", "127.0.0.1"]);
        var endpoints = livekit.Annotations.OfType<EndpointAnnotation>().ToDictionary(e => e.Name);
        endpoints["http"].TargetPort.ShouldBe(7880);
        // LiveKit announces the media ports with the node ip: the host must have the same ones, without Aspire's proxy in between
        (endpoints["rtc-tcp"].Port, endpoints["rtc-tcp"].IsProxied, endpoints["rtc-tcp"].Protocol).ShouldBe((7881, false, ProtocolType.Tcp));
        (endpoints["rtc-udp"].Port, endpoints["rtc-udp"].IsProxied, endpoints["rtc-udp"].Protocol).ShouldBe((7882, false, ProtocolType.Udp));

        var api = await Environment(app.Apis[0].Resource);
        api[Url].ShouldBe("ws://localhost:{livekit.bindings.http.port}");
        api["Coworkee__Chat__Calls__ApiKey"].ShouldBe("devkey");
        api["Coworkee__Chat__Calls__ApiSecret"].ShouldBe("secret");
        (await Environment(app.Migrations!.Resource)).Keys.ShouldNotContain(Url);
        (await Environment(app.AuthServer!.Resource)).Keys.ShouldNotContain(Url);
        // development allows ws://localhost:* already
        (await Environment(app.Web!.Resource)).Keys.ShouldNotContain(Csp);
    }

    [Fact]
    public async Task With_the_parameters_of_an_own_livekit_server_there_is_no_container_and_the_browser_may_connect_to_it()
    {
        var builder = DistributedApplication.CreateBuilder(["--Parameters:demo-chat-calls-url=wss://livekit.example.com", "--Parameters:demo-chat-calls-key=APIkey",
            "--Parameters:demo-chat-calls-secret=s3cret"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseChatCalls());
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ChatApi>();
        app.AddWeb<FakeProjects.Web>();

        builder.Resources.ShouldNotContain(r => r.Name == "livekit");
        var api = await Environment(app.Apis[0].Resource);
        api[Url].ShouldBe("{demo-chat-calls-url.value}");
        api["Coworkee__Chat__Calls__ApiKey"].ShouldBe("{demo-chat-calls-key.value}");
        api["Coworkee__Chat__Calls__ApiSecret"].ShouldBe("{demo-chat-calls-secret.value}");
        builder.Resources.OfType<ParameterResource>().Single(p => p.Name == "demo-chat-calls-secret").Secret.ShouldBeTrue();
        (await Environment(app.Web!.Resource))[Csp].ShouldBe("{demo-chat-calls-url.value}");
    }

    [Fact]
    public async Task On_azure_the_livekit_server_is_a_container_instance_with_udp_and_a_certificate_and_the_api_gets_its_address()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseChatCalls());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ChatApi>();
        app.AddWeb<FakeProjects.Web>();

        builder.Resources.OfType<ContainerResource>().ShouldNotContain(r => r.Name == "livekit");
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken);
        }

        var bicep = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "livekit*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        bicep.ShouldContain("Microsoft.ContainerInstance/containerGroups");
        bicep.ShouldContain("image: 'docker.io/livekit/livekit-server:v1.13'");
        bicep.ShouldContain("image: 'docker.io/livekit/caddyl4:v2.11'");
        bicep.ShouldMatch(@"port: 7882\s*protocol: 'UDP'");
        bicep.ShouldMatch(@"port: 3478\s*protocol: 'UDP'");
        bicep.ShouldMatch(@"port: 7881\s*protocol: 'TCP'");
        bicep.ShouldMatch(@"port: 443\s*protocol: 'TCP'");
        // the secret reaches the container as a secure value only
        bicep.ShouldMatch(@"@secure\(\)\s*param apiSecret string");
        bicep.ShouldMatch(@"name: 'LIVEKIT_CONFIG'\s*secureValue: config");
        // STUN sees the instance's outgoing IP, not the one it takes calls on (the first real deployment announced the wrong one): LiveKit announces
        // the IP of the instance's DNS name instead
        bicep.ShouldNotContain("use_external_ip");
        bicep.ShouldContain("""'until ip=$(getent hosts ${fqdn} | cut -d\' \' -f1) && [ -n "$ip" ]; do sleep 2; done; """);
        bicep.ShouldContain("""exec /livekit-server --node-ip "$ip"'""");
        bicep.ShouldMatch(@"command: \[\s*'sh'\s*'-c'\s*'until ip=");
        // TURN: over TLS on 443 through Caddy (PROXY protocol), on UDP 3478; relays reach the SFU over the instance's internal IP, no other private one
        bicep.ShouldContain(@"advertise_internal_ip: true\nkeys:");
        bicep.ShouldContain(@"turn:\n  enabled: true\n  domain: ${fqdn}\n  udp_port: 3478\n  tls_port: 5349\n  external_tls: true\n  proxy_protocol: true\n  deny_peer_cidrs: [168.63.129.16/32]\n'");
        bicep.ShouldContain("""own=$(hostname -i | cut -d\' \' -f1); [ -z "$own" ] || export LIVEKIT_CONFIG="$(printf \'%s\\n  allow_restricted_peer_cidrs: [%s/32]\\n\' "$LIVEKIT_CONFIG" "$own")"; """);
        bicep.ShouldMatch(@"handler: 'proxy'\s*proxy_protocol: 'v2'\s*upstreams: \[\s*\{\s*dial: \[\s*'localhost:5349'");
        bicep.ShouldMatch(@"pattern: '\^\[\^A-Z\]'");
        bicep.ShouldMatch(@"name: 'CADDY_CONFIG'\s*value: string\(caddyConfig\)");
        bicep.ShouldContain("root: '/data/caddy'");
        bicep.ShouldContain("output url string = 'wss://${livekit.properties.ipAddress.fqdn}'");
        // Caddy's certificate outlives a restart: /data on an Azure Files share in the app's resource group
        bicep.ShouldContain("Microsoft.Storage/storageAccounts/fileServices/shares");
        bicep.ShouldMatch(@"azureFile: \{\s*shareName: caddyData.name");
        bicep.ShouldMatch(@"volumeMounts: \[\s*\{\s*name: 'caddy'\s*mountPath: '/data'");

        var api = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "demo-api*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        api.ShouldMatch(@"name: 'Coworkee__Chat__Calls__Url'\s*value: livekit_outputs_url");
        api.ShouldMatch(@"name: 'Coworkee__Chat__Calls__ApiSecret'\s*secretRef: ");
        var web = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "demo-web*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        web.ShouldMatch(@"name: 'Coworkee__Bff__SecurityHeaders__Sources__connect-src__100'\s*value: livekit_outputs_url");
    }

    [Fact]
    public async Task On_docker_compose_the_livekit_container_has_its_own_key_and_publishes_the_media_ports()
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", Directory.CreateTempSubdirectory("coworkee-publish").FullName]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseChatCalls());
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ChatApi>();
        app.AddWeb<FakeProjects.Web>();

        var livekit = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == "livekit");
        (await Args(livekit)).ShouldBeEmpty("no --dev outside a local run");
        var config = (await Environment(livekit))["LIVEKIT_CONFIG"];
        config.ShouldContain("use_external_ip: true");
        config.ShouldContain("keys:\n  {demo-livekit-key.value}: {demo-livekit-secret.value}");
        builder.Resources.OfType<ParameterResource>().Single(p => p.Name == "demo-livekit-secret").Secret.ShouldBeTrue();
        var api = await Environment(app.Apis[0].Resource);
        api[Url].ShouldBe("{demo-livekit-url.value}");
        api["Coworkee__Chat__Calls__ApiKey"].ShouldBe("{demo-livekit-key.value}");
        api["Coworkee__Chat__Calls__ApiSecret"].ShouldBe("{demo-livekit-secret.value}");
        (await Environment(app.Web!.Resource))[Csp].ShouldBe("{demo-livekit-url.value}");
    }

    [Fact]
    public async Task On_kubernetes_there_is_no_livekit_server_of_the_app()
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", Directory.CreateTempSubdirectory("coworkee-publish").FullName,
            $"--{CoworkeeApp.DeployTargetSetting}=k8s"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseChatCalls());
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ChatApi>();

        builder.Resources.ShouldNotContain(r => r.Name == "livekit");
        (await Environment(app.Apis[0].Resource)).Keys.ShouldNotContain(Url);
    }

    [Fact]
    public async Task Without_it_a_chat_app_has_neither()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo");
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ChatApi>();

        builder.Resources.ShouldNotContain(r => r.Name == "livekit");
        (await Environment(app.Apis[0].Resource)).Keys.ShouldNotContain(Url);
    }

    private static async Task<List<object>> Args(ContainerResource resource)
    {
        var args = new List<object>();
        foreach (var callback in resource.Annotations.OfType<CommandLineArgsCallbackAnnotation>())
        {
            await callback.Callback(new CommandLineArgsCallbackContext(args, resource));
        }

        return args;
    }

    private static async Task<Dictionary<string, string>> Environment(IResourceWithEnvironment resource) =>
        await resource.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);

    private sealed class ChatApi() : FakeProjects.FakeProject("Api", "Coworkee.Infrastructure", "Coworkee.Realtime", "Coworkee.Chat");
}
