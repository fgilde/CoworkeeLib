namespace Coworkee.Files.Attachments;

/// <summary>The record types that take attachments, by the name used in the address (usually the OData set name).</summary>
public sealed class RecordAttachmentOptions
{
    internal Dictionary<string, RecordAttachmentType> Types { get; } = new(StringComparer.Ordinal);

    /// <summary>The sources of types known at runtime only (<see cref="IRecordAttachmentTypeSource"/>), set once when the app is built.</summary>
    internal IReadOnlyList<IRecordAttachmentTypeSource> Sources { get; set; } = [];

    /// <summary>The type of that name: the one named with AddRecordAttachments, else the first a source knows.</summary>
    public RecordAttachmentType? Find(string entityType) =>
        Types.GetValueOrDefault(entityType) ?? Sources.Select(s => s.Find(entityType)).FirstOrDefault(t => t is not null);
}
