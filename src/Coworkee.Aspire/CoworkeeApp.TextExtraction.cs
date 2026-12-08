using Aspire.Hosting.ApplicationModel;
using Coworkee.Aspire.Modules;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    private IResourceBuilder<TikaResource>? _tika;

    /// <summary>The Apache Tika container of <see cref="CoworkeeAppOptions.UseTextExtraction(string, Action{IResourceBuilder{TikaResource}}?)"/>.</summary>
    public IResourceBuilder<TikaResource> Tika => _tika ??= Configured(Builder.AddTika(), Options.Tika);

    // the services with Coworkee.Extraction get the text extraction server and the OCR languages, not the migrations. It is not awaited: without it
    // the extraction still reads plain text and hands other files to the AI model
    private void WireTextExtraction(IResourceBuilder<ProjectResource> service, IReadOnlySet<string> references)
    {
        if (Options.TextExtraction && service.Resource != Migrations?.Resource && references.Contains(CoworkeeModules.Extraction))
        {
            service.WithReference(Options.TextExtractionServer ?? (IResourceBuilder<IResourceWithConnectionString>)Tika, TikaResource.ConnectionStringName)
                .WithEnvironment("Coworkee__Extraction__OcrLanguages", Options.OcrLanguages);
        }
    }
}
