using Coworkee.Contracts.Mailing;

namespace Coworkee.Contracts.Pdf;

/// <param name="IsCode">Defined in code by the app or the library; <paramref name="IsOverridden"/> tells whether the tenant changed it.</param>
public sealed record PdfTemplateSummaryDto(string Key, string DisplayName, PdfTemplateKind Kind, bool IsCode, bool IsOverridden, DateTimeOffset? ModifiedAt);

/// <param name="SampleData">The test data of the preview as a JSON object (stored with the template, else the sample model of the code).</param>
/// <param name="Variables">The placeholders of the test data.</param>
public sealed record PdfTemplateDto(
    string Key, string DisplayName, PdfTemplateKind Kind, string Body, string? Header, string? Footer, PdfPageSettings Page, string SampleData,
    bool IsCode, bool IsOverridden, IReadOnlyList<MailVariableDto> Variables);

/// <param name="SampleData">Test data of the preview as a JSON object; empty keeps the sample model of the code.</param>
public sealed record SavePdfTemplateRequest(
    string DisplayName, PdfTemplateKind Kind, string Body, string? Header = null, string? Footer = null, PdfPageSettings? Page = null, string? SampleData = null)
{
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
public sealed record PdfStatusDto(bool Available, IReadOnlyList<PdfTemplateOptionDto> ListTemplates);
