using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Mailing;
using Coworkee.OData.Transfer;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Pdf;

/// <summary>
/// Document templates (Scriban HTML, defined in code by <see cref="IPdfTemplateContributor"/> and changed or created per tenant by administrators) rendered
/// as PDF by Gotenberg (<see cref="PdfOptions"/>), as Word and as HTML in process: documents of records (<c>/api/v1/documents</c>) and the formats pdf, docx
/// and html of the list exports. Without a Gotenberg address there is no PDF; Word and HTML still work.
/// </summary>
[DependsOn(typeof(CoworkeeMailingModule), typeof(CoworkeeRealtimeModule), typeof(OData.CoworkeeODataModule))]
public sealed class CoworkeePdfModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddMessagingFromAssembly(typeof(CoworkeePdfModule).Assembly);
        services.AddSingleton<IModelContributor, PdfModelContributor>();
        services.AddSingleton<IPermissionDefinitionContributor, PdfPermissionDefinitions>();
        services.AddSingleton<IPdfTemplateContributor, CorePdfTemplates>();
        services.AddSingleton<PdfTemplateDefinitions>();
        services.AddScoped<IPdfTemplateService, PdfTemplateService>();
        services.TryAddScoped<IExportPdfWriter, PdfExportWriter>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<PdfOptions>().BindConfiguration(PdfOptions.Section)
            .PostConfigure<IConfiguration>((options, configuration) => options.GotenbergUrl ??= configuration.GetConnectionString(PdfOptions.ConnectionStringName));
        services.AddHttpClient<IPdfRenderer, GotenbergPdfRenderer>(GotenbergPdfRenderer.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan);
        if (context.Configuration.GetValue<string>($"{PdfOptions.Section}:GotenbergUrl") is { Length: > 0 } || context.Configuration.GetConnectionString(PdfOptions.ConnectionStringName) is { Length: > 0 })
        {
            services.AddHealthChecks().AddCheck<GotenbergHealthCheck>(GotenbergHealthCheck.Name, tags: [CoworkeeServicesOptions.HealthCheckTag]);
            // the tile's name on the Services page
            services.PostConfigure<CoworkeeServicesOptions>(o => (o.TryGetValue(GotenbergHealthCheck.Name, out var tile) ? tile : o[GotenbergHealthCheck.Name] = new()).Title ??= "Gotenberg");
        }
    }

    public void ConfigureApplication(WebApplication app)
    {
        var pdf = app.MapCoworkeeApi("/api/v1/pdf").WithTags("PDF").RequireAuthorization();
        pdf.MapGet("/status", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPdfStatusQuery(), ct).ToHttpResult());
        pdf.MapGet("/templates", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPdfTemplatesQuery(), ct).ToHttpResult());
        pdf.MapPost("/templates/preview", (SavePdfTemplateRequest body, string? set, string? record, string? format, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new PreviewPdfTemplateQuery(body, set, record, Format(format) ?? ExportFileFormat.Pdf), ct).ToHttpResult());
        pdf.MapGet("/templates/{key}", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPdfTemplateQuery(key), ct).ToHttpResult());
        pdf.MapPut("/templates/{key}", (string key, SavePdfTemplateRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SavePdfTemplateCommand(key, body), ct).ToHttpResult());
        pdf.MapDelete("/templates/{key}", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeletePdfTemplateCommand(key), ct).ToHttpResult());
        pdf.MapGet("/sets", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDocumentSetsQuery(), ct).ToHttpResult());
        pdf.MapGet("/sets/{entitySet}/sample", (string entitySet, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDocumentSampleQuery(entitySet), ct).ToHttpResult());
        pdf.MapGet("/sets/{entitySet}/records", (string entitySet, string? search, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SearchDocumentRecordsQuery(entitySet, search), ct).ToHttpResult());

        // documents of records: the set's view permission, like its export
        var documents = app.MapCoworkeeApi("/api/v1/documents").WithTags("Documents").RequireAuthorization();
        documents.MapGet("/{entitySet}", (string entitySet, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDocumentOptionsQuery(entitySet), ct).ToHttpResult());
        documents.MapGet("/{entitySet}/{key}", async (string entitySet, string key, string? template, string? format, IDispatcher d, CancellationToken ct) =>
                File(await d.SendAsync(new RenderDocumentQuery(entitySet, key, template, Format(format)), ct)))
            .Produces(StatusCodes.Status200OK, contentType: OData.Transfer.DataExport.PdfContentType);
        documents.MapPost("/{entitySet}", async (string entitySet, DocumentsRequest body, IDispatcher d, CancellationToken ct) =>
                File(await d.SendAsync(new RenderDocumentsQuery(entitySet, body), ct)))
            .Produces(StatusCodes.Status200OK, contentType: "application/zip");
    }

    // an unknown name is no format the validators accept
    private static ExportFileFormat? Format(string? format) =>
        string.IsNullOrWhiteSpace(format) ? null : Enum.TryParse<ExportFileFormat>(format, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : (ExportFileFormat)(-1);

    private static IResult File(Core.Results.Result<ExportFile> file) =>
        file.IsSuccess ? Results.File(file.Value.Content, file.Value.ContentType, file.Value.Name) : file.Error!.ToProblem();
}
