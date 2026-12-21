using Coworkee.Application.Authorization;
using Coworkee.Application.Privacy;
using Coworkee.AspNetCore;
using Coworkee.Auditing;
using Coworkee.BackgroundJobs;
using Coworkee.Core.Modularity;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Consumers;
using Coworkee.Extraction;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.OData;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Coworkee.Files;
using Coworkee.Files.Attachments;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Coworkee.Application.Messaging;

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

        // the schema administration: requests, their validators, and what they share
        services.AddMessagingFromAssembly(typeof(CoworkeeDynamicEntitiesModule).Assembly);
        services.AddScoped<Schemas.SchemaStore>();
        // what the other requests on records share with the four of a record: the set with its permission, the record as the user sees it
        services.AddScoped<Records.RecordHandlers>();
        services.AddScoped<ValueLists.RecomputeQueue>();
        services.AddScoped<ValueLists.QueuedAfterCommit>();
        services.AddScoped<Infrastructure.Changes.IEntityChangeSink>(provider => provider.GetRequiredService<ValueLists.QueuedAfterCommit>());
        services.AddScoped<Records.RecordFormulas>();
        services.AddScoped<Mappings.DynamicMappings>();
        services.AddScoped<Schemas.SchemaDeletion>();
        services.AddScoped<IEntitySetUsage, Schemas.DynamicMappingSetUsage>();
        services.AddScoped<OData.Mapping.IMappingSourceContext, Mappings.DynamicMappingSource>();
        services.AddScoped<OData.Mapping.IFormulaConstants, ValueLists.FormulaConstants>();
        // the import from documents: offered when the app has the extraction module (IDocumentExtractionService), its sources are known either way
        services.AddDocumentSource<Documents.ImportDocumentSource>(Documents.DocumentImportSources.ImportKind);
        services.AddDocumentSource<Documents.ReferenceImageSource>(Documents.DocumentImportSources.ReferenceKind);
        services.TryAddSingleton(TimeProvider.System);

        // the developer API, and the schemas declared in code (AddDynamicEntities), published by the seed
        services.AddScoped<Api.IDynamicEntities, Api.DynamicEntities>();
        services.AddDynamicEntities();
        services.AddTransient<Application.Setup.ISeedContributor, Schemas.CodeSchemaSync>();

        // catalog, generation, activation: the published schemas are entity sets on every host, without a restart
        services.AddSingleton<DynamicSchemaCatalog>();
        services.AddSingleton<DynamicRuntime>();
        services.AddSingleton<DynamicPermissionDefinitions>();
        services.AddSingleton<IStoredPermissionDefinitions>(provider => provider.GetRequiredService<DynamicPermissionDefinitions>());
        services.AddSingleton<IStartupFilter, DynamicGenerationFilter>();
        services.AddHostedService<DynamicFollower>();
        services.AddHostedService<Schemas.DynamicSchemaJobSweep>();
        // outside the save of the pipeline: a unique value two saves took at once is the error of the check, not the database's
        services.AddRequestMiddleware<Records.RecordUniqueMiddleware>();
        // after the library's handler: it knows its own exceptions, this one the two of a changed schema
        services.AddExceptionHandler<DynamicExceptionHandler>();
        services.AddScoped<IInterceptor>(provider => new CacheTagInterceptor<DynamicSchema>(provider.GetRequiredService<HybridCache>(), DynamicSchemaCatalog.CacheTag));
        services.AddSingleton<IRealtimeTopicMapper, DynamicSchemaTopics>();
        // what lists the sets by itself: history, global search and attachments follow the served sets; webhooks, alerts, reports and transfer the registry
        services.AddSingleton<Auditing.History.IEntityHistorySource, DynamicHistory>();
        services.AddSingleton<Application.GlobalSearch.IGlobalSearchProviderSource, DynamicSearch>();
        services.AddSingleton<IRecordAttachmentTypeSource, DynamicAttachments>();
        services.AddScoped(typeof(IODataEntityFilter<>), typeof(DynamicTenantFilter<>));
        // a record under another one is seen only with its owner
        services.AddScoped(typeof(IODataEntityFilter<>), typeof(DynamicOwnerFilter<>));
        // first in the list: the hub asks the first authorizer that handles a topic, and the library's own takes every "type:" and "entity:" topic
        // (it knows the app's model only and would deny these)
        services.Insert(0, ServiceDescriptor.Scoped<IRealtimeTopicAuthorizer, DynamicTopicAuthorizer>());
    }

    public void ConfigureApplication(WebApplication app)
    {
        Schemas.SchemaEndpoints.Map(app);
        Schemas.DescriptionEndpoints.Map(app);
        ValueLists.ValueListEndpoints.Map(app);
        Records.RecordEndpoints.Map(app);
        Documents.DocumentImportEndpoints.Map(app);
        Mappings.DynamicMappingEndpoints.Map(app);
    }
}
