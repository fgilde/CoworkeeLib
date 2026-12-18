using Coworkee.Application.Authorization;
using Coworkee.Application.Privacy;
using Coworkee.AspNetCore;
using Coworkee.Auditing;
using Coworkee.BackgroundJobs;
using Coworkee.Core.Modularity;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.Files;
using Coworkee.Files.Attachments;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities;

/// <summary>
/// Dynamic entities: schemas an administrator defines at runtime (groups, typed properties, versions, references and "belongs to"), whose records are
/// entity sets like those of compiled entities.
/// </summary>
[DependsOn(typeof(CoworkeeIdentityModule), typeof(CoworkeeBackgroundJobsModule), typeof(CoworkeeRealtimeModule), typeof(OData.CoworkeeODataModule),
    typeof(CoworkeeAuditingModule), typeof(CoworkeeFilesModule), typeof(CoworkeeAttachmentsModule))]
public sealed class CoworkeeDynamicEntitiesModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddSingleton<IModelContributor, DynamicEntitiesModelContributor>();
        services.AddSingleton<IPermissionDefinitionContributor, DynamicEntitiesPermissionDefinitions>();
        services.AddScoped<IPersonalDataContributor, DynamicEntitiesPersonalData>();

        // the source is a singleton (EntityDbContexts is one); the context it hands out belongs to the scope
        services.AddSingleton<DynamicContexts>();
        services.AddSingleton<IEntityDbContextSource>(provider => provider.GetRequiredService<DynamicContexts>());
        services.AddScoped<DynamicScope>();
        services.AddScoped<DynamicDdl>();
    }

    public void ConfigureApplication(WebApplication app)
    {
    }
}
