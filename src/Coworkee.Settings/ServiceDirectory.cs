using Coworkee.Contracts.Settings;
using Microsoft.Extensions.Logging;

namespace Coworkee.Settings;

internal sealed partial class ServiceDirectory(IEnumerable<IServiceSource> sources, TimeProvider time, ILogger<ServiceDirectory> logger) : IServiceDirectory
{
    public async Task<ServiceDirectoryResult> GetAllAsync(CancellationToken cancellationToken)
    {
        var results = await Task.WhenAll(sources.Select(async source => (source.Name, Services: await AskAsync(source, (s, token) => s.GetAsync(token), cancellationToken))));
        return new ServiceDirectoryResult(
            [.. results.SelectMany(r => (r.Services ?? []).Select(s => s with { Source = r.Name })).GroupBy(s => (s.Source, Name: s.Name.ToUpperInvariant())).Select(g => g.Aggregate(Merge))],
            results.Where(r => r.Services is null).Select(r => r.Name).ToList());
    }

    // two sources of one name can list the same service: the app host's address of the Gotenberg container and the Pdf module's health check
    // "gotenberg" are one tile: the name (its casing) of the entry with the address, the state and description of the worse one,
    // whatever order the sources answer in
    private static ServiceDto Merge(ServiceDto first, ServiceDto second)
    {
        var addressed = first.Url is { Length: > 0 } || second.Url is not { Length: > 0 } ? first : second;
        var (worse, better) = Rank(second.Health) > Rank(first.Health) ? (second, first) : (first, second);
        return addressed with
        {
            Urls = addressed.Urls ?? (addressed == first ? second : first).Urls,
            Title = string.Equals(first.Title, first.Name, StringComparison.OrdinalIgnoreCase) ? second.Title : first.Title,
            Health = worse.Health,
            Description = worse.Description ?? better.Description,
        };
    }

    private static int Rank(ServiceHealth health) => health switch
    {
        ServiceHealth.Healthy => 0,
        ServiceHealth.Unknown => 1,
        ServiceHealth.Degraded => 2,
        _ => 3,
    };

    public async Task<ServiceDto?> ResolveAsync(string name, CancellationToken cancellationToken)
    {
        var plain = name;
        var candidates = sources.ToList();
        if (name.Split(':', 2) is [var qualifier, var rest] && candidates.Where(s => string.Equals(s.Name, qualifier, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } qualified)
        {
            (plain, candidates) = (rest, qualified);
        }

        foreach (var source in candidates)
        {
            if (await AskAsync(source, (s, token) => s.FindAsync(plain, token), cancellationToken) is { } found)
            {
                return found with { Source = source.Name };
            }
        }

        return null;
    }

    private async Task<T?> AskAsync<T>(IServiceSource source, Func<IServiceSource, CancellationToken, Task<T>> ask, CancellationToken cancellationToken)
    {
        using var timeout = ServiceSourceTimeouts.Limit(ServiceSourceTimeouts.Guard, time, cancellationToken);
        try
        {
            return await ask(source, timeout.Token).WaitAsync(timeout.Token);
        }
        catch (ServiceSourceUnavailableException) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailableAlreadyReported(source.Name);
            return default;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(source.Name, exception.GetType().Name);
            return default;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The service source {Source} is unavailable ({Reason})")]
    private partial void LogUnavailable(string source, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The service source {Source} is unavailable, the source logged why")]
    private partial void LogUnavailableAlreadyReported(string source);
}
