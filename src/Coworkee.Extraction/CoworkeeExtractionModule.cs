using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Application.Privacy;
using Coworkee.Application.Retention;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Extraction;
using Coworkee.Core.Modularity;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData.Transfer.Import;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Extraction;

/// <summary>
/// Document data extraction: the text of a document (Apache Tika with OCR at <c>ConnectionStrings:tika</c>) and the values of a schema extracted with the
/// app's AI model, stored next to the document with evidence per field, corrected by people, and PDFs and pictures in the import wizard.
/// </summary>
[DependsOn(typeof(CoworkeeIdentityModule), typeof(CoworkeeBackgroundJobsModule), typeof(CoworkeeRealtimeModule), typeof(OData.CoworkeeODataModule))]
public sealed class CoworkeeExtractionModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddOptions<DocumentExtractionOptions>().BindConfiguration(DocumentExtractionOptions.Section);
        services.AddMessagingFromAssembly(typeof(CoworkeeExtractionModule).Assembly);
        services.AddSingleton<IModelContributor, ExtractionModelContributor>();
        services.AddSingleton<IPermissionDefinitionContributor, ExtractionPermissionDefinitions>();
        services.AddHttpClient(DocumentTextReader.HttpClientName);
        services.TryAddScoped<IDocumentTextReader, DocumentTextReader>();
        services.TryAddScoped<IDocumentDataExtractor, DocumentDataExtractor>();
        services.TryAddScoped<IDocumentExtractionService, DocumentExtractionService>();
        services.AddScoped<ExtractionRunner>();
        services.AddDocumentSource<FileDocumentSource>(DocumentSource.FileKind);
        services.AddScoped<IRealtimeTopicAuthorizer, ExtractionTopicAuthorizer>();
        services.AddScoped<IImportDocumentReader, ImportDocumentReader>();
        services.AddScoped<IPersonalDataContributor, ExtractionPersonalData>();
        services.AddScoped<ExtractionRetention>();
        services.AddRetentionTarget<ExtractionRetention>();
        services.TryAddSingleton(TimeProvider.System);
    }

    public void ConfigureApplication(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/extractions").WithTags("Extraction").RequireAuthorization();
        api.MapGet("/status", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetExtractionAvailabilityQuery(), ct).ToHttpResult());
        api.MapGet("/{kind}/{id}", (string kind, string id, string schema, bool? text, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetDocumentExtractionQuery(kind, id, schema, text ?? false), ct).ToHttpResult());
        api.MapPost("/{kind}/{id}", (string kind, string id, string schema, bool? again, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new StartDocumentExtractionCommand(new DocumentSource(kind, id), schema, again ?? false), ct).ToHttpResult());
        api.MapPut("/{kind}/{id}/corrections", (string kind, string id, string schema, SaveExtractionCorrectionsRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveExtractionCorrectionsCommand(new DocumentSource(kind, id), schema, body.Values), ct).ToHttpResult());
        api.MapGet("/{kind}/{id}/text", (string kind, string id, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new ReadDocumentTextQuery(kind, id), ct).ToHttpResult());
    }
}
