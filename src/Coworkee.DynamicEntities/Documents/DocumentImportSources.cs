using Coworkee.Application.Authorization;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Extraction;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Documents;

/// <summary>The documents the extraction opens for the import: those uploaded (only by their uploader) and the reference pictures.</summary>
internal static class DocumentImportSources
{
    public const string ImportKind = "dynamic-import";

    public const string ReferenceKind = "dynamic-reference";

    internal static readonly Error NotFound = Error.NotFound("extraction.not_found", "There is no such document.");
}

/// <summary>An uploaded document: its uploader opens it, in his tenant. Found in the context first, so the upload's own extraction command sees it.</summary>
internal sealed class ImportDocumentSource(CoworkeeDbContext db, ICurrentUser user) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken) =>
        Guid.TryParse(id, out var key) && user.UserId is { } userId && await db.Set<DynamicImportDocument>().FindAsync([key], cancellationToken) is { } document
            && document.UserId == userId && document.TenantId == user.TenantId
            ? new DocumentContent(document.FileName, document.ContentType, document.Content)
            : DocumentImportSources.NotFound;
}

/// <summary>A reference picture: whoever may see the records of its schema opens it (the import of any user of the schema sends it).</summary>
internal sealed class ReferenceImageSource(CoworkeeDbContext db, DynamicRuntime runtime, IPermissionChecker permissions) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var key) || await db.Set<DynamicReferenceImage>().AsNoTracking().SingleOrDefaultAsync(i => i.Id == key, cancellationToken) is not { } image)
        {
            return DocumentImportSources.NotFound;
        }

        var view = runtime.Served(image.SchemaKey)?.Registration.Permission;
        return await permissions.IsGrantedAsync(DynamicEntitiesPermissions.Schemas.Manage, cancellationToken) || (view is not null && await permissions.IsGrantedAsync(view, cancellationToken))
            ? new DocumentContent(image.FileName, image.ContentType, image.Content)
            : DocumentImportSources.NotFound;
    }
}
