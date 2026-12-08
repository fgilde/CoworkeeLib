using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

/// <summary>HTML to PDF; the default renders with Gotenberg's Chromium (<see cref="PdfOptions"/>).</summary>
public interface IPdfRenderer
{
    /// <summary>A renderer is configured; without one <see cref="RenderAsync"/> fails.</summary>
    bool Available { get; }

    /// <exception cref="PdfRenderException">The renderer is not configured, not reachable or refused the document.</exception>
    Task<byte[]> RenderAsync(PdfDocument document, CancellationToken cancellationToken);

    /// <summary>One PDF of <paramref name="files"/> in their order; renderers of earlier versions cannot.</summary>
    /// <exception cref="PdfRenderException">The renderer cannot merge, is not reachable or refused the files.</exception>
    Task<byte[]> MergeAsync(IReadOnlyList<byte[]> files, CancellationToken cancellationToken) =>
        throw new PdfRenderException($"{GetType().Name} cannot merge PDFs.");
}

/// <summary>
/// One PDF: <paramref name="Html"/> is the page, <see cref="Header"/> and <see cref="Footer"/> repeat on every page (HTML snippets; elements with the classes
/// <c>pageNumber</c>, <c>totalPages</c>, <c>date</c> and <c>title</c> get those values). <see cref="Assets"/> are files the HTML refers to by name
/// (images, fonts, CSS); remote addresses are not loaded.
/// </summary>
public sealed record PdfDocument(string Html)
{
    public string? Header { get; init; }

    public string? Footer { get; init; }

    public PdfPageSettings Page { get; init; } = PdfPageSettings.Default;

    public IReadOnlyList<PdfAsset> Assets { get; init; } = [];
}

/// <summary>A file next to the HTML, e.g. <c>logo.png</c> for <c>&lt;img src="logo.png"&gt;</c>.</summary>
public sealed record PdfAsset(string FileName, byte[] Content);

public sealed class PdfRenderException(string message, Exception? inner = null) : InvalidOperationException(message, inner);
