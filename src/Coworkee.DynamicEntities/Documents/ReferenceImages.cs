using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Documents;

/// <summary>The reference pictures of a schema's properties.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record GetDynamicReferenceImagesQuery(string Key) : IQuery<Result<IReadOnlyList<DynamicReferenceImageDto>>>;

/// <summary>A picture's content, for the editor that marks its region.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record GetDynamicReferenceImageContentQuery(Guid Id) : IQuery<Result<DynamicReferenceImageContent>>;

public sealed record DynamicReferenceImageContent(string FileName, string ContentType, byte[] Content);

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record AddDynamicReferenceImageCommand(string Key, Guid PropertyId, string FileName, string? ContentType, byte[] Content, DynamicReferenceImageRequest Details)
    : ICommand<Result<DynamicReferenceImageDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record UpdateDynamicReferenceImageCommand(Guid Id, DynamicReferenceImageRequest Details) : ICommand<Result<DynamicReferenceImageDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record DeleteDynamicReferenceImageCommand(Guid Id) : ICommand<Result>;

internal sealed class ReferenceImageHandlers(IServiceProvider services, CoworkeeDbContext db)
    : IHandler<GetDynamicReferenceImagesQuery, Result<IReadOnlyList<DynamicReferenceImageDto>>>,
      IHandler<GetDynamicReferenceImageContentQuery, Result<DynamicReferenceImageContent>>,
      IHandler<AddDynamicReferenceImageCommand, Result<DynamicReferenceImageDto>>,
      IHandler<UpdateDynamicReferenceImageCommand, Result<DynamicReferenceImageDto>>,
      IHandler<DeleteDynamicReferenceImageCommand, Result>
{
    private static readonly Error NotFound = Error.NotFound("dynamic.reference_image_not_found", "There is no such picture.");

    private static readonly string[] Pictures = ["image/png", "image/jpeg", "image/webp", "image/gif"];

    private static string? Sniff(byte[]? content) => content switch
    {
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x47, 0x49, 0x46, 0x38, ..] => "image/gif",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp",
        _ => null,
    };

    public async Task<Result<IReadOnlyList<DynamicReferenceImageDto>>> HandleAsync(GetDynamicReferenceImagesQuery query, CancellationToken cancellationToken) =>
        (await db.Set<DynamicReferenceImage>().AsNoTracking().Where(i => i.SchemaKey == query.Key).OrderBy(i => i.CreatedAt).ToListAsync(cancellationToken)).Select(Dto).ToList();

    public async Task<Result<DynamicReferenceImageContent>> HandleAsync(GetDynamicReferenceImageContentQuery query, CancellationToken cancellationToken) =>
        await db.Set<DynamicReferenceImage>().AsNoTracking().SingleOrDefaultAsync(i => i.Id == query.Id, cancellationToken) is { } image
            ? new DynamicReferenceImageContent(image.FileName, image.ContentType, image.Content)
            : NotFound;

    public async Task<Result<DynamicReferenceImageDto>> HandleAsync(AddDynamicReferenceImageCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == command.Key, cancellationToken) is not { } schema)
        {
            return Schemas.SchemaStore.NotFound;
        }

        // a property of the draft or of a published version (pictures are saved at once, also for a property not published yet)
        var definitions = await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == schema.Id).Select(v => v.Definition).ToListAsync(cancellationToken);
        if (!definitions.Append(schema.Draft).OfType<string>().Any(d => DynamicDefinitionJson.Parse(d).Properties.Any(p => p.Id == command.PropertyId)))
        {
            return Error.Validation(nameof(command.PropertyId), "The schema has no such property.");
        }

        // the type is what the bytes are, not what the browser said
        var type = Sniff(command.Content) ?? string.Empty;
        var name = Path.GetFileName(command.FileName ?? string.Empty).Trim();
        if (!Pictures.Contains(type) || name.Length is 0 or > DynamicImportDocument.FileNameLength || command.Content is not { Length: > 0 and <= DynamicReferenceImage.MaxBytes })
        {
            return Error.Validation(nameof(command.Content), $"A reference is a picture (PNG, JPEG, WebP, GIF) of at most {DynamicReferenceImage.MaxBytes / 1024 / 1024} MB.");
        }

        if (await db.Set<DynamicReferenceImage>().CountAsync(i => i.SchemaKey == command.Key && i.PropertyId == command.PropertyId, cancellationToken) >= ExtractionField.MaxReferences)
        {
            return Error.Validation(nameof(command.PropertyId), $"A property has at most {ExtractionField.MaxReferences} reference pictures.");
        }

        if (Problem(command.Details) is { } problem)
        {
            return problem;
        }

        using (var scanned = new MemoryStream(command.Content, writable: false))
        {
            if ((await services.GetRequiredService<IVirusScanner>().ScanAsync(scanned, name, cancellationToken)).RefusalFor(name) is { } refusal)
            {
                return Error.Validation(nameof(command.Content), refusal);
            }
        }

        var image = new DynamicReferenceImage { SchemaKey = command.Key, PropertyId = command.PropertyId, FileName = name, ContentType = type, Content = command.Content };
        Apply(image, command.Details);
        db.Add(image);
        return Dto(image);
    }

    public async Task<Result<DynamicReferenceImageDto>> HandleAsync(UpdateDynamicReferenceImageCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicReferenceImage>().SingleOrDefaultAsync(i => i.Id == command.Id, cancellationToken) is not { } image)
        {
            return NotFound;
        }

        if (Problem(command.Details) is { } problem)
        {
            return problem;
        }

        Apply(image, command.Details);
        return Dto(image);
    }

    public async Task<Result> HandleAsync(DeleteDynamicReferenceImageCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicReferenceImage>().SingleOrDefaultAsync(i => i.Id == command.Id, cancellationToken) is not { } image)
        {
            return NotFound;
        }

        db.Remove(image);
        return Result.Success();
    }

    private static Error? Problem(DynamicReferenceImageRequest? details) =>
        details?.Region is { IsValid: false } ? Error.Validation(nameof(details.Region), "The region lies inside the picture: from 0 to 1, not empty.")
        : details?.Hint is { Length: > DynamicReferenceImage.HintLength } ? Error.Validation(nameof(details.Hint), $"A hint has at most {DynamicReferenceImage.HintLength} characters.")
        : null;

    private static void Apply(DynamicReferenceImage image, DynamicReferenceImageRequest? details)
    {
        var region = details?.Region;
        (image.RegionX, image.RegionY, image.RegionWidth, image.RegionHeight) = (region?.X, region?.Y, region?.Width, region?.Height);
        image.Hint = string.IsNullOrWhiteSpace(details?.Hint) ? null : details.Hint.Trim();
    }

    private static DynamicReferenceImageDto Dto(DynamicReferenceImage i) => new(
        i.Id, i.SchemaKey, i.PropertyId, i.FileName, i.ContentType,
        i.RegionX is { } x && i.RegionY is { } y && i.RegionWidth is { } w && i.RegionHeight is { } h ? new ExtractionRegion(x, y, w, h) : null, i.Hint);
}
