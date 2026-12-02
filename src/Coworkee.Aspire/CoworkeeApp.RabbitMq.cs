using Aspire.Hosting.ApplicationModel;
using Coworkee.Aspire.Modules;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The broker of <see cref="CoworkeeAppOptions.UseRabbitMq"/> with its management plugin; services with Coworkee.EventBus.RabbitMq get its connection string.</summary>
    public IResourceBuilder<RabbitMQServerResource>? RabbitMq { get; private set; }

    private void AddRabbitMq(Action<IResourceBuilder<RabbitMQServerResource>> configure)
    {
        RabbitMq = Builder.AddRabbitMQ(CoworkeeTools.RabbitMq).WithManagementPlugin();
        configure(RabbitMq);
        Modules[CoworkeeModules.EventBusRabbitMq] = (app, service) => service.WithReference(app.RabbitMq!).WaitFor(app.RabbitMq!);
    }

    /// <summary>
    /// The management UI behind the sign-in proxy. Its own OAuth 2 sign-in wants scopes in the token (rabbitmq.tag:administrator) the auth server does not issue,
    /// so behind the proxy it still asks for the broker's login (user guest, <c>rabbitmq-password</c>); the proxy passes the UI's own Authorization header through.
    /// </summary>
    private void AddRabbitMqSignIn(IResourceBuilder<RabbitMQServerResource> rabbitMq) =>
        AddSignInProxy(CoworkeeTools.RabbitMq, "RabbitMQ", rabbitMq.GetEndpoint("management"))
            .WithEnvironment("OAUTH2_PROXY_PASS_BASIC_AUTH", "false");
}
