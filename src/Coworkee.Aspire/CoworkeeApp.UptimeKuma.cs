using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The Uptime Kuma image the app host runs and deploys (the slim variant: SQLite, without the embedded MariaDB and Chromium).</summary>
    public const string UptimeKumaImage = "louislam/uptime-kuma";
    public const string UptimeKumaTag = "2.5.13-slim";

    /// <summary>The group of the status page that lists the app's services; the setup keeps its monitors in step on every start.</summary>
    public const string UptimeKumaStatusGroup = "Services";

    /// <summary>Uptime Kuma of <see cref="CoworkeeAppOptions.UseUptimeKuma"/>; in a deployment unless <see cref="CoworkeeTools.UptimeKuma"/> is switched off.</summary>
    public IResourceBuilder<ContainerResource>? UptimeKuma { get; private set; }

    /// <summary>oauth2-proxy in front of <see cref="UptimeKuma"/> (<c>uptimekuma-signin</c>): administrators of the system organisation; the status page passes without sign-in.</summary>
    public IResourceBuilder<ContainerResource>? UptimeKumaSignIn { get; private set; }

    /// <summary>The address of the public status page below Kuma's address: <c>/status/{app}</c>.</summary>
    public string UptimeKumaStatusPath => $"/status/{Name.ToLowerInvariant()}";

    /// <summary>What passes the sign-in proxy without sign-in: the status page with its assets and data, badges and Kuma's health check.</summary>
    public static readonly IReadOnlyList<string> UptimeKumaPublicPaths =
        ["^/status/", "^/api/status-page/", "^/api/badge/", "^/assets/", "^/upload/", "^/icon", "^/favicon.ico$", "^/apple-touch-icon", "^/manifest.json$", "^/api/entry-page$"];

    private void AddUptimeKuma(Action<IResourceBuilder<ContainerResource>> configure)
    {
        // Kuma is set up over its socket.io API by a script in its own process (UptimeKuma/setup.js): it starts the server and then creates the
        // administrator, the monitors and the status page. Passed in base64, so no shell, Compose file or Bicep template has to quote it
        var kuma = Builder.AddContainer(CoworkeeTools.UptimeKuma, UptimeKumaImage, UptimeKumaTag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: 3001, name: "http")
            .WithUrlForEndpoint("http", u => u.DisplayText = "Uptime Kuma")
            .WithArgs("node", "-e", "eval(Buffer.from(process.env.COWORKEE_KUMA_SETUP,'base64').toString())")
            .WithEnvironment("COWORKEE_KUMA_SETUP", Convert.ToBase64String(UptimeKumaSetupScript()))
            // without it Kuma asks in the browser which database to take
            .WithEnvironment("UPTIME_KUMA_DB_TYPE", "sqlite")
            .WithEnvironment("COWORKEE_KUMA_USER", AdminEmail)
            .WithEnvironment("COWORKEE_KUMA_PASSWORD", AdminPassword)
            .WithEnvironment("COWORKEE_KUMA_STATUS_SLUG", Name.ToLowerInvariant())
            .WithEnvironment("COWORKEE_KUMA_STATUS_TITLE", Title)
            .WithEnvironment("COWORKEE_KUMA_STATUS_DESCRIPTION", $"The services of {Title}");

        // ponytail: on Azure Kuma keeps its SQLite in the container: it writes in WAL mode, which needs shared memory a file share over SMB does not give
        // (like SigNoz's ClickHouse). Every start sets it up again, the uptime history starts anew; an NFS share would keep it
        if (Persistent && !(Publishing && _target == "azure"))
        {
            kuma.WithVolume($"{Name}-{CoworkeeTools.UptimeKuma}-data", "/app/data");
        }

        if (Publishing)
        {
            // the sign-in proxy is the way in; without the auth server Kuma itself gets the public address (below)
            kuma.WithEndpoint("http", e => e.IsExternal = false);
        }

        UptimeKuma = kuma;
        configure(kuma);
        // the services and the other tools come after the options: monitored when everything is there
        Builder.Eventing.Subscribe<BeforeStartEvent>((_, _) =>
        {
            WireUptimeKuma(kuma);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Uptime Kuma has no single sign-on: oauth2-proxy (<c>uptimekuma-signin</c>) signs the browser in at the auth server, administrators of the system
    /// organisation only, and Kuma behind it has its own login switched off (its setting disableAuth). The status page, its data and badges pass without sign-in.
    /// </summary>
    private void AddUptimeKumaSignIn(IResourceBuilder<ContainerResource> kuma)
    {
        UptimeKumaSignIn = AddSignInProxy(CoworkeeTools.UptimeKuma, "Uptime Kuma", kuma.GetEndpoint("http"))
            .WithEnvironment("OAUTH2_PROXY_SKIP_AUTH_ROUTES", string.Join(',', UptimeKumaPublicPaths));
        kuma.WithEnvironment("COWORKEE_KUMA_DISABLE_AUTH", "true");
    }

    /// <summary>A monitor for every service and tool of the Services page (the services' <c>/health</c>, the tools' address), and the address links point to.</summary>
    private void WireUptimeKuma(IResourceBuilder<ContainerResource> kuma)
    {
        var front = UptimeKumaSignIn ?? kuma;
        if (Publishing)
        {
            kuma.WithEnvironment("COWORKEE_KUMA_PRIMARY_URL", ToolUrl(front));
        }
        else
        {
            var http = front.GetEndpoint("http");
            kuma.WithEnvironment(context => context.EnvironmentVariables["COWORKEE_KUMA_PRIMARY_URL"] = http.Url);
        }

        var i = 0;
        foreach (var (name, url, service) in UptimeKumaMonitors())
        {
            kuma.WithEnvironment($"COWORKEE_KUMA_MONITOR_{i}_NAME", name)
                .WithEnvironment($"COWORKEE_KUMA_MONITOR_{i}_URL", url)
                // a tool counts as running with any answer below 500 (a sign-in page, a redirect), like on the Services page
                .WithEnvironment($"COWORKEE_KUMA_MONITOR_{i}_ACCEPT", service ? "200-299" : "200-499");
            i++;
        }
    }

    // the resources the Services page lists, at their addresses inside the container network (plain http, no browser address)
    private IEnumerable<(string Name, ReferenceExpression Url, bool Service)> UptimeKumaMonitors()
    {
        foreach (var resource in Builder.Resources.OfType<IResourceWithEndpoints>()
                     .Where(r => r != Migrations?.Resource && r.Name != "aspire-dashboard" && !_behindSignIn.Contains(r) && r != UptimeKuma?.Resource && r != UptimeKumaSignIn?.Resource)
                     // left out of the deployment (Midway without the auth server, ...): nothing to reach there
                     .Where(r => !Publishing || !r.Annotations.Contains(ManifestPublishingCallbackAnnotation.Ignore)))
        {
            var endpoint = resource.Annotations.OfType<EndpointAnnotation>()
                .Where(e => e.UriScheme is "http" or "https" && e.Transport != "http2" && !e.Name.Contains("grpc", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(e => e.UriScheme == "http")
                .FirstOrDefault();
            if (endpoint is null)
            {
                continue;
            }

            var service = _services.Contains(resource);
            var reference = new EndpointReference(resource, endpoint);
            yield return (CoworkeeTools.Title(resource.Name) ?? resource.Name, service ? ReferenceExpression.Create($"{reference}{Health}") : ReferenceExpression.Create($"{reference}"), service);
        }
    }

    private static byte[] UptimeKumaSetupScript()
    {
        using var stream = typeof(CoworkeeApp).Assembly.GetManifestResourceStream("UptimeKuma.setup.js")!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
