using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using static Coworkee.Aspire.Tests.RedisToolsTests;

namespace Coworkee.Aspire.Tests;

/// <summary>UseRabbitMq: the broker of Coworkee.EventBus.RabbitMq with its management UI behind the sign-in proxy of the auth server.</summary>
public sealed class RabbitMqTests
{
    [Fact]
    public async Task The_services_with_the_event_bus_get_the_broker_with_its_management_plugin()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq(r => r.WithEnvironment("MINE", "1")));

        AddProjects(app);
        Allocated(app.AuthServer!.Resource);

        var rabbitMq = app.RabbitMq.ShouldNotBeNull().Resource;
        rabbitMq.Name.ShouldBe("rabbitmq");
        rabbitMq.Annotations.OfType<ContainerImageAnnotation>().Single().Tag.ShouldEndWith("-management");
        rabbitMq.Annotations.OfType<EndpointAnnotation>().Single(e => e.Name == "management").IsExternal.ShouldBeFalse();
        (await Environment(rabbitMq))["MINE"].ShouldBe("1");

        var api = app.Apis[0].Resource;
        (await Environment(api))["ConnectionStrings__rabbitmq"].ShouldBe("{rabbitmq.connectionString}");
        api.Annotations.OfType<WaitAnnotation>().ShouldContain(w => w.Resource == rabbitMq);
        (await Environment(app.AuthServer!.Resource)).Keys.ShouldNotContain("ConnectionStrings__rabbitmq");
    }

    [Fact]
    public void Without_it_there_is_no_broker_and_the_app_host_may_wire_one_of_its_own()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo");

        app.RabbitMq.ShouldBeNull();
        builder.Resources.OfType<RabbitMQServerResource>().ShouldBeEmpty();
        // the wiring of app hosts made before UseRabbitMq existed
        Should.NotThrow(() => app.Modules.Add("Coworkee.EventBus.RabbitMq", (_, _) => { }));
    }

    [Fact]
    public async Task The_management_ui_signs_in_at_the_auth_server_with_rabbitmqs_own_oauth2()
    {
        var builder = DistributedApplication.CreateBuilder();
        // arguments of the configure callback do not reach the start script of the sign-on
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq(r => r.WithArgs("--mine")));

        AddProjects(app);
        Allocated(app.AuthServer!.Resource);

        builder.Resources.Select(r => r.Name).ShouldNotContain("rabbitmq-signin");
        var rabbitMq = Allocated(app.RabbitMq!.Resource);
        rabbitMq.Annotations.OfType<ContainerImageAnnotation>().Single().Tag.ShouldEndWith("-management");
        // one line, safe in every deployment's environment; the start script makes the lines
        var value = (await Environment(rabbitMq))[CoworkeeApp.RabbitMqConfVariable]!;
        value.ShouldNotContain('\n');
        var conf = value.Split(';');
        conf.ShouldContain("auth_backends.1 = rabbit_auth_backend_oauth2");
        // the services keep user and password over AMQP
        conf.ShouldContain("auth_backends.2 = internal");
        conf.ShouldContain("auth_oauth2.resource_server_id = rabbitmq");
        conf.ShouldContain("auth_oauth2.scope_aliases.1.alias = rabbitmq-admin");
        conf.ShouldContain("auth_oauth2.scope_aliases.1.scope = rabbitmq.tag:administrator rabbitmq.read:*/* rabbitmq.write:*/* rabbitmq.configure:*/*");
        conf.ShouldContain("management.oauth_enabled = true");
        // the UI offers the Coworkee sign-in only, no user and password form next to it
        conf.ShouldContain("management.oauth_disable_basic_auth = true");
        conf.ShouldContain("management.oauth_client_id = demo-rabbitmq");
        conf.ShouldContain("management.oauth_scopes = openid profile email rabbitmq-admin");
        // keys over the container network, the browser at the auth server's address on the host
        conf.ShouldContain("auth_oauth2.jwks_uri = {demo-auth.bindings.https.url}/.well-known/jwks");
        conf.ShouldContain("management.oauth_provider_url = https://localhost:8180");
        conf.ShouldContain("auth_oauth2.https.peer_verification = verify_none");
        conf.ShouldContain("auth_oauth2.https.cacertfile = /etc/ssl/certs/ca-certificates.crt");
        var args = await rabbitMq.GetArgumentValuesAsync(DistributedApplicationOperation.Publish);
        args.Length.ShouldBe(2);
        args[0].ShouldBe("-c");
        args.Last().ShouldContain($"printenv {CoworkeeApp.RabbitMqConfVariable} | tr ';' '\\n' > /etc/rabbitmq/conf.d/");
        args.Last().ShouldContain("rabbitmq-plugins enable --offline rabbitmq_auth_backend_oauth2");
        args.Last().ShouldEndWith("exec docker-entrypoint.sh rabbitmq-server");
        args.Last().ShouldNotContain("$");

        var auth = await Environment(app.AuthServer.Resource);
        var client = auth.Single(e => e.Value == "demo-rabbitmq").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");
        auth[$"{client}__ShowInLauncher"].ShouldBe("false");
        // public: the UI redeems the code in the browser with PKCE
        auth.Keys.ShouldNotContain($"{client}__ClientSecret");
        auth[$"{client}__RedirectUris__0"].ShouldBe("{rabbitmq.bindings.management.url}/js/oidc-oauth/login-callback.html");
        auth[$"{client}__PostLogoutRedirectUris__0"].ShouldBe("{rabbitmq.bindings.management.url}/");
        auth[$"{client}__Scopes__0"].ShouldBe("rabbitmq-admin");
        auth["Coworkee__Auth__ApiScopes__rabbitmq-admin"].ShouldBe("rabbitmq");
        auth.Where(e => e.Key.StartsWith("Coworkee__Cors__Origins__", StringComparison.Ordinal)).Select(e => e.Value).ShouldContain("{rabbitmq.bindings.management.url}");
        // only the auth server is called from the management UI, not the api
        (await Environment(app.Apis[0].Resource)).Where(e => e.Key.StartsWith("Coworkee__Cors__Origins__", StringComparison.Ordinal)).Select(e => e.Value).ShouldNotContain("{rabbitmq.bindings.management.url}");

        var services = await Callbacks(builder, app.Apis[0].Resource);
        services.Keys.ShouldContain("Coworkee__Services__rabbitmq__Url");
        services["Coworkee__Services__rabbitmq__Title"].ShouldBe("RabbitMQ");
    }

    [Fact]
    public async Task Without_an_auth_server_the_management_ui_keeps_the_brokers_own_login()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq());

        app.AddWorker<EventBusApi>("worker");

        var rabbitMq = app.RabbitMq.ShouldNotBeNull().Resource;
        (await Environment(rabbitMq)).Keys.ShouldNotContain(CoworkeeApp.RabbitMqConfVariable);
        rabbitMq.Annotations.OfType<ContainerImageAnnotation>().Single().Tag.ShouldEndWith("-management");
        rabbitMq.Annotations.OfType<EndpointAnnotation>().ShouldAllBe(e => !e.IsExternal);
    }

    private static void AddProjects(CoworkeeApp app)
    {
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<EventBusApi>();
        app.AddWeb<FakeProjects.Web>();
    }

    internal sealed class EventBusApi() : FakeProjects.FakeProject("Api", "Coworkee.Infrastructure", "Coworkee.EventBus.RabbitMq");
}
