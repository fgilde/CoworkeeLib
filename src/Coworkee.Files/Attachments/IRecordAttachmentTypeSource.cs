namespace Coworkee.Files.Attachments;

/// <summary>
/// Record types that take attachments and are only known while the app runs (the sets of schemas made at runtime), beside the ones named with
/// AddRecordAttachments. Register it as a singleton. It is asked at every access to a type the app's code did not name, so it keeps the types it
/// built (<see cref="RecordAttachmentType.Create"/>) and answers null for a type that is gone: its attachments are then not served.
/// </summary>
public interface IRecordAttachmentTypeSource
{
    /// <summary>The type of that name (the name in the address, usually the OData set name), null when the source does not know it.</summary>
    RecordAttachmentType? Find(string entityType);
}
