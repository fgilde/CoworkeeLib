using Aspire.Hosting.ApplicationModel;
using Coworkee.Contracts.Configuration;
using Nextended.Aspire.Hosting.N8n.Builders;
using Nextended.Aspire.Hosting.N8n.Resources;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The variable with the signing secret of the endpoints of <see cref="CoworkeeAppOptions.SendWebhooksToN8n"/> (n8n reads it as <c>$env</c>).</summary>
    public const string N8nWebhookSecretVariable = "COWORKEE_WEBHOOK_SECRET";

    /// <summary>The id of the credential with the app's API key that n8n gets (Header Auth, <c>X-Api-Key</c>); workflows refer to it by this id.</summary>
    public const string N8nApiCredentialId = "coworkeeapi00001";

    /// <summary>The id of n8n's Ollama credential when the app host runs Ollama.</summary>
    public const string N8nOllamaCredentialId = "coworkeeollama01";

    /// <summary>The id of n8n's RabbitMQ credential when the app uses RabbitMQ (<see cref="CoworkeeAppOptions.UseRabbitMq"/>).</summary>
    public const string N8nRabbitMqCredentialId = "coworkeerabbit01";

    /// <summary>The name of the API key the migrations keep for n8n (personal key of the administrator).</summary>
    public const string N8nApiKeyName = "n8n";

    /// <summary>n8n of <see cref="CoworkeeAppOptions.UseN8n"/>; in a deployment unless <see cref="CoworkeeTools.N8n"/> is switched off.</summary>
    public IResourceBuilder<N8nResource>? N8n { get; private set; }

    /// <summary>oauth2-proxy in front of <see cref="N8n"/> (<c>n8n-signin</c>): administrators of the system organisation, then signed in as n8n's owner.</summary>
    public IResourceBuilder<ContainerResource>? N8nSignIn { get; private set; }

    private IResourceBuilder<ParameterResource>? _n8nApiKey;
    private IResourceBuilder<ParameterResource>? _n8nWebhookSecret;

    // n8n's owner and the API key belong to an email address; a user name gets one
    private ReferenceExpression N8nOwnerEmail => Publishing
        ? AdminEmail
        : ReferenceExpression.Create($"{(AdminUser.Contains('@', StringComparison.Ordinal) ? AdminUser : $"{AdminUser}@{Name.ToLowerInvariant()}.local")}");

    private void AddN8n(Action<IResourceBuilder<N8nResource>> configure)
    {
        // a database of its own on the app's Postgres server; next to SQL Server or an outside database its own Postgres, next to SQLite n8n's SQLite
        var appPostgres = Options.Database is null && Options.DatabaseProvider == DatabaseProviders.Postgres;
        var n8n = Builder.AddN8n(CoworkeeTools.N8n, externalDatabase: appPostgres ? Server : null)
            // behind its sign-in proxy: no fixed host port (5678 would clash with a second app or a local n8n)
            .WithEndpoint(N8nResource.HttpEndpointName, e => e.Port = null)
            // credentials stay readable only with the same key: a generated secret, kept in the user secrets and as deploy parameter
            .WithEncryptionKey(GeneratedSecret($"{Name}-n8n-encryption-key", 32))
            .WithOwner(N8nOwnerEmail, ReferenceExpression.Create($"{AdminPassword}"), "Admin", Title)
            // workflows read the system's addresses with $env (n8n's Variables are part of its licensed edition); the signature check needs crypto
            .WithEnvironment("N8N_BLOCK_ENV_ACCESS_IN_NODE", "false")
            .WithEnvironment("NODE_FUNCTION_ALLOW_BUILTIN", "crypto");
        if (Options.Database is null && Options.DatabaseProvider == DatabaseProviders.Sqlite)
        {
            n8n.WithSqlite();
        }
        // ponytail: on Azure n8n's own Postgres keeps its data in the container (Postgres refuses the 0777 of Azure Files over SMB), like RabbitMQ; an NFS share or a managed server would keep it
        else if (!appPostgres && Persistent && _target != "azure" && n8n.GetDatabase()?.Resource.Parent is { } own)
        {
            Builder.CreateResourceBuilder(own).WithDataVolume(DataVolume("n8n-postgres"));
        }

        if (Persistent)
        {
            n8n.WithDataVolume(DataVolume(CoworkeeTools.N8n));
        }
        else
        {
            n8n.Resource.Annotations.OfType<ContainerMountAnnotation>().Where(m => m.Target == "/home/node/.n8n").ToList().ForEach(m => n8n.Resource.Annotations.Remove(m));
        }

        if (Publishing)
        {
            // the sign-in proxy is the way in; without the auth server n8n itself gets the public address (below)
            n8n.WithEndpoint(N8nResource.HttpEndpointName, e => e.IsExternal = false);
            if (_target == "azure")
            {
                // Azure Files over SMB shows every file as 0777; n8n would refuse its settings file
                n8n.WithEnvironment("N8N_ENFORCE_SETTINGS_FILE_PERMISSIONS", "false");
            }
        }

        // parameters belong in the model before the start
        _n8nApiKey = GeneratedSecret($"{Name}-n8n-api-key", 40);
        if (!Publishing && Options.N8nWebhooks.Count > 0)
        {
            _n8nWebhookSecret = GeneratedSecret($"{Name}-n8n-webhook-secret", 32);
        }

        N8n = n8n;
        configure(n8n);
        // the api, the web app and the tools of the template (Ollama) are added after the options: wired when everything is there
        Builder.Eventing.Subscribe<BeforeStartEvent>((_, _) =>
        {
            WireN8n(n8n);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// n8n's community edition has no single sign-on: oauth2-proxy (<c>n8n-signin</c>) signs the browser in at the auth server, administrators of the system
    /// organisation only, and n8n's auto-login hook signs every browser the proxy vouches for in as the owner (n8n session bound to the browser's id).
    /// Webhooks, forms and the MCP trigger pass the proxy without sign-in; n8n's "Sign out" ends the session at the auth server and at the proxy.
    /// </summary>
    private void AddN8nSignIn(IResourceBuilder<N8nResource> n8n)
    {
        var auth = AuthServer!;
        const string signOut = "/oauth2/sign_out";
        var proxy = AddSignInProxy(CoworkeeTools.N8n, "n8n", n8n.GetEndpoint(N8nResource.HttpEndpointName), postLogoutPath: signOut)
            .WithEnvironment("OAUTH2_PROXY_SKIP_AUTH_ROUTES", string.Join(',', N8nAutoLoginExtensions.ExternalPathPatterns));
        N8nSignIn = proxy;

        var clientId = $"{Name}-{CoworkeeTools.N8n}";
        // n8n asks the proxy over the container network whether the browser's cookies hold its session
        var verify = ReferenceExpression.Create($"{proxy.GetEndpoint("http")}/oauth2/auth");
        // the proxy is one hop: n8n takes the browser's address from X-Forwarded-For (rate limits, logs)
        n8n.WithEnvironment("N8N_PROXY_HOPS", "1");
        if (Publishing)
        {
            var url = ToolUrl(proxy);
            n8n.WithAutoLogin(verify, ReferenceExpression.Create($"{PublicUrl(auth)}/connect/endsession?client_id={clientId}&post_logout_redirect_uri={url}{signOut}"))
                .WithEnvironment("N8N_EDITOR_BASE_URL", url)
                .WithEnvironment("N8N_WEBHOOK_URL", url);
        }
        else
        {
            // the browser's addresses: references inside the container would resolve to the container network
            var https = auth.GetEndpoint("https");
            var http = proxy.GetEndpoint("http");
            n8n.WithAutoLogin(verify, () => $"{https.Url}/connect/endsession?client_id={clientId}&post_logout_redirect_uri={http.Url}{signOut}")
                .WithEnvironment(context =>
                {
                    context.EnvironmentVariables["N8N_EDITOR_BASE_URL"] = http.Url;
                    context.EnvironmentVariables["N8N_WEBHOOK_URL"] = http.Url;
                });
        }
    }

    /// <summary>
    /// What n8n knows of the system: the addresses of api, web app, auth server and tools (<c>$env.COWORKEE_*</c>), a credential with an API key of the app
    /// (the migrations keep the key for the administrator), Ollama and RabbitMQ credentials when the app host runs them, and the endpoints of
    /// <see cref="CoworkeeAppOptions.SendWebhooksToN8n"/> while running.
    /// </summary>
    private void WireN8n(IResourceBuilder<N8nResource> n8n)
    {
        if (Publishing && N8nSignIn is null)
        {
            // no auth server: n8n itself is the way in, with its owner's sign-in
            var url = ToolUrl(n8n);
            n8n.WithEnvironment("N8N_EDITOR_BASE_URL", url).WithEnvironment("N8N_WEBHOOK_URL", url);
        }

        var ollama = Builder.Resources.OfType<IResourceWithEndpoints>().FirstOrDefault(r => r.Name == CoworkeeTools.Ollama);
        n8n.WithEnvironment(context =>
        {
            var env = context.EnvironmentVariables;
            env["COWORKEE_APP"] = Title;
            if (_apis.FirstOrDefault() is { } api)
            {
                // the api as n8n reaches it (container network; plain http inside a deployment)
                env["COWORKEE_API_URL"] = api.GetEndpoint("http");
            }

            foreach (var (variable, service) in new[] { ("COWORKEE_WEB_URL", Web), ("COWORKEE_AUTH_URL", AuthServer) })
            {
                if (service is not null)
                {
                    // for links in messages: the browser's address
                    env[variable] = Publishing ? PublicUrl(service) : service.GetEndpoint("https").Url;
                }
            }

            if (N8nSignIn is { } proxy)
            {
                env["COWORKEE_N8N_URL"] = Publishing ? ToolUrl(proxy) : proxy.GetEndpoint("http").Url;
            }

            if (ollama is not null)
            {
                env["COWORKEE_OLLAMA_URL"] = new EndpointReference(ollama, "http");
            }

            if (_redis is { } redis)
            {
                env["COWORKEE_REDIS_HOST"] = redis.Resource.PrimaryEndpoint.Property(EndpointProperty.Host);
                env["COWORKEE_REDIS_PORT"] = redis.Resource.PrimaryEndpoint.Property(EndpointProperty.Port);
            }

            if (RabbitMq is { } rabbitMq)
            {
                env["COWORKEE_RABBITMQ_HOST"] = rabbitMq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host);
                env["COWORKEE_RABBITMQ_PORT"] = rabbitMq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port);
            }

            if (_n8nWebhookSecret is { } secret)
            {
                env[N8nWebhookSecretVariable] = secret.Resource;
            }
        });

        if (_apis.Count > 0 && Migrations is { } migrations && _n8nApiKey is not null)
        {
            // a personal key of the administrator: the migrations keep it (only its hash), n8n gets it as Header Auth credential
            var key = ReferenceExpression.Create($"cwk_{_n8nApiKey}");
            migrations.WithEnvironment($"Coworkee__ApiKeys__Provisioned__{N8nApiKeyName}__Secret", key)
                .WithEnvironment($"Coworkee__ApiKeys__Provisioned__{N8nApiKeyName}__UserEmail", N8nOwnerEmail)
                .WithEnvironment($"Coworkee__ApiKeys__Provisioned__{N8nApiKeyName}__Description", "n8n of the app host");
            n8n.WithCredential(N8nApiCredentialId, $"{Title} API", "httpHeaderAuth", new Dictionary<string, object> { ["name"] = "X-Api-Key", ["value"] = key });
        }

        if (ollama is not null)
        {
            n8n.WithCredential(N8nOllamaCredentialId, "Ollama", "ollamaApi",
                new Dictionary<string, object> { ["baseUrl"] = ReferenceExpression.Create($"{new EndpointReference(ollama, "http")}") });
        }

        if (RabbitMq is { } broker)
        {
            var endpoint = broker.Resource.PrimaryEndpoint;
            n8n.WithCredential(N8nRabbitMqCredentialId, "RabbitMQ", "rabbitmq", new Dictionary<string, object>
            {
                ["hostname"] = ReferenceExpression.Create($"{endpoint.Property(EndpointProperty.Host)}"),
                ["port"] = ReferenceExpression.Create($"{endpoint.Property(EndpointProperty.Port)}"),
                ["username"] = broker.Resource.UserNameReference,
                ["password"] = ReferenceExpression.Create($"{broker.Resource.PasswordParameter}"),
                ["vhost"] = "/",
            });
        }

        WireN8nWebhooks();
    }

    /// <summary>
    /// The endpoints of <see cref="CoworkeeAppOptions.SendWebhooksToN8n"/>, while running: the migrations keep them for the administrator, the services may
    /// deliver to n8n's local address (<c>Coworkee:Webhooks:TrustedUrls</c>: http, a port and loopback are refused otherwise).
    /// </summary>
    private void WireN8nWebhooks()
    {
        if (_n8nWebhookSecret is null || N8nSignIn is not { } proxy || Migrations is not { } migrations)
        {
            return;
        }

        var webhooks = ReferenceExpression.Create($"{proxy.GetEndpoint("http")}/webhook/");
        for (var i = 0; i < Options.N8nWebhooks.Count; i++)
        {
            var (path, events) = Options.N8nWebhooks[i];
            var prefix = $"Coworkee__Webhooks__Provisioned__n8n-{path}__";
            migrations.WithEnvironment(prefix + "Url", ReferenceExpression.Create($"{webhooks}{path}"))
                .WithEnvironment(prefix + "Secret", _n8nWebhookSecret)
                .WithEnvironment(prefix + "OwnerEmail", N8nOwnerEmail)
                .WithEnvironment(prefix + "Description", $"n8n workflow /webhook/{path} (app host, development)");
            for (var e = 0; e < events.Length; e++)
            {
                migrations.WithEnvironment($"{prefix}Events__{e}", events[e]);
            }
        }

        foreach (var service in _services.OfType<ProjectResource>().Select(Builder.CreateResourceBuilder).Append(migrations))
        {
            service.WithEnvironment("Coworkee__Webhooks__TrustedUrls__0", webhooks);
        }
    }
}
