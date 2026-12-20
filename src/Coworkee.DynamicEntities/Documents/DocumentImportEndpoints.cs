using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.Documents;

internal static class DocumentImportEndpoints
{
    /// <summary>
    /// The import from documents under <c>/api/v1/dynamic/{set}/imports</c> (upload a document as a form file, list, discard, check, save) and the
    /// reference pictures of a schema under <c>/api/v1/dynamic-schemas/{key}/reference-images</c>.
    /// </summary>
    public static void Map(WebApplication app)
    {
        var imports = app.MapCoworkeeApi("/api/v1/dynamic/{set}/imports").WithTags("Dynamic entities").RequireAuthorization();
        imports.MapGet("/", (string set, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDynamicImportDocumentsQuery(set), ct).ToHttpResult());
        imports.MapPost("/", async (string set, IFormFile file, Guid? ownerId, IDispatcher d, CancellationToken ct) =>
        {
            var content = await ReadAsync(file, ct);
            return await d.SendAsync(new UploadDynamicImportDocumentCommand(set, file.FileName, file.ContentType, content, ownerId), ct).ToHttpResult();
        }).DisableAntiforgery().Produces<DynamicImportDocumentDto>();
        imports.MapDelete("/{id:guid}", (string set, Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DiscardDynamicImportDocumentCommand(set, id), ct).ToHttpResult());
        imports.MapPost("/check", (string set, DynamicImportCheckRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CheckDynamicImportQuery(set, body), ct).ToHttpResult());
        imports.MapPost("/save", (string set, DynamicImportSaveRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SaveDynamicImportCommand(set, body), ct).ToHttpResult());

        var images = app.MapCoworkeeApi("/api/v1/dynamic-schemas").WithTags("Dynamic entities").RequireAuthorization();
        images.MapGet("/{key}/reference-images", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDynamicReferenceImagesQuery(key), ct).ToHttpResult());
        images.MapPost("/{key}/reference-images", async (string key, IFormFile file, Guid propertyId, double? x, double? y, double? width, double? height, string? hint,
            IDispatcher d, CancellationToken ct) =>
        {
            var region = x is { } left && y is { } top && width is { } w && height is { } h ? new Contracts.Extraction.ExtractionRegion(left, top, w, h) : null;
            var content = await ReadAsync(file, ct);
            return await d.SendAsync(new AddDynamicReferenceImageCommand(key, propertyId, file.FileName, file.ContentType, content, new DynamicReferenceImageRequest(region, hint)), ct).ToHttpResult();
        }).DisableAntiforgery().Produces<DynamicReferenceImageDto>();
        images.MapPut("/reference-images/{id:guid}", (Guid id, DynamicReferenceImageRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new UpdateDynamicReferenceImageCommand(id, body), ct).ToHttpResult());
        images.MapDelete("/reference-images/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteDynamicReferenceImageCommand(id), ct).ToHttpResult());
        images.MapGet("/reference-images/{id:guid}/content", async (Guid id, IDispatcher d, CancellationToken ct) =>
        {
            var content = await d.SendAsync(new GetDynamicReferenceImageContentQuery(id), ct);
            return content.IsSuccess ? Results.File(content.Value.Content, content.Value.ContentType, content.Value.FileName) : content.Error!.ToProblem();
        });
    }

    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        // a larger file is refused by the command; read no more than one byte past its limit
        using var content = new MemoryStream();
        await using var stream = file.OpenReadStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0 && content.Length <= Domain.DynamicImportDocument.MaxBytes)
        {
            content.Write(buffer, 0, read);
        }

        return content.ToArray();
    }
}
