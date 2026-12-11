using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Cms.Features.Pages;
using Coworkee.Cms.Permissions;
using Coworkee.Cms.Persistence;
using Coworkee.Contracts.Cms;
using Coworkee.Core.Modularity;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Cms;

/// <summary>Pages admins write in Markdown or HTML, with versions, access rules and placement in navigation, header and footer; rendered and sanitized on the server.</summary>
[DependsOn(typeof(CoworkeeIdentityModule), typeof(CoworkeeRealtimeModule), typeof(CoworkeeODataModule))]
public sealed class CoworkeeCmsModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddMessagingFromAssembly(typeof(CoworkeeCmsModule).Assembly);
        services.AddSingleton<IModelContributor, CmsModelContributor>();
        services.AddSingleton<IPermissionDefinitionContributor, CmsPermissionDefinitions>();
        services.AddScoped<CmsAccessService>();
        // the admin list (a data table: search, filters, sorting, export); the source and the access lists stay with the page API
        services.AddODataEntity<Domain.CmsPage>("CmsPages", CmsPermissions.Manage,
            o => o.Hide(p => p.Content, p => p.RenderedHtml, p => p.Translations, p => p.TranslatedTitles, p => p.RoleIds, p => p.GroupIds).DisplayName("CMS pages"));
        services.TryAddSingleton(TimeProvider.System);
    }

    public void ConfigureApplication(WebApplication app)
    {
        var pages = app.MapCoworkeeApi("/api/v1/cms/pages").WithTags("Pages").RequireAuthorization();
        pages.MapGet("/visible", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetVisibleCmsPagesQuery(), ct).ToHttpResult()).AllowAnonymous();
        pages.MapGet("/by-slug/{**slug}", (string slug, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCmsPageBySlugQuery(slug), ct).ToHttpResult()).AllowAnonymous();
        pages.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCmsPagesQuery(), ct).ToHttpResult());
        pages.MapPost("/", (SaveCmsPageRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateCmsPageCommand(body), ct).ToHttpResult());
        pages.MapPost("/preview", (CmsPreviewRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new PreviewCmsPageQuery(body.Format, body.Content), ct).ToHttpResult());
        pages.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCmsPageQuery(id), ct).ToHttpResult());
        pages.MapPut("/{id:guid}", (Guid id, SaveCmsPageRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateCmsPageCommand(id, body), ct).ToHttpResult());
        pages.MapDelete("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteCmsPageCommand(id), ct).ToHttpResult());
        pages.MapGet("/{id:guid}/versions", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCmsPageVersionsQuery(id), ct).ToHttpResult());
        pages.MapGet("/{id:guid}/versions/{number:int}", (Guid id, int number, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetCmsPageVersionQuery(id, number), ct).ToHttpResult());
        pages.MapPost("/{id:guid}/versions/{number:int}/restore", (Guid id, int number, int? expectedVersion, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new RestoreCmsPageVersionCommand(id, number, expectedVersion), ct).ToHttpResult());
    }
}
