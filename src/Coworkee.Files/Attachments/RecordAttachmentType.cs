using Coworkee.Infrastructure.Persistence;

namespace Coworkee.Files.Attachments;

/// <summary>The slots of one record type and who may change them.</summary>
public abstract class RecordAttachmentType(string entityType)
{
    public const long DefaultMaxBytes = 10 * 1024 * 1024;

    public string EntityType { get; } = entityType;

    /// <summary>
    /// The attachments of a record type only known while the app runs, for an <see cref="IRecordAttachmentTypeSource"/>; what AddRecordAttachments
    /// builds for a type of the app's code. Reading follows the visibility of the type's OData set; while the type has no set
    /// (it was removed, or the type is one a set had before), nobody reads or writes its attachments. Name its slots before a source hands it out:
    /// it is read without a lock from then on.
    /// </summary>
    /// <param name="clrType">The entity type of the records; it needs a Guid Id.</param>
    /// <param name="entityType">The name in the address, usually the OData set name.</param>
    public static RecordAttachmentType Create(Type clrType, string entityType)
    {
        ArgumentNullException.ThrowIfNull(clrType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        if (clrType.IsValueType || clrType.GetProperty("Id")?.PropertyType != typeof(Guid))
        {
            throw new InvalidOperationException($"Record attachments need a Guid Id property on {clrType.Name}; entities keyed otherwise cannot use it.");
        }

        return (RecordAttachmentType)Activator.CreateInstance(typeof(RecordAttachmentType<>).MakeGenericType(clrType), entityType, true)!;
    }

    internal Dictionary<string, AttachmentSlot> Slots { get; } = new(StringComparer.Ordinal);

    internal string? WritePermission { get; private set; }

    internal List<Func<IServiceProvider, AttachmentAccess, CancellationToken, Task<bool>>> Checks { get; } = [];

    /// <summary>A slot of one file; an upload replaces it.</summary>
    public RecordAttachmentType Slot(string name, long maxBytes = DefaultMaxBytes, params string[] contentTypes) => Add(new(name, maxBytes, contentTypes, false));

    /// <summary>A slot of any number of files.</summary>
    public RecordAttachmentType MultiSlot(string name, long maxBytes = DefaultMaxBytes, params string[] contentTypes) => Add(new(name, maxBytes, contentTypes, true));

    /// <summary>Uploads and deletes need this permission on top of seeing the record.</summary>
    public RecordAttachmentType WriteRequires(string permission)
    {
        WritePermission = permission;
        return this;
    }

    /// <summary>An extra check on reads (<c>Write == false</c>) and writes, on top of the record's visibility; every check must pass.</summary>
    public RecordAttachmentType Authorize(Func<IServiceProvider, AttachmentAccess, CancellationToken, Task<bool>> check)
    {
        Checks.Add(check);
        return this;
    }

    /// <summary>The ids the current user sees: through the OData set of the type, else every row of the own organisation; null when he may not see the type.</summary>
    internal abstract Task<IQueryable<Guid>?> VisibleIdsAsync(IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>The ids of every row, deleted or not, of all organisations: the records that still have a claim on their files.</summary>
    /// <summary>The ids of the records in the app's database, null for records of an external database.</summary>
    internal abstract IQueryable<Guid>? ExistingIds(CoworkeeDbContext db);

    private RecordAttachmentType Add(AttachmentSlot slot)
    {
        if (slot.Name.Length is 0 or > 50 || !slot.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            throw new ArgumentException($"'{slot.Name}' is not a valid slot name: letters, digits, '-' and '_', at most 50.", nameof(slot));
        }

        Slots[slot.Name] = slot;
        return this;
    }
}
