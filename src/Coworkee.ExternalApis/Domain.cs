using Coworkee.Contracts.ExternalApis;
using Coworkee.Domain;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.ExternalApis;

/// <summary>Where an outside API lives and how the calls sign in; one per system of a tenant.</summary>
public sealed class ExternalApiConnection : AuditedEntity, IMultiTenant, IHasRealtimeSignals
{
    public Guid TenantId { get; set; }

    public required string Key { get; set; }

    public required string Title { get; set; }

    /// <summary>The address, with <c>{setting:Name}</c> placeholders; below <see cref="Service"/>'s address when that is set.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>A name of the Services directory whose address is the base.</summary>
    public string? Service { get; set; }

    public ExternalApiAuth Auth { get; set; }

    /// <summary>The header or query name of an API key, the user of basic sign-in, the client id of OAuth.</summary>
    public string? AuthName { get; set; }

    public ExternalApiKeyLocation KeyLocation { get; set; }

    public string? TokenUrl { get; set; }

    public string? Scope { get; set; }

    /// <summary>The token, key, password or client secret, protected with Data Protection.</summary>
    public string? ProtectedSecret { get; set; }

    public IEnumerable<string> RealtimeSignals => [ExternalApiTopics.Changed];
}

public sealed class ExternalApiOperation : AuditedEntity, IMultiTenant, IHasRealtimeSignals
{
    public Guid TenantId { get; set; }

    public Guid ConnectionId { get; set; }

    public required string Key { get; set; }

    public required string Title { get; set; }

    public required string Method { get; set; }

    public required string Path { get; set; }

    public List<ExternalApiParameter> Parameters { get; set; } = [];

    public ExternalApiBodyMode BodyMode { get; set; }

    /// <summary>The fields of the body object the document named; hints for the rules of a binding.</summary>
    public List<string> BodyFields { get; set; } = [];

    public string? ItemsPath { get; set; }

    public ExternalApiResponseMode ResponseMode { get; set; }

    public string? ResultIdPath { get; set; }

    public string? StatusPath { get; set; }

    public string? StatusField { get; set; }

    public List<string> DoneValues { get; set; } = [];

    public List<string> FailedValues { get; set; } = [];

    public Guid? FollowUpOf { get; set; }

    /// <summary>Sends <c>Idempotency-Key: &lt;job id&gt;</c>; a POST or PATCH is then tried again after a timeout or 5xx too.</summary>
    public bool IdempotencyKey { get; set; }

    public IEnumerable<string> RealtimeSignals => [ExternalApiTopics.Changed];
}

/// <summary>An operation offered on the records of a set: a formula per parameter and body field.</summary>
public sealed class ExternalApiBinding : AuditedEntity, IMultiTenant, IHasRealtimeSignals
{
    public Guid TenantId { get; set; }

    public Guid OperationId { get; set; }

    public required string EntitySet { get; set; }

    public required string Title { get; set; }

    /// <summary>The rules (<see cref="Contracts.Data.MappingRule"/>) as JSON.</summary>
    public string Rules { get; set; } = "[]";

    public IEnumerable<string> RealtimeSignals => [ExternalApiTopics.Changed];
}

/// <summary>One call of an operation (for one record, or several in one body), with its retries and status questions.</summary>
public sealed class ExternalApiJob : AuditedEntity, IMultiTenant, IHasRealtimeSignals
{
    public Guid TenantId { get; set; }

    public Guid OperationId { get; set; }

    public Guid? BindingId { get; set; }

    public string? EntitySet { get; set; }

    public List<Guid> RecordIds { get; set; } = [];

    /// <summary>Path and query below the connection's base, the values filled in when the job was made.</summary>
    public required string Url { get; set; }

    public Dictionary<string, string> Headers { get; set; } = [];

    public string? Body { get; set; }

    public ExternalApiJobStatus Status { get; set; }

    public int Attempts { get; set; }

    /// <summary>When the status questions began; they end after <see cref="ExternalApiOptions.PollFor"/>.</summary>
    public DateTimeOffset? WaitingSince { get; set; }

    public int Polls { get; set; }

    public string? ResultId { get; set; }

    public string? Result { get; set; }

    public int? ResponseStatus { get; set; }

    public string? Error { get; set; }

    public string? Explanation { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public IEnumerable<string> RealtimeSignals => CreatedBy is { } user ? [ExternalApiTopics.Changed, $"user:{user}"] : [ExternalApiTopics.Changed];
}

/// <summary>One HTTP exchange of a job, as the log keeps it.</summary>
public sealed class ExternalApiCall : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid JobId { get; set; }

    /// <summary>"send" or "status".</summary>
    public required string Kind { get; set; }

    public required string Request { get; set; }

    public string? Response { get; set; }

    public int? Status { get; set; }

    public string? Error { get; set; }

    public long DurationMs { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>The bindings of every tenant that send records of a set: such a set is not deleted for good.</summary>
internal sealed class ExternalApiSetUsage(Infrastructure.Persistence.CoworkeeDbContext db) : OData.IEntitySetUsage
{
    public const string Kind = "api-binding";

    public async Task<IReadOnlyList<OData.EntitySetUse>> UsesAsync(string entitySet, CancellationToken cancellationToken) =>
        [.. (await db.Set<ExternalApiBinding>().IgnoreQueryFilters().Where(b => b.EntitySet == entitySet).OrderBy(b => b.Title).Select(b => b.Title).ToListAsync(cancellationToken))
            .Select(title => new OData.EntitySetUse(Kind, title))];
}
