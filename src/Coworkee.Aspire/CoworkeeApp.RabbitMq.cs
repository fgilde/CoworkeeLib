using Aspire.Hosting.ApplicationModel;
using Coworkee.Aspire.Modules;
using Coworkee.Aspire.Settings;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The resource server of RabbitMQ's OAuth 2 backend: the audience of the tokens the management UI signs in with.</summary>
    public const string RabbitMqResourceServer = "rabbitmq";

    /// <summary>
    /// The scope the auth server issues to the management UI's client only. RabbitMQ maps it to its own scopes (administrator tag, read, write and configure on
    /// every virtual host): those contain ':' and '/', which the auth server's configuration cannot take as keys.
    /// </summary>
    public const string RabbitMqAdminScope = "rabbitmq-admin";

    internal const string RabbitMqConfVariable = "COWORKEE_RABBITMQ_CONF";

    /// <summary>The broker of <see cref="CoworkeeAppOptions.UseRabbitMq"/> with its management plugin; services with Coworkee.EventBus.RabbitMq get its connection string.</summary>
    public IResourceBuilder<RabbitMQServerResource>? RabbitMq { get; private set; }

    private void AddRabbitMq(Action<IResourceBuilder<RabbitMQServerResource>> configure)
    {
        RabbitMq = Builder.AddRabbitMQ(CoworkeeTools.RabbitMq).WithManagementPlugin();
        // ponytail: on Azure the broker keeps its data in the container (a restart of the container loses the queues and the messages no consumer took yet): ACA mounts
        // Azure Files over SMB with mode 0777, and Erlang refuses the .erlang.cookie there, the node does not start. Like ClickHouse; an NFS share would keep it
        if (Persistent && _target != "azure")
        {
            RabbitMq.WithDataVolume(DataVolume(CoworkeeTools.RabbitMq));
        }

        configure(RabbitMq);
        Modules[CoworkeeModules.EventBusRabbitMq] = (app, service) => service.WithReference(app.RabbitMq!).WaitFor(app.RabbitMq!);
    }

    /// <summary>
    /// The management UI signs in at the auth server itself (RabbitMQ's OAuth 2 backend, authorization code with PKCE in the browser): a public client that alone
    /// may ask for <see cref="RabbitMqAdminScope"/>, administrators of the system organisation only. The services keep user and password over AMQP (the internal
    /// backend after OAuth 2). RabbitMQ fetches the keys over the container network, the browser goes to the auth server's public address.
    /// </summary>
    private void AddRabbitMqSingleSignOn(IResourceBuilder<RabbitMQServerResource> rabbitMq)
    {
        var auth = AuthServer!;
        var url = ToolUrl(rabbitMq, "management");
        var (clientId, index) = AddPublicToolClient(CoworkeeTools.RabbitMq, "RabbitMQ", ReferenceExpression.Create($"{url}/js/oidc-oauth/login-callback.html"));
        auth.WithSetting(s => s.Coworkee.Auth.Clients[index].PostLogoutRedirectUris[0], ReferenceExpression.Create($"{url}/"))
            .WithSettings(s => s.Coworkee.Auth.Clients[index].Scopes, RabbitMqAdminScope)
            .WithSetting(s => s.Coworkee.Auth.ApiScopes[RabbitMqAdminScope], RabbitMqResourceServer);
        // the UI reads the discovery document and redeems the code from the browser
        _authOrigins.Add(url);

        var jwks = ReferenceExpression.Create($"{PublicUrl(auth)}/.well-known/jwks");
        var https = auth.GetEndpoint("https");
        // the configuration as one single-line variable (lines separated by ';', which no line contains), safe in Compose, Bicep and Kubernetes; the script has
        // no '$' Docker Compose would take for one of its own variables
        rabbitMq.WithEnvironment(context => context.EnvironmentVariables[RabbitMqConfVariable] = RabbitMqOAuthConf(
                clientId, jwks, Publishing ? ReferenceExpression.Create($"{PublicUrl(auth)}") : ReferenceExpression.Create($"{https.Url}")))
            .WithEntrypoint("/bin/sh")
            // the sign-on owns the entrypoint and its arguments: arguments of UseRabbitMq's configure callback would break the shell line
            .WithArgs(context =>
            {
                context.Args.Clear();
                context.Args.Add("-c");
                context.Args.Add($"printenv {RabbitMqConfVariable} | tr '{RabbitMqConfSeparator}' '\\n' > /etc/rabbitmq/conf.d/90-coworkee-oauth2.conf && rabbitmq-plugins enable --offline rabbitmq_auth_backend_oauth2 && exec docker-entrypoint.sh rabbitmq-server");
            });
    }

    internal const char RabbitMqConfSeparator = ';';

    /// <summary>The CA bundle of the RabbitMQ image (Ubuntu): RabbitMQ checks the auth server's certificate against it when it fetches the keys.</summary>
    internal const string RabbitMqCaBundle = "/etc/ssl/certs/ca-certificates.crt";

    private ReferenceExpression RabbitMqOAuthConf(string clientId, ReferenceExpression jwks, ReferenceExpression browser)
    {
        string[] lines =
        [
            "auth_backends.1 = rabbit_auth_backend_oauth2",
            "auth_backends.2 = internal",
            $"auth_oauth2.resource_server_id = {RabbitMqResourceServer}",
            "auth_oauth2.preferred_username_claims.1 = email",
            $"auth_oauth2.scope_aliases.1.alias = {RabbitMqAdminScope}",
            $"auth_oauth2.scope_aliases.1.scope = {RabbitMqResourceServer}.tag:administrator {RabbitMqResourceServer}.read:*/* {RabbitMqResourceServer}.write:*/* {RabbitMqResourceServer}.configure:*/*",
            // ponytail: the development certificate of a local run is not trusted inside the container; a deployment checks the certificate of the public address
            $"auth_oauth2.https.peer_verification = {(Publishing ? "verify_peer" : "verify_none")}",
            $"auth_oauth2.https.cacertfile = {RabbitMqCaBundle}",
            // Azure Container Apps (and most hosts) serve a wildcard certificate (*.<environment>.azurecontainerapps.io), which Erlang's default host name
            // check refuses: the keys never load and every sign-in ends in "Not authorized"
            "auth_oauth2.https.hostname_verification = wildcard",
            "management.oauth_enabled = true",
            // the Coworkee sign-in only: no user and password form next to it (the services keep theirs over AMQP)
            "management.oauth_disable_basic_auth = true",
            $"management.oauth_client_id = {clientId}",
            $"management.oauth_scopes = openid profile email {RabbitMqAdminScope}",
        ];
        var conf = string.Join(RabbitMqConfSeparator, lines);
        return ReferenceExpression.Create($"{conf};auth_oauth2.jwks_uri = {jwks};management.oauth_provider_url = {browser}");
    }
}
