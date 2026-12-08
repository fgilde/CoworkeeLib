namespace Coworkee.Extraction;

/// <summary>
/// The text of a document page by page. The default asks the text extraction server (Apache Tika at <c>ConnectionStrings:tika</c>) for PDFs, Office
/// files, mails and, with OCR, scans and pictures; without it only plain text files have text.
/// </summary>
public interface IDocumentTextReader
{
    /// <summary>A text extraction server is configured.</summary>
    bool IsAvailable { get; }

    /// <summary>Scans and pictures are read with OCR.</summary>
    bool ReadsWithOcr { get; }

    /// <summary>The pages of the document; no pages when it has no text this reader can get. Failures come back as <see cref="DocumentText.Problem"/>.</summary>
    Task<DocumentText> ReadAsync(DocumentContent content, CancellationToken cancellationToken);
}

/// <param name="Engine">Who read it: <c>tika</c>, <c>text</c> (a plain text file) or <c>none</c>.</param>
/// <param name="Problem">Why the text could not be read, e.g. the server did not answer.</param>
public sealed record DocumentText(IReadOnlyList<string> Pages, string Engine, string? Problem = null)
{
    public static DocumentText None(string? problem = null) => new([], "none", problem);

    /// <summary>The pages joined with form feeds.</summary>
    public string Full => string.Join("\f", Pages);

    public bool IsEmpty => Pages.All(string.IsNullOrWhiteSpace);
}
