using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Coworkee.Aspire.Modules;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    public const string LiveKitImage = "livekit/livekit-server";

    public const string LiveKitTag = "v1.13";

    /// <summary>Caddy in front of LiveKit in the Azure Container Instance: the certificate (Let's Encrypt, ZeroSSL as fallback) for wss:// and https://.</summary>
    public const string CaddyImage = "caddy";

    public const string CaddyTag = "2";

    // single port mode (one UDP port, ICE over TCP 7881 where UDP is blocked)
    private const string LiveKitConfig = "port: 7880\nrtc:\n  tcp_port: 7881\n  udp_port: 7882\n";

    // on Docker Compose a STUN server tells the public IP of the host to announce
    private const string LiveKitComposeConfig = LiveKitConfig + "  use_external_ip: true\n";

    // in the Azure Container Instance STUN sees the outgoing IP, which is not the public IP the instance takes calls on: the container announces the IP
    // its DNS name resolves to (with use_external_ip, STUN would win over --node-ip). Bicep string, ${fqdn} is the instance's DNS name
    private const string LiveKitInstanceCommand =
        "until ip=$(getent hosts ${fqdn} | cut -d\\' \\' -f1) && [ -n \"$ip\" ]; do sleep 2; done; exec /livekit-server --node-ip \"$ip\"";

    private IResourceBuilder<ContainerResource>? _liveKit;
    private IResourceBuilder<AzureBicepResource>? _liveKitInstance;
    private (ReferenceExpression Url, ReferenceExpression Key, ReferenceExpression Secret)? _chatCalls;

    /// <summary>
    /// The LiveKit container of <see cref="CoworkeeAppOptions.UseChatCalls"/>: locally <c>--dev</c> (key devkey, secret secret), signalling on 7880 behind
    /// the proxy; in a Docker Compose deployment with the generated key and secret (<c>&lt;name&gt;-livekit-key</c>, <c>-secret</c>) and the public IP of
    /// the host found over STUN. The media ports are fixed and not proxied (7881/tcp, 7882/udp): LiveKit announces them to the browser as they are.
    /// </summary>
    public IResourceBuilder<ContainerResource> LiveKit => _liveKit ??= Configured(AddLiveKit(), Options.LiveKit);

    private IResourceBuilder<ContainerResource> AddLiveKit()
    {
        var livekit = Builder.AddContainer("livekit", LiveKitImage, LiveKitTag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: 7880, name: "http")
            .WithEndpoint(port: 7881, targetPort: 7881, scheme: "tcp", name: "rtc-tcp", isProxied: false)
            .WithEndpoint(port: 7882, targetPort: 7882, scheme: "udp", name: "rtc-udp", isProxied: false, protocol: System.Net.Sockets.ProtocolType.Udp);
        if (!Publishing)
        {
            return livekit.WithArgs("--dev", "--bind", "0.0.0.0", "--node-ip", "127.0.0.1");
        }

        var (key, secret) = LiveKitKeys();
        livekit.WithEnvironment("LIVEKIT_CONFIG", ReferenceExpression.Create($"{LiveKitComposeConfig}keys:\n  {key}: {secret}\n"));
        if (Builder.Resources.OfType<Aspire.Hosting.Docker.DockerComposeEnvironmentResource>().Any())
        {
            livekit.PublishAsDockerComposeService((_, compose) =>
            {
                compose.Ports.Clear();
                compose.Ports.Add($"127.0.0.1:{CoworkeeTools.ComposePort("livekit")}:7880");
                compose.Ports.Add("7881:7881");
                compose.Ports.Add("7882:7882/udp");
            });
        }

        return livekit;
    }

    private (IResourceBuilder<ParameterResource> Key, IResourceBuilder<ParameterResource> Secret) LiveKitKeys() =>
        (DeployParameter($"{Name}-livekit-key").WithDescription("The API key of the app's LiveKit server (chat calls); coworkee deploy generates it"),
            DeployParameter($"{Name}-livekit-secret", secret: true));

    /// <summary>
    /// The Azure Container Instance of the LiveKit server in a deployment to Azure Container Apps (which have no UDP, and TCP from outside only with a
    /// virtual network): a public IP with a DNS name (<c>livekit-&lt;hash&gt;.&lt;region&gt;.azurecontainer.io</c>), LiveKit with UDP 7882 and TCP 7881 for
    /// the media, Caddy on 80/443 with the certificate for the signalling. Caddy keeps the certificate in an Azure Files share of a storage account of
    /// its own (in the app's resource group), so a restart takes it from there instead of asking Let's Encrypt again. Output <c>url</c> is its wss:// address.
    /// </summary>
    public IResourceBuilder<AzureBicepResource> LiveKitInstance => _liveKitInstance ??= AddLiveKitInstance();

    private IResourceBuilder<AzureBicepResource> AddLiveKitInstance()
    {
        var (key, secret) = LiveKitKeys();
        return Builder.AddBicepTemplateString("livekit", LiveKitBicep)
            .WithParameter("apiKey", key)
            .WithParameter("apiSecret", secret);
    }

    internal static readonly string LiveKitBicep = $$"""
        param location string = resourceGroup().location
        param apiKey string
        @secure()
        param apiSecret string

        var label = 'livekit-${uniqueString(resourceGroup().id)}'
        var fqdn = '${label}.${location}.azurecontainer.io'
        var config = '{{LiveKitConfig.Replace("\n", "\\n")}}keys:\n  ${apiKey}: ${apiSecret}\n'

        // Caddy's certificates and ACME account (/data) outlive restarts of the container group
        resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
          name: take('livekit${uniqueString(resourceGroup().id)}', 24)
          location: location
          sku: {
            name: 'Standard_LRS'
          }
          kind: 'StorageV2'
          properties: {
            minimumTlsVersion: 'TLS1_2'
            allowBlobPublicAccess: false
            supportsHttpsTrafficOnly: true
          }
        }

        resource files 'Microsoft.Storage/storageAccounts/fileServices@2023-05-01' = {
          parent: storage
          name: 'default'
        }

        resource caddyData 'Microsoft.Storage/storageAccounts/fileServices/shares@2023-05-01' = {
          parent: files
          name: 'caddy'
          properties: {
            shareQuota: 1
          }
        }

        resource livekit 'Microsoft.ContainerInstance/containerGroups@2023-05-01' = {
          name: 'livekit'
          location: location
          properties: {
            osType: 'Linux'
            restartPolicy: 'Always'
            ipAddress: {
              type: 'Public'
              dnsNameLabel: label
              ports: [
                {
                  port: 80
                  protocol: 'TCP'
                }
                {
                  port: 443
                  protocol: 'TCP'
                }
                {
                  port: 7881
                  protocol: 'TCP'
                }
                {
                  port: 7882
                  protocol: 'UDP'
                }
              ]
            }
            volumes: [
              {
                name: 'caddy'
                azureFile: {
                  shareName: caddyData.name
                  storageAccountName: storage.name
                  storageAccountKey: storage.listKeys().keys[0].value
                }
              }
            ]
            containers: [
              {
                name: 'livekit'
                properties: {
                  image: 'docker.io/{{LiveKitImage}}:{{LiveKitTag}}'
                  command: [
                    'sh'
                    '-c'
                    '{{LiveKitInstanceCommand}}'
                  ]
                  ports: [
                    {
                      port: 7881
                      protocol: 'TCP'
                    }
                    {
                      port: 7882
                      protocol: 'UDP'
                    }
                  ]
                  environmentVariables: [
                    {
                      name: 'LIVEKIT_CONFIG'
                      secureValue: config
                    }
                  ]
                  resources: {
                    requests: {
                      cpu: 1
                      memoryInGB: 1
                    }
                  }
                }
              }
              {
                name: 'caddy'
                properties: {
                  image: 'docker.io/library/{{CaddyImage}}:{{CaddyTag}}'
                  command: [
                    'caddy'
                    'reverse-proxy'
                    '--from'
                    fqdn
                    '--to'
                    'localhost:7880'
                  ]
                  volumeMounts: [
                    {
                      name: 'caddy'
                      mountPath: '/data'
                    }
                  ]
                  ports: [
                    {
                      port: 80
                      protocol: 'TCP'
                    }
                    {
                      port: 443
                      protocol: 'TCP'
                    }
                  ]
                  resources: {
                    requests: {
                      cpu: json('0.5')
                      memoryInGB: json('0.5')
                    }
                  }
                }
              }
            ]
          }
        }

        output url string = 'wss://${livekit.properties.ipAddress.fqdn}'
        """;

    private string ChatCallsParameter(string part) => $"{Name}-chat-calls-{part}";

    private bool OwnLiveKit => !string.IsNullOrEmpty(Builder.Configuration[$"Parameters:{ChatCallsParameter("url")}"]);

    // the LiveKit server of the app: one of its own (parameters), the dev container while running, the container instance on Azure, the container on
    // Docker Compose. Kubernetes gets none (UDP host ports per node): an own server through the parameters there
    private (ReferenceExpression Url, ReferenceExpression Key, ReferenceExpression Secret)? ChatCallsServer()
    {
        if (_chatCalls is { } known)
        {
            return known;
        }

        if (OwnLiveKit)
        {
            var url = DeployParameter(ChatCallsParameter("url")).WithDescription("The wss:// address of the LiveKit server for chat calls");
            return _chatCalls = (ReferenceExpression.Create($"{url}"), ReferenceExpression.Create($"{DeployParameter(ChatCallsParameter("key"))}"),
                ReferenceExpression.Create($"{DeployParameter(ChatCallsParameter("secret"), secret: true)}"));
        }

        if (!Publishing)
        {
            var http = LiveKit.GetEndpoint("http");
            return _chatCalls = (ReferenceExpression.Create($"ws://localhost:{http.Property(EndpointProperty.Port)}"), ReferenceExpression.Create($"devkey"),
                ReferenceExpression.Create($"secret"));
        }

        if (_target == "k8s")
        {
            return null;
        }

        var (key, secret) = LiveKitKeys();
        if (_target == "azure")
        {
            return _chatCalls = (ReferenceExpression.Create($"{LiveKitInstance.GetOutput("url")}"), ReferenceExpression.Create($"{key}"), ReferenceExpression.Create($"{secret}"));
        }

        _ = LiveKit;
        var address = DeployParameter($"{Name}-livekit-url")
            .WithDescription("The public wss:// address of the LiveKit server, e.g. wss://livekit.example.com (your TLS proxy forwards it to 127.0.0.1:8105)");
        return _chatCalls = (ReferenceExpression.Create($"{address}"), ReferenceExpression.Create($"{key}"), ReferenceExpression.Create($"{secret}"));
    }

    private void WireChatCalls(IResourceBuilder<ProjectResource> service, IReadOnlySet<string> references)
    {
        if (!Options.ChatCalls || service.Resource == Migrations?.Resource || ChatCallsServer() is not { } server)
        {
            return;
        }

        if (references.Contains(CoworkeeModules.Chat))
        {
            service.WithEnvironment("Coworkee__Chat__Calls__Url", server.Url)
                .WithEnvironment("Coworkee__Chat__Calls__ApiKey", server.Key)
                .WithEnvironment("Coworkee__Chat__Calls__ApiSecret", server.Secret);
        }

        // the browser connects to LiveKit: the web host's Content-Security-Policy allows its address (development allows ws://localhost:* anyway).
        // ponytail: index 100 keeps clear of an app's own connect-src list unless it has more than 100 entries
        if ((Publishing || OwnLiveKit) && references.Contains(CoworkeeModules.Bff))
        {
            service.WithEnvironment("Coworkee__Bff__SecurityHeaders__Sources__connect-src__100", server.Url);
        }
    }
}
