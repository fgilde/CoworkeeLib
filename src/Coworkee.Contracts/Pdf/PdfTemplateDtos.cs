using Coworkee.Contracts.Data;
using Coworkee.Contracts.Mailing;

namespace Coworkee.Contracts.Pdf;

/// <param name="IsCode">Defined in code by the app or the library; <paramref name="IsOverridden"/> tells whether the tenant changed it.</param>
/// <param name="EntitySet">The set a document template renders records of (<see cref="DocumentSets.Any"/>: every set); null: the app's code renders it with its own model.</param>
public sealed record PdfTemplateSummaryDto(string Key, string DisplayName, PdfTemplateKind Kind, bool IsCode, bool IsOverridden, DateTimeOffset? ModifiedAt, string? EntitySet = null);

/// <param name="SampleData">The test data of the preview as a JSON object (stored with the template, else the sample model of the code).</param>
/// <param name="Variables">The placeholders of the test data.</param>
/// <param name="EntitySet">The set a document template renders records of (<see cref="DocumentSets.Any"/>: every set); null: the app's code renders it.</param>
public sealed record PdfTemplateDto(
    string Key, string DisplayName, PdfTemplateKind Kind, string Body, string? Header, string? Footer, PdfPageSettings Page, string SampleData,
    bool IsCode, bool IsOverridden, IReadOnlyList<MailVariableDto> Variables, string? EntitySet = null);

/// <param name="SampleData">Test data of the preview as a JSON object; empty keeps the sample model of the code.</param>
/// <param name="EntitySet">
/// Document templates only: the set whose records it renders (the record as the set's export reads it), <see cref="DocumentSets.Any"/> for every set, null
/// for a template the app's code renders with its own model. A code template keeps the set its code names.
/// </param>
public sealed record SavePdfTemplateRequest(
    string DisplayName, PdfTemplateKind Kind, string Body, string? Header = null, string? Footer = null, PdfPageSettings? Page = null, string? SampleData = null,
    string? EntitySet = null)
{
    public const int EntitySetLength = 200;

    public const int KeyLength = 100;
    public const string KeyPattern = "^[A-Za-z0-9][A-Za-z0-9._-]*$";
    public const int DisplayNameLength = 200;
    public const int BodyLength = 200_000;
    public const int HeaderLength = 20_000;
    public const int SampleDataLength = 200_000;
}

/// <summary>A template an export may render a list with.</summary>
public sealed record PdfTemplateOptionDto(string Key, string DisplayName);

/// <param name="Available">A PDF renderer (Gotenberg) is configured: previews and PDF exports work.</param>
/// <param name="ListTemplates">The list templates of the tenant, the default first.</param>
/// <param name="Formats">
/// The formats exports and documents are offered in (<c>Coworkee:Pdf:DocumentFormats</c>): PDF while a renderer is configured, Word and HTML always.
/// Null from servers of earlier versions: PDF while <paramref name="Available"/>.
/// </param>
public sealed record PdfStatusDto(bool Available, IReadOnlyList<PdfTemplateOptionDto> ListTemplates, IReadOnlyList<ExportFileFormat>? Formats = null)
{
    /// <summary>The formats offered, also for servers of earlier versions.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<ExportFileFormat> Offered => Formats ?? (Available ? [ExportFileFormat.Pdf] : []);
}

/// <summary>Placeholders of <see cref="SavePdfTemplateRequest.EntitySet"/>.</summary>
public static class DocumentSets
{
    /// <summary>A document template for the records of every set, like the library's record sheet.</summary>
    public const string Any = "*";
}

/// <summary>What the "Download as…" menus of a set offer: its document templates (the set's own first, then those for every set) and the formats.</summary>
public sealed record DocumentOptionsDto(IReadOnlyList<PdfTemplateOptionDto> Templates, IReadOnlyList<ExportFileFormat> Formats, int MaxBulk);

/// <summary>The documents of several records of a set: a ZIP with one file per record, or with <paramref name="Merge"/> one PDF of all.</summary>
/// <param name="Template">The document template; null: the set's first (its own, else the record sheet).</param>
public sealed record DocumentsRequest(IReadOnlyList<string> Keys, string? Template = null, ExportFileFormat Format = ExportFileFormat.Pdf, bool Merge = false);

/// <summary>The test data of a document template of a set: a record with sample values of its fields, and the placeholders.</summary>
public sealed record DocumentSampleDto(string SampleData, IReadOnlyList<MailVariableDto> Variables);

/// <summary>A set document templates can be bound to: its name and its title for people (an English text the client translates).</summary>
public sealed record DocumentSetDto(string EntitySet, string Title);

/// <summary>A record the preview of a document template can use.</summary>
public sealed record DocumentRecordDto(string Key, string Text);
