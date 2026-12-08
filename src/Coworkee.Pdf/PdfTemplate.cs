using Coworkee.Contracts.Pdf;
using Coworkee.Domain;

namespace Coworkee.Pdf;

/// <summary>A template an administrator wrote or changed; one with the key of a code template overrides it for the tenant.</summary>
[Realtime(PdfPermissions.Templates.Manage)]
public sealed class PdfTemplate : AuditedEntity, IMultiTenant, IHasRealtimeSignals
{
    public Guid TenantId { get; set; }

    public required string Key { get; set; }

    public required string DisplayName { get; set; }

    public PdfTemplateKind Kind { get; set; }

    /// <summary>The set a document template renders records of, <c>*</c> for every set; null: the app's code renders it with its own model.</summary>
    public string? EntitySet { get; set; }

    public required string Body { get; set; }

    public string? Header { get; set; }

    public string? Footer { get; set; }

    public PdfPaperSize Paper { get; set; }

    public bool Landscape { get; set; }

    public double MarginTop { get; set; }

    public double MarginBottom { get; set; }

    public double MarginLeft { get; set; }

    public double MarginRight { get; set; }

    /// <summary>The test data of the preview, a JSON object.</summary>
    public string? SampleData { get; set; }

    public PdfPageSettings Page
    {
        get => new(Paper, Landscape, MarginTop, MarginBottom, MarginLeft, MarginRight);
        set => (Paper, Landscape, MarginTop, MarginBottom, MarginLeft, MarginRight) = (value.Paper, value.Landscape, value.MarginTop, value.MarginBottom, value.MarginLeft, value.MarginRight);
    }

    // users without Pdf.Templates.Manage may not follow type:PdfTemplate; the export menus of everyone in the tenant reload their list templates
    public IEnumerable<string> RealtimeSignals => [PdfTopics.Changed];
}
