using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Pdf;

[JsonConverter(typeof(JsonStringEnumConverter<PdfPaperSize>))]
public enum PdfPaperSize
{
    A4,
    A3,
    A5,
    Letter,
    Legal,
}
