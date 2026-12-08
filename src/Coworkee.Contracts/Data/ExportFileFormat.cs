using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Data;

[JsonConverter(typeof(JsonStringEnumConverter<ExportFileFormat>))]
public enum ExportFileFormat
{
    Xlsx,
    Csv,
    Json,

    /// <summary>Rendered from a PDF list template (Coworkee.Pdf with a configured Gotenberg); <c>template=&lt;key&gt;</c> picks another than the default.</summary>
    Pdf,

    /// <summary>A Word document converted from the HTML of a list template (Coworkee.Pdf, no Gotenberg needed); <c>template=&lt;key&gt;</c> picks another than the default.</summary>
    Docx,

    /// <summary>The HTML of a list template as it renders (Coworkee.Pdf, no Gotenberg needed); <c>template=&lt;key&gt;</c> picks another than the default.</summary>
    Html,
}
