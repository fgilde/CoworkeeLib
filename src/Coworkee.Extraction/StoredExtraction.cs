using System.Text.Json;
using Coworkee.Contracts.Extraction;
using Coworkee.Domain;

namespace Coworkee.Extraction;

/// <summary>
/// The extraction of one document (source kind and id) with one schema, kept for the tenant. Every change goes to the document's realtime topic, which
/// only users who may read the document follow. Not audited: text and values are large and change as a whole; the reviewer is kept here.
/// </summary>
[NotAudited]
public sealed class StoredExtraction : AuditedAggregateRoot, IMultiTenant, IHasRealtimeTopics
{
    public Guid TenantId { get; set; }

    public required string SourceKind { get; init; }

    public required string SourceId { get; init; }

    public required string SchemaKey { get; init; }

    /// <summary>The schema as JSON; for an automatic one the fields the AI proposed once it is done.</summary>
    public required string Schema { get; set; }

    /// <summary>The <see cref="ExtractionOptions"/> it was started with, as JSON.</summary>
    public string? Options { get; set; }

    public ExtractionStatus Status { get; set; }

    public string? FileName { get; set; }

    public string? Values { get; set; }

    public string? Evidence { get; set; }

    public string? Text { get; set; }

    public string? Engine { get; set; }

    public string? Model { get; set; }

    public string? Warnings { get; set; }

    public string? Error { get; set; }

    public string? Corrected { get; set; }

    public Guid? ReviewedBy { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public DateTimeOffset QueuedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public IEnumerable<string> RealtimeTopics => [ExtractionTopics.Source(SourceKind, SourceId)];

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    /// <summary>Queued again from scratch: values, evidence, text and corrections go, the job is enqueued after the save.</summary>
    internal void Queue(ExtractionSchema schema, ExtractionOptions? options, DateTimeOffset now)
    {
        Schema = JsonSerializer.Serialize(schema, Json);
        Options = options is null ? null : JsonSerializer.Serialize(options, Json);
        Status = ExtractionStatus.Queued;
        (Values, Evidence, Text, Engine, Model, Warnings, Error, Corrected, ReviewedBy, ReviewedAt) = (null, null, null, null, null, null, null, null, null, null);
        (QueuedAt, StartedAt, FinishedAt) = (now, null, null);
        Raise(new ExtractionQueued(Id));
    }

    internal void Complete(DocumentExtraction result, DateTimeOffset now)
    {
        Schema = JsonSerializer.Serialize(result.Schema, Json);
        Status = ExtractionStatus.Done;
        Values = result.Values?.GetRawText();
        Evidence = JsonSerializer.Serialize(result.Evidence, Json);
        (Text, FileName, Engine, Model) = (result.Text, result.FileName ?? FileName, result.Engine, result.Model);
        Warnings = result.Warnings.Count > 0 ? JsonSerializer.Serialize(result.Warnings, Json) : null;
        FinishedAt = now;
        Raise(new DocumentExtracted(Id, SourceKind, SourceId, SchemaKey));
    }

    internal void Fail(string error, DateTimeOffset now) =>
        (Status, Error, FinishedAt) = (ExtractionStatus.Failed, error.Length > ExtractionLimits.Error ? error[..ExtractionLimits.Error] : error, now);

    public ExtractionSchema ReadSchema() => JsonSerializer.Deserialize<ExtractionSchema>(Schema, Json)!;

    public DocumentExtraction ToResult(bool includeText) => new()
    {
        Id = Id,
        SourceKind = SourceKind,
        SourceId = SourceId,
        SchemaKey = SchemaKey,
        Schema = ReadSchema(),
        Status = Status,
        Values = Element(Values),
        Evidence = Evidence is null ? [] : JsonSerializer.Deserialize<List<ExtractionEvidence>>(Evidence, Json)!,
        Text = includeText ? Text : null,
        FileName = FileName,
        Engine = Engine,
        Model = Model,
        Warnings = Warnings is null ? [] : JsonSerializer.Deserialize<List<string>>(Warnings, Json)!,
        Error = Error,
        Corrected = Element(Corrected),
        ReviewedBy = ReviewedBy,
        ReviewedAt = ReviewedAt,
        StartedAt = StartedAt,
        FinishedAt = FinishedAt,
    };

    private static JsonElement? Element(string? json) => json is null ? null : JsonDocument.Parse(json).RootElement.Clone();
}

internal static class ExtractionLimits
{
    public const int Kind = 64;
    public const int SourceId = 200;
    public const int SchemaKey = 100;
    public const int FileName = 260;
    public const int Engine = 20;
    public const int Model = 200;
    public const int Error = 2000;

    /// <summary>The largest corrected object taken.</summary>
    public const int Corrections = 1024 * 1024;
}
