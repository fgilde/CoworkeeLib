using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Configuration;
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
/// PDF templates (Scriban HTML, defined in code by <see cref="IPdfTemplateContributor"/> and changed or created per tenant by administrators) rendered by
/// Gotenberg (<see cref="PdfOptions"/>), and the format pdf of the list exports. Without a Gotenberg address templates stay editable, nothing is rendered.
/// </summary>
[DependsOn(typeof(CoworkeeMailingModule), typeof(CoworkeeRealtimeModule))]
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
        pdf.MapPost("/templates/preview", (SavePdfTemplateRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new PreviewPdfTemplateQuery(body), ct).ToHttpResult());
        pdf.MapGet("/templates/{key}", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPdfTemplateQuery(key), ct).ToHttpResult());
        pdf.MapPut("/templates/{key}", (string key, SavePdfTemplateRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SavePdfTemplateCommand(key, body), ct).ToHttpResult());
        pdf.MapDelete("/templates/{key}", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeletePdfTemplateCommand(key), ct).ToHttpResult());
    }
}
