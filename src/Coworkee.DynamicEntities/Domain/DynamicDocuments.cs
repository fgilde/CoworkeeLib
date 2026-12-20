using Coworkee.Domain;

namespace Coworkee.DynamicEntities.Domain;

/// <summary>
/// A document uploaded for the import of a set, kept until its records are saved (then it is a file of each of them) or it is discarded. Only
/// its uploader reads it. Its content is not audited (the files of the records are).
/// </summary>
[NotAudited]
public sealed class DynamicImportDocument : AuditedEntity, IMultiTenant
{
    public const int FileNameLength = 260;

    public const int ContentTypeLength = 100;

    /// <summary>The largest document.</summary>
    public const int MaxBytes = 20 * 1024 * 1024;

    /// <summary>The most documents of one import.</summary>
    public const int MostPerImport = 10;

    /// <summary>A document not saved or discarded after this long is removed with the next upload of anybody in the tenant.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    public required string SchemaKey { get; set; }

    /// <summary>The version whose properties were extracted; the extraction is stored under <c>dynamic-{SchemaKey}-{SchemaVersion}</c>.</summary>
    public int SchemaVersion { get; set; }

    public Guid? OwnerId { get; set; }

    public required string FileName { get; set; }

    public required string ContentType { get; set; }

    public byte[] Content { get; set; } = [];
}

/// <summary>
/// A picture of an earlier document with the place of a property's value marked: sent to the AI as an example with every import of the schema.
/// Of the installation, like the schemas; changed with <see cref="Contracts.DynamicEntities.DynamicEntitiesPermissions.Schemas.Manage"/>.
/// </summary>
[NotAudited]
public sealed class DynamicReferenceImage : AuditedEntity
{
    public const int HintLength = 500;

    /// <summary>The largest picture.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    public required string SchemaKey { get; set; }

    public Guid PropertyId { get; set; }

    public required string FileName { get; set; }

    public required string ContentType { get; set; }

    public byte[] Content { get; set; } = [];

    public double? RegionX { get; set; }

    public double? RegionY { get; set; }

    public double? RegionWidth { get; set; }

    public double? RegionHeight { get; set; }

    public string? Hint { get; set; }
}
