using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

public sealed partial class CoworkeeAppOptions
{
    /// <summary>True after <see cref="UseTextExtraction(string, Action{IResourceBuilder{TikaResource}}?)"/> or <see cref="UseTextExtraction(IResourceBuilder{IResourceWithConnectionString}, string)"/>.</summary>
    public bool TextExtraction { get; private set; }

    /// <summary>The OCR languages of <see cref="UseTextExtraction(string, Action{IResourceBuilder{TikaResource}}?)"/>, Tesseract codes joined by <c>+</c>.</summary>
    public string OcrLanguages { get; private set; } = "eng+deu";

    internal IResourceBuilder<IResourceWithConnectionString>? TextExtractionServer { get; private set; }

    internal Action<IResourceBuilder<TikaResource>>? Tika { get; private set; }

    /// <summary>
    /// The text extraction with OCR of document extraction (Coworkee.Extraction): an Apache Tika container (<see cref="TikaResourceExtensions.AddTika"/>),
    /// locally and in a deployment, whose address every service with Coworkee.Extraction gets as <c>ConnectionStrings:tika</c>, with the OCR languages
    /// (Tesseract codes joined by <c>+</c>, e.g. <c>eng+deu+fra</c>). Without it plain text files are read directly and other files go to the AI model as
    /// they are, when the model reads them.
    /// </summary>
    public CoworkeeAppOptions UseTextExtraction(string ocrLanguages = "eng+deu", Action<IResourceBuilder<TikaResource>>? configure = null) =>
        Set(() => (TextExtraction, OcrLanguages, Tika) = (true, ocrLanguages, Tika + configure));

    /// <summary>A Tika server of your own instead of the container, e.g. <c>builder.AddConnectionString("tika")</c> with <c>http://host:9998</c>; it is not awaited.</summary>
    public CoworkeeAppOptions UseTextExtraction(IResourceBuilder<IResourceWithConnectionString> tika, string ocrLanguages = "eng+deu") =>
        Set(() => (TextExtraction, OcrLanguages, TextExtractionServer) = (true, ocrLanguages, tika));
}
