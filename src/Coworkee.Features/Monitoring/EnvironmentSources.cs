using System.Text.Json;
using Coworkee.Contracts.Monitoring;
using Microsoft.Extensions.Logging;

namespace Coworkee.Features.Monitoring;

/// <summary>Reads the resources from the first available source; a failing one (Azure not answering, role missing) falls back to the next.</summary>
internal sealed partial class EnvironmentSources(IEnumerable<IEnvironmentSource> sources, ILogger<EnvironmentSources> logger)
{
    public async Task<(IEnvironmentSource Source, IReadOnlyList<EnvironmentResource> Resources, EnvironmentSourceState State)> LoadAsync(CancellationToken ct)
    {
        var failed = false;
        foreach (var source in sources.Where(s => s.IsAvailable))
        {
            try
            {
                return (source, await source.ListAsync(ct), failed ? EnvironmentSourceState.AzureFailed : source.State);
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException
                                               || (exception is TaskCanceledException && !ct.IsCancellationRequested))
            {
                // the status only: an answer's body may echo details of the deployment
                LogFailed(source.GetType().Name, (exception as HttpRequestException)?.StatusCode is { } status ? (int)status : null);
                failed = true;
            }
        }

        throw new InvalidOperationException("No environment source is available.");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The environment source {Source} failed (status {Status}); the next one answers")]
    private partial void LogFailed(string source, int? status);
}
