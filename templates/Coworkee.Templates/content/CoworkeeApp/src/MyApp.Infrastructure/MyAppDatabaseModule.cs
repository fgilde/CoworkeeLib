#if (auditing)
using Coworkee.Auditing;
using Coworkee.Auditing.History;
#endif
using Coworkee.AuthServer;
using Coworkee.Core.Modularity;
using Coworkee.Localization;
using Coworkee.Mailing;
#if (notifications)
using Coworkee.Notifications;
#endif
using Coworkee.Theming;
#if (webhooks)
using Coworkee.Webhooks;
#endif
#if (withAlerts)
using Coworkee.Alerts;
#endif
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Infrastructure;

[DependsOn(typeof(MyAppInfrastructureModule), typeof(CoworkeeAuthStoreModule), typeof(CoworkeeMailingModule)
#if (auditing)
    , typeof(CoworkeeAuditingModule)
#endif
    , typeof(CoworkeeThemingModule)
#if (notifications)
    , typeof(CoworkeeNotificationsModule)
#endif
    , typeof(Coworkee.Account.CoworkeeAccountModule), typeof(CoworkeeLocalizationModule)
#if (withBackup)
    , typeof(Coworkee.Backup.CoworkeeBackupModule)
#endif
#if (chat)
    , typeof(Coworkee.Chat.CoworkeeChatModule)
#endif
#if (reports)
    , typeof(Coworkee.Reporting.CoworkeeReportingModule)
#endif
#if (cms)
    , typeof(Coworkee.Cms.CoworkeeCmsModule)
#endif
#if (withDynamicEntities)
    , typeof(Coworkee.DynamicEntities.CoworkeeDynamicEntitiesModule)
#endif
#if (externalApis)
    , typeof(Coworkee.ExternalApis.CoworkeeExternalApisModule)
#endif
#if (pdf)
    , typeof(Coworkee.Pdf.CoworkeePdfModule)
#endif
#if (withAiModule)
    , typeof(Coworkee.Ai.CoworkeeAiModule)
#endif
#if (files)
    , typeof(Coworkee.Files.CoworkeeFilesModule)
#endif
#if (features)
    , typeof(Coworkee.Features.CoworkeeFeaturesModule)
#endif
#if (social)
    , typeof(Coworkee.Social.CoworkeeSocialModule)
#endif
#if (workflows)
    , typeof(Coworkee.Workflows.CoworkeeWorkflowsModule)
#endif
#if (webhooks)
    , typeof(Coworkee.Webhooks.CoworkeeWebhooksModule)
#endif
#if (withAlerts)
    , typeof(Coworkee.Alerts.CoworkeeAlertsModule)
#endif
#if (withExtraction)
    , typeof(Coworkee.Extraction.CoworkeeExtractionModule)
#endif
#if (retention)
    , typeof(Coworkee.Retention.CoworkeeRetentionModule)
#endif
#if (extendedAttributes)
    , typeof(Coworkee.ExtendedAttributes.CoworkeeExtendedAttributesModule)
#endif
#if (elasticsearch && (searchEngine == "openSearch"))
    , typeof(Coworkee.Search.OpenSearch.CoworkeeOpenSearchModule)
#elif (elasticsearch && (searchEngine == "meilisearch"))
    , typeof(Coworkee.Search.Meilisearch.CoworkeeMeilisearchModule)
#elif (elasticsearch)
    , typeof(Coworkee.Search.Elasticsearch.CoworkeeElasticsearchModule)
#endif
#if (eventBus == "inProcess")
    , typeof(Coworkee.EventBus.CoworkeeEventBusModule)
#elseif (eventBus == "rabbitMq")
    , typeof(Coworkee.EventBus.RabbitMq.CoworkeeRabbitMqEventBusModule)
#endif
#if (samples)
    , typeof(MyApp.Catalog.MyAppCatalogModule), typeof(MyApp.Documents.MyAppDocumentsModule)
#endif
    )]
public sealed class MyAppDatabaseModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
#if (withDynamicDemo)
        // customers and their moves, declared in code; the migrations publish them (here, so that both the api and the migrations know them)
        context.Services.AddDemoSchemas();
#endif
#if (webhooks)
        // every entity of the app's modules (and every set watched with AddRealtimeWatch) can send webhook events; administrators of the system tenant
        // tune delivery and network protection under Webhooks > Settings, the values here are the defaults
        context.Services.AddCoworkeeWebhooks(webhooks => webhooks.AddAllEntities().WithAdminUI());
#endif
#if (withAlerts)
        // rules may watch every entity of the app's modules; administrators add them under Monitoring > Alerts
        context.Services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());
#endif
#if (auditing && samples)
        context.Services.AddEntityHistory("Products", MyApp.Contracts.Catalog.CatalogPermissions.Products.Edit, (MyApp.Catalog.Domain.Product p) =>
            new MyApp.Catalog.Features.Products.Commands.AddEdit.AddEditProductCommand(p.Id, new MyApp.Contracts.Catalog.AddEditProductRequest
            {
                Name = p.Name, Barcode = p.Barcode, Description = p.Description, ImageDataUrl = p.ImageDataUrl, Rate = p.Rate, BrandId = p.BrandId,
            }));
#endif
    }
}
