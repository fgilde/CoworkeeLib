using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Pdf;

[JsonConverter(typeof(JsonStringEnumConverter<PdfTemplateKind>))]
public enum PdfTemplateKind
{
    /// <summary>A document of its own model, e.g. an invoice or a delivery note.</summary>
    Document,

    /// <summary>Rows of a list: what a PDF export renders (model: title, columns, rows).</summary>
    List,
}
