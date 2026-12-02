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
    public async Task The_management_ui_signs_in_at_the_auth_server_through_its_proxy_and_keeps_its_own_login()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq());

        AddProjects(app);
        Allocated(app.AuthServer!.Resource);

        var proxy = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == "rabbitmq-signin");
        var env = await Environment(Allocated(proxy));
        env["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-rabbitmq");
        env["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{rabbitmq.bindings.management.url}");
        env["OAUTH2_PROXY_REDIRECT_URL"].ShouldBe("http://localhost:8180/oauth2/callback");
        // the management UI sends its own login (user and password of the broker) through
        env["OAUTH2_PROXY_PASS_BASIC_AUTH"].ShouldBe("false");

        var auth = await Environment(app.AuthServer.Resource);
        var client = auth.Single(e => e.Value == "demo-rabbitmq").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");
        auth[$"{client}__RedirectUris__0"].ShouldBe("{rabbitmq-signin.bindings.http.url}/oauth2/callback");

        var services = await Callbacks(builder, app.Apis[0].Resource);
        services.Keys.ShouldContain("Coworkee__Services__rabbitmq-signin__Url");
        services.Keys.ShouldNotContain("Coworkee__Services__rabbitmq__Url");
    }

    [Fact]
    public void Without_an_auth_server_the_management_ui_has_no_proxy()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRabbitMq());

        app.AddWorker<EventBusApi>("worker");

        app.RabbitMq.ShouldNotBeNull();
        builder.Resources.Select(r => r.Name).ShouldNotContain("rabbitmq-signin");
    }

    private static void AddProjects(CoworkeeApp app)
    {
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<EventBusApi>();
        app.AddWeb<FakeProjects.Web>();
    }

    private sealed class EventBusApi() : FakeProjects.FakeProject("Api", "Coworkee.Infrastructure", "Coworkee.EventBus.RabbitMq");
}
