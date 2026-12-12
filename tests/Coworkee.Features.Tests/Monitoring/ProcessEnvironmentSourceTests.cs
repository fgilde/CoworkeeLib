using Coworkee.Contracts.Monitoring;
using Coworkee.Features.Monitoring;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Features.Tests.Monitoring;

public sealed class ProcessEnvironmentSourceTests
{
    [Fact]
    public async Task The_own_process_is_one_project_with_its_variables()
    {
        Environment.SetEnvironmentVariable("CW_TEST_PLAIN", "a");
        var source = new ProcessEnvironmentSource(Configuration(("OTEL_SERVICE_NAME", "demo-api")));

        var resource = (await source.ListAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        source.IsAvailable.ShouldBeTrue();
        resource.Name.ShouldBe("demo-api");
        resource.Kind.ShouldBe(EnvironmentResourceKind.Project);
        resource.Variables.Single(v => v.Name == "CW_TEST_PLAIN").Value.ShouldBe("a");
        (await source.ValueAsync(resource, resource.Variables.Single(v => v.Name == "CW_TEST_PLAIN"), TestContext.Current.CancellationToken)).ShouldBe("a");
    }

    [Fact]
    public void In_container_apps_without_the_azure_source_the_state_says_so()
    {
        new ProcessEnvironmentSource(Configuration(("CONTAINER_APP_NAME", "demo-api"))).State.ShouldBe(EnvironmentSourceState.AzureOff);
        new ProcessEnvironmentSource(Configuration()).State.ShouldBe(EnvironmentSourceState.ProcessOnly);
    }

    internal static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => KeyValuePair.Create(v.Key, v.Value))).Build();
}
