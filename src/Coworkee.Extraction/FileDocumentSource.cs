using Coworkee.Application.Messaging;
using Coworkee.Contracts.Files;
using Coworkee.Core.Results;
using Coworkee.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Extraction;

/// <summary>The kind <c>file</c>: stored files of Coworkee.Files, read with the folder permissions of the current user. Without the files module nothing is found.</summary>
internal sealed class FileDocumentSource(IServiceProvider services, IDispatcher dispatcher, IOptions<DocumentExtractionOptions> options) : IDocumentSourceResolver
{
    private static readonly Error NotFound = Error.NotFound("extraction.file_not_found", "There is no such file, or you may not read it.");

    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var fileId) || services.GetService<IHandler<OpenFile, Result<FileContent>>>() is null)
        {
            return NotFound;
        }

        var file = await dispatcher.SendAsync(new OpenFile(fileId), cancellationToken);
        if (!file.IsSuccess)
        {
            return NotFound;
        }

        await using var stream = file.Value.Content;
        var bytes = await DocumentBytes.ReadAsync(stream, options.Value.MaxFileBytes, cancellationToken);
        return bytes is null
            ? Error.Validation("file", $"The file is larger than {options.Value.MaxFileBytes / 1024 / 1024} MB.")
            : new DocumentContent(file.Value.Name, file.Value.ContentType, bytes);
    }

    public async Task<bool> CanReadAsync(string id, CancellationToken cancellationToken) =>
        Guid.TryParse(id, out var fileId) && services.GetService<IHandler<GetFile, Result<StoredFileDto>>>() is not null
        && (await dispatcher.SendAsync(new GetFile(fileId), cancellationToken)).IsSuccess;
}

/// <summary>Reads a stream up to a limit, for resolvers of other sources too.</summary>
public static class DocumentBytes
{
    /// <returns>The bytes, null when the stream holds more than <paramref name="maxBytes"/>.</returns>
    public static async Task<byte[]?> ReadAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
