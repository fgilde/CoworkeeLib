using System.Collections;
using System.Reflection;
using Coworkee.Contracts.Monitoring;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Features.Monitoring;

/// <summary>The API's own process: always there; locally the other resources are in the Aspire dashboard.</summary>
internal sealed class ProcessEnvironmentSource(IConfiguration configuration) : IEnvironmentSource
{
    public bool IsAvailable => true;

    public EnvironmentSourceState State => string.IsNullOrEmpty(configuration["CONTAINER_APP_NAME"]) ? EnvironmentSourceState.ProcessOnly : EnvironmentSourceState.AzureOff;

    public Task<IReadOnlyList<EnvironmentResource>> ListAsync(CancellationToken ct)
    {
        var variables = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .Select(e => new EnvironmentVariable((string)e.Key, e.Value as string)).ToList();
        // Aspire names the service after its resource
        var name = configuration["OTEL_SERVICE_NAME"] is { Length: > 0 } service ? service : Assembly.GetEntryAssembly()?.GetName().Name ?? "api";
        return Task.FromResult<IReadOnlyList<EnvironmentResource>>([new EnvironmentResource(name, EnvironmentResourceKind.Project, null, variables)]);
    }

    public Task<string?> ValueAsync(EnvironmentResource resource, EnvironmentVariable variable, CancellationToken ct) =>
        Task.FromResult(Environment.GetEnvironmentVariable(variable.Name));
}
