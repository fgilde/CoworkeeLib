using Coworkee.Application.Authorization;
using Coworkee.Contracts.Extraction;
using Coworkee.Realtime;

namespace Coworkee.Extraction;

/// <summary>Lets users with Extraction.View who may read the document follow "extractions:{kind}:{id}".</summary>
internal sealed class ExtractionTopicAuthorizer(IPermissionChecker permissions, ExtractionRunner runner) : IRealtimeTopicAuthorizer
{
    public bool Handles(string topic) => topic.StartsWith(ExtractionTopics.Prefix, StringComparison.Ordinal);

    public async Task<bool> AuthorizeAsync(string topic, CancellationToken cancellationToken)
    {
        var rest = topic[ExtractionTopics.Prefix.Length..];
        var separator = rest.IndexOf(':', StringComparison.Ordinal);
        return separator > 0 && separator < rest.Length - 1
            && await permissions.IsGrantedAsync(ExtractionPermissions.View, cancellationToken)
            && await runner.CanReadAsync(new DocumentSource(rest[..separator], rest[(separator + 1)..]), cancellationToken);
    }
}
