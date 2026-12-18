using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>
/// Long work on the records of a schema, started by one user. Its owner follows the progress over the user's realtime topic: every saved change of the
/// job sends an EntityChanged event there.
/// </summary>
[NotAudited]
public sealed class DynamicSchemaJob : Entity, IHasRealtimeTopics
{
    public const int MessageLength = 2000;

    public DynamicSchemaJobKind Kind { get; set; }

    public required string SchemaKey { get; set; }

    public DynamicSchemaJobStatus Status { get; set; }

    public int Total { get; set; }

    public int Processed { get; set; }

    public int Failed { get; set; }

    public string? Message { get; set; }

    /// <summary>JSON: what the kind needs (the version to raise to, the properties to convert, the columns to remove).</summary>
    public string? Args { get; set; }

    public Guid UserId { get; set; }

    /// <summary>The tenant whose records it works on; null: those of all tenants (a host action).</summary>
    public Guid? TenantId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public IEnumerable<string> RealtimeTopics => [Contracts.Realtime.RealtimeTopics.User(UserId)];
}
