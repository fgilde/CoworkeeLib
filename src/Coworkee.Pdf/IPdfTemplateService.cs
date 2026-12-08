using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;

namespace Coworkee.Pdf;

/// <summary>Renders templates to PDF, Word or HTML: the tenant's stored template of a key, else the one defined in code.</summary>
public interface IPdfTemplateService
{
    /// <summary>A PDF renderer is configured.</summary>
    bool Available { get; }

    /// <summary>The template as the tenant renders it, or null when the key is unknown.</summary>
    Task<PdfTemplateDefinition?> ResolveAsync(string key, CancellationToken cancellationToken);

    /// <summary>The PDF of the template <paramref name="key"/> with <paramref name="model"/> (an object, a dictionary or JSON; members named like <c>first_name</c>).</summary>
    /// <exception cref="ArgumentException">The key is unknown.</exception>
    /// <exception cref="PdfRenderException">No renderer is configured or it failed.</exception>
    Task<byte[]> RenderAsync(string key, object model, CancellationToken cancellationToken);

    /// <summary>The PDF of <paramref name="content"/>, e.g. a template being edited.</summary>
    Task<byte[]> RenderContentAsync(PdfTemplateContent content, object model, CancellationToken cancellationToken);

    /// <summary>The HTML of body, header and footer with <paramref name="model"/>, before it becomes a PDF.</summary>
    Task<PdfDocument> RenderHtmlAsync(PdfTemplateContent content, object model, CancellationToken cancellationToken);

    /// <summary>
    /// The file of the template <paramref name="key"/> in <paramref name="format"/>: <see cref="ExportFileFormat.Pdf"/> (needs a renderer),
    /// <see cref="ExportFileFormat.Docx"/> (Word, converted in process) or <see cref="ExportFileFormat.Html"/> (the rendered body as a page of its own).
    /// </summary>
    /// <exception cref="ArgumentException">The key is unknown or the format is none of the three.</exception>
    /// <exception cref="PdfRenderException">PDF without a renderer, or the renderer failed.</exception>
    Task<byte[]> RenderAsync(string key, object model, ExportFileFormat format, CancellationToken cancellationToken);

    /// <summary>The file of <paramref name="content"/> in <paramref name="format"/> (see <see cref="RenderAsync(string, object, ExportFileFormat, CancellationToken)"/>).</summary>
    Task<byte[]> RenderContentAsync(PdfTemplateContent content, object model, ExportFileFormat format, CancellationToken cancellationToken);
}
