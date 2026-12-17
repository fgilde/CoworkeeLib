using Aspire.Hosting.ApplicationModel;
using Coworkee.Aspire.Settings;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    private IResourceBuilder<ParameterResource>? _adminPassword;
    private bool _keycloakHostname;
    private bool _toolIssuer;

    // tools only their sign-in proxy leads to: left out of the services, which list the proxy instead
    private readonly HashSet<IResource> _behindSignIn = [];

    private string AdminUser => Options.Administrator?.UserName ?? "admin";

    // a deployment never takes the development password of Options.Administrator
    private IResourceBuilder<ParameterResource> AdminPassword => _adminPassword ??= Options.Administrator is { } admin && !Publishing
        ? Builder.AddParameter($"{Name}-admin-password", admin.Password, secret: true)
        : GeneratedSecret($"{Name}-admin-password", 16);

    private void AddTools()
    {
        if (Options.GrafanaServer is { } grafana && Deploys(CoworkeeTools.Grafana))
        {
            AddGrafana(grafana);
        }

        if (Options.SigNozServer is { } signoz && Deploys(CoworkeeTools.SigNoz))
        {
            AddSigNoz(signoz);
        }

        if (Options.WebDataStudioServer is { } studio && Deploys(CoworkeeTools.WebDataStudio))
        {
            AddWebDataStudio(studio);
        }

        if (Options.N8nServer is { } n8n && Deploys(CoworkeeTools.N8n))
        {
            AddN8n(n8n);
        }

        if (Options.MidwayServer is { } midway && Deploys(CoworkeeTools.Midway))
        {
            AddMidway(midway);
        }

        if (Options.UptimeKumaServer is { } kuma && Deploys(CoworkeeTools.UptimeKuma))
        {
            AddUptimeKuma(kuma);
        }

        if (Options.StirlingPdfServer is { } stirling && Deploys(CoworkeeTools.StirlingPdf))
        {
            AddStirlingPdf(stirling);
        }
    }

    private void AddToolsSignIn()
    {
        if (Grafana is { } grafana)
        {
            AddGrafanaSignIn(grafana);
        }

        if (SigNoz is { } signoz)
        {
            AddSigNozSignIn(signoz);
        }

        if (WebDataStudio is { } studio)
        {
            AddWebDataStudioSignIn(studio);
        }

        if (Grafana is not null && Deploys(CoworkeeTools.Prometheus) && Builder.Resources.OfType<Nextended.Aspire.Hosting.Grafana.PrometheusResource>().FirstOrDefault() is { } prometheus)
        {
            AddSignInProxy(CoworkeeTools.Prometheus, "Prometheus", prometheus.HttpEndpoint);
        }

        if (RabbitMq is { } rabbitMq && Deploys(CoworkeeTools.RabbitMq))
        {
            AddRabbitMqSingleSignOn(rabbitMq);
        }

        AddRedisToolsSignIn();

        if (N8n is { } n8n)
        {
            AddN8nSignIn(n8n);
        }

        if (Midway is { } midway)
        {
            AddMidwaySignIn(midway);
        }

        if (UptimeKuma is { } kuma)
        {
            AddUptimeKumaSignIn(kuma);
        }

        if (StirlingPdf is { } stirling)
        {
            AddStirlingPdfSignIn(stirling);
        }
    }

    /// <summary>
    /// oauth2-proxy <c>{tool}-signin</c> (Kibana's: <c>kibana</c>) in front of a tool without a single sign-on of its own: the browser signs in at the app's auth
    /// server, administrators of the system organisation only. The proxy is the tool's way in: its address leaves the dashboard and the services, a deployment
    /// publishes the proxy alone.
    /// </summary>
    /// <param name="postLogoutPath">A path of the proxy the auth server may send the browser to after its sign-out (<c>post_logout_redirect_uri</c>).</param>
    /// <param name="permission">Instead of the administrators of the system organisation: users of every organisation who hold this permission.</param>
    private IResourceBuilder<ContainerResource> AddSignInProxy(string tool, string displayName, EndpointReference upstream, string? name = null, string? postLogoutPath = null,
        string? permission = null)
    {
        var auth = AuthServer!;
        var target = Builder.CreateResourceBuilder(upstream.Resource);
        _behindSignIn.Add(upstream.Resource);
        target.WithUrls(context => context.Urls.RemoveAll(u => u.Endpoint?.EndpointName == upstream.EndpointName));
        // other resources link the tool too: Aspire's Redis tools add "Manage (Commander)" and "Manage (Insights)" to the Redis container before the start; this
        // subscriber comes after theirs, so its callback runs after the one that adds the link
        Builder.Eventing.Subscribe<BeforeStartEvent>((e, _) =>
        {
            foreach (var resource in e.Model.Resources.Where(r => r != upstream.Resource && r.Annotations.OfType<ResourceUrlsCallbackAnnotation>().Any()))
            {
                Builder.CreateResourceBuilder(resource).WithUrls(context => context.Urls.RemoveAll(u => u.Endpoint?.Resource == upstream.Resource));
            }

            return Task.CompletedTask;
        });
        // Aspire keeps the Redis tools out of a deployment; behind the proxy they may go along
        upstream.Resource.Annotations.Remove(ManifestPublishingCallbackAnnotation.Ignore);

        var proxy = Builder.AddContainer(name ?? $"{tool}-signin", SignInProxyImage, SignInProxyTag)
            .WithImageRegistry("quay.io")
            .WithHttpEndpoint(targetPort: 4180, name: "http")
            .WithUrlForEndpoint("http", u => u.DisplayText = displayName)
            .WaitFor(target)
            .WaitFor(auth);
        var url = ToolUrl(proxy);
        var (clientId, secret) = AddToolClient(tool, displayName, ReferenceExpression.Create($"{url}/oauth2/callback"),
            postLogoutPath is null ? null : ReferenceExpression.Create($"{url}{postLogoutPath}"), permission);
        // the proxy redeems the code over the container network while running, at the public address deployed
        var backchannel = PublicUrl(auth);
        proxy.WithEnvironment("OAUTH2_PROXY_PROVIDER", "oidc")
            .WithEnvironment("OAUTH2_PROXY_PROVIDER_DISPLAY_NAME", Title)
            .WithEnvironment("OAUTH2_PROXY_CLIENT_ID", clientId)
            .WithEnvironment("OAUTH2_PROXY_CLIENT_SECRET", secret)
            .WithEnvironment("OAUTH2_PROXY_CODE_CHALLENGE_METHOD", "S256")
            // a refresh token, used every few minutes: the auth server checks the user again (still an administrator of the system organisation, active,
            // session not ended), so losing the role or the account ends the tool's session within minutes instead of the cookie's 7 days
            .WithEnvironment("OAUTH2_PROXY_SCOPE", "openid profile email offline_access")
            .WithEnvironment("OAUTH2_PROXY_COOKIE_REFRESH", SignInProxyRefresh)
            .WithEnvironment("OAUTH2_PROXY_SKIP_OIDC_DISCOVERY", "true")
            .WithEnvironment("OAUTH2_PROXY_REDEEM_URL", ReferenceExpression.Create($"{backchannel}/connect/token"))
            .WithEnvironment("OAUTH2_PROXY_OIDC_JWKS_URL", ReferenceExpression.Create($"{backchannel}/.well-known/jwks"))
            // the auth server issues no email_verified; it decides who gets in (SystemAdministratorsOnly)
            .WithEnvironment("OAUTH2_PROXY_INSECURE_OIDC_ALLOW_UNVERIFIED_EMAIL", "true")
            .WithEnvironment("OAUTH2_PROXY_EMAIL_DOMAINS", "*")
            .WithEnvironment("OAUTH2_PROXY_SKIP_PROVIDER_BUTTON", "true")
            .WithEnvironment("OAUTH2_PROXY_UPSTREAMS", Http(upstream))
            // the tool gets its own host name: Azure Container Apps routes by host and answers the proxy's public one with 404
            .WithEnvironment("OAUTH2_PROXY_PASS_HOST_HEADER", "false")
            .WithEnvironment("OAUTH2_PROXY_HTTP_ADDRESS", "0.0.0.0:4180")
            .WithEnvironment("OAUTH2_PROXY_COOKIE_SECRET", GeneratedSecret($"{clientId}-cookie-secret", 32))
            // browsers send cookies to every port of localhost
            .WithEnvironment("OAUTH2_PROXY_COOKIE_NAME", $"_{Name}_{tool}")
            .WithEnvironment("OAUTH2_PROXY_COOKIE_SECURE", Publishing ? "true" : "false")
            .WithEnvironment("OAUTH2_PROXY_REVERSE_PROXY", Publishing ? "true" : "false");
        // the browser's addresses: inside the container the endpoints would resolve to the container network (aspire.dev.internal, kibana.dev.internal);
        // the issuer is the browser's address of the auth server as well (Coworkee:Auth:Issuer), with the slash OpenIddict puts into iss
        WithAuthBrowserUrl(proxy, "OAUTH2_PROXY_OIDC_ISSUER_URL", "/");
        WithAuthBrowserUrl(proxy, "OAUTH2_PROXY_LOGIN_URL", "/connect/authorize");
        WithBrowserUrl(proxy, "OAUTH2_PROXY_REDIRECT_URL", "/oauth2/callback");
        return proxy;
    }

    /// <summary>How often the sign-in proxies refresh a session at the auth server (oauth2-proxy's <c>--cookie-refresh</c>).</summary>
    public const string SignInProxyRefresh = "5m";

    // oauth2-proxy takes http(s) upstreams only; Nextended's observability stack declares its endpoints as tcp when publishing (Prometheus at tcp://prometheus:9090)
    private static ReferenceExpression Http(EndpointReference endpoint) =>
        endpoint.EndpointAnnotation.UriScheme == "tcp"
            ? ReferenceExpression.Create($"http://{endpoint.Property(EndpointProperty.Host)}:{endpoint.Property(EndpointProperty.Port)}")
            : ReferenceExpression.Create($"{endpoint}");

    /// <summary>
    /// Keycloak names itself by the browser's address (KC_HOSTNAME), whoever asks, so tokens fetched over the container network
    /// carry the same issuer as those of the auth server.
    /// </summary>
    private void NameKeycloakByItsBrowserAddress()
    {
        var keycloak = RequireKeycloak(nameof(NameKeycloakByItsBrowserAddress));
        var http = keycloak.GetEndpoint("http");
        if (!_keycloakHostname)
        {
            _keycloakHostname = true;
            keycloak.WithEnvironment("KC_HOSTNAME_BACKCHANNEL_DYNAMIC", "true");
            if (Publishing)
            {
                keycloak.WithEnvironment("KC_HOSTNAME", ToolUrl(keycloak));
            }
            else
            {
                keycloak.WithEnvironment(context => context.EnvironmentVariables["KC_HOSTNAME"] = http.Url);
            }
        }
    }

    /// <summary>
    /// A client of the auth server for a tool with a sign-in of its own (Grafana, WebDataStudio, AspireUI, the sign-in proxies of Kibana and others): confidential, not in the launcher,
    /// administrators of the system organisation only. While running, the auth server then names itself by the browser's address and gives containers
    /// the token endpoint by theirs (<see cref="Coworkee.Contracts.Configuration.AuthServerOptions.DynamicBackchannel"/>).
    /// </summary>
    private (string ClientId, IResourceBuilder<ParameterResource> Secret) AddToolClient(string tool, string displayName, ReferenceExpression redirectUri, ReferenceExpression? postLogoutRedirectUri = null,
        string? permission = null)
    {
        var (clientId, index) = AddPublicToolClient(tool, displayName, redirectUri, permission);
        var secret = GeneratedSecret($"{clientId}-secret", 32);
        AuthServer!.WithSetting(s => s.Coworkee.Auth.Clients[index].ClientSecret, secret);
        if (postLogoutRedirectUri is not null)
        {
            AuthServer!.WithSetting(s => s.Coworkee.Auth.Clients[index].PostLogoutRedirectUris[0], postLogoutRedirectUri);
        }

        return (clientId, secret);
    }

    /// <summary>The client of <see cref="AddToolClient"/> without a secret, for a tool that signs in in the browser (PKCE); its index among the clients.</summary>
    /// <param name="permission">Who may sign in instead of the administrators of the system organisation (<see cref="Coworkee.Contracts.Configuration.AuthClientOptions.Permission"/>).</param>
    private (string ClientId, int Index) AddPublicToolClient(string tool, string displayName, ReferenceExpression redirectUri, string? permission = null)
    {
        var auth = AuthServer!;
        var clientId = $"{Name}-{tool}";
        var index = _bffClients++;
        auth.WithSetting(s => s.Coworkee.Auth.Clients[index].ClientId, clientId)
            .WithSetting(s => s.Coworkee.Auth.Clients[index].DisplayName, $"{Title} ({displayName})")
            .WithSetting(s => s.Coworkee.Auth.Clients[index].RedirectUris[0], redirectUri)
            .WithSetting(s => s.Coworkee.Auth.Clients[index].ShowInLauncher, false)
            .WithSetting(s => s.Coworkee.Auth.Clients[index].SystemAdministratorsOnly, permission is null);
        if (permission is not null)
        {
            auth.WithSetting(s => s.Coworkee.Auth.Clients[index].Permission, permission);
        }

        if (!Publishing && !_toolIssuer)
        {
            _toolIssuer = true;
            auth.WithSetting(s => s.Coworkee.Auth.Issuer, PublicUrl(auth))
                .WithSetting(s => s.Coworkee.Auth.DynamicBackchannel, true);
        }

        return (clientId, index);
    }

    /// <summary>An address of the auth server as the browser knows it; in a container's environment <see cref="PublicUrl"/> names the container network while running.</summary>
    private void WithAuthBrowserUrl<T>(IResourceBuilder<T> resource, string variable, string path)
        where T : IResourceWithEnvironment
    {
        var auth = AuthServer!;
        if (Publishing)
        {
            resource.WithEnvironment(variable, ReferenceExpression.Create($"{PublicUrl(auth)}{path}"));
        }
        else
        {
            var https = auth.GetEndpoint("https");
            resource.WithEnvironment(context => context.EnvironmentVariables[variable] = $"{https.Url}{path}");
        }
    }

    // the address the browser knows the tool by; inside the container its own endpoint would resolve to the container network while running
    private void WithBrowserUrl(IResourceBuilder<ContainerResource> tool, string variable, string path)
    {
        if (Publishing)
        {
            tool.WithEnvironment(variable, ReferenceExpression.Create($"{ToolUrl(tool)}{path}"));
        }
        else
        {
            var http = tool.GetEndpoint("http");
            tool.WithEnvironment(context => context.EnvironmentVariables[variable] = $"{http.Url}{path}");
        }
    }
}
