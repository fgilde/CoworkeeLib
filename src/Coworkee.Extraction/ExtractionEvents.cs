using Coworkee.Domain;

namespace Coworkee.Extraction;

/// <summary>A stored extraction waits for its job; enqueued once the queueing request committed.</summary>
public sealed record ExtractionQueued(Guid ExtractionId) : IDomainEvent;

/// <summary>A stored extraction is done: handle it (<c>IDomainEventHandler&lt;DocumentExtracted&gt;</c>) to act on new data, e.g. start a workflow.</summary>
public sealed record DocumentExtracted(Guid ExtractionId, string SourceKind, string SourceId, string SchemaKey) : IDomainEvent;
