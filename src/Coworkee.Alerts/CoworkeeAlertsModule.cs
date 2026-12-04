using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Application.Retention;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Alerts;
using Coworkee.Core.Modularity;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Alerts;

/// <summary>Rule alerts: rows of an entity set that match a filter, are overdue, stale or changed too much notify the rule's recipients and stay open until they clear.</summary>
[DependsOn(typeof(CoworkeeIdentityModule), typeof(CoworkeeBackgroundJobsModule), typeof(CoworkeeNotificationsModule), typeof(OData.CoworkeeODataModule))]
public sealed class CoworkeeAlertsModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddOptions<AlertOptions>().BindConfiguration(AlertOptions.Section);
        services.AddMessagingFromAssembly(typeof(CoworkeeAlertsModule).Assembly);
        services.AddSingleton<IModelContributor, AlertModelContributor>();
        services.AddSingleton<IPermissionDefinitionContributor, AlertPermissionDefinitions>();
        services.AddSingleton<AlertEntities>();
        services.AddSingleton<AlertWatches>();
        services.AddHostedService<AlertWatchesWarmup>();
        services.AddScoped<AlertRaiser>();
        services.AddScoped<IAlertSignals, AlertSignals>();
        services.AddScoped<Infrastructure.Changes.IEntityChangeSink, AlertChangeSink>();
        services.AddScoped<Application.Privacy.IPersonalDataContributor, AlertPersonalData>();
        services.AddScoped<AlertHistoryRetention>();
        services.AddRetentionTarget<AlertHistoryRetention>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddRecurringJob<AlertJob>(AlertJob.Id, AlertJob.Cron);
        services.AddNotificationTypes(n => n.Add(AlertRaiser.NotificationType, "Alerts", "Rule alerts", email: true));
    }

    public void ConfigureApplication(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/alerts").WithTags("Alerts").RequireAuthorization();
        api.MapGet("/rules", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetAlertRulesQuery(), ct).ToHttpResult());
        api.MapGet("/sets", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetAlertSetsQuery(), ct).ToHttpResult());
        api.MapGet("/fields/{entitySet}", (string entitySet, string[]? path, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetAlertFieldsQuery(entitySet, path), ct).ToHttpResult());
        api.MapPost("/preview", (AlertRuleRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new PreviewAlertRuleQuery(body), ct).ToHttpResult());
        api.MapPost("/rules", (AlertRuleRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateAlertRuleCommand(body), ct).ToHttpResult());
        api.MapPut("/rules/{id:guid}", (Guid id, AlertRuleRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateAlertRuleCommand(id, body), ct).ToHttpResult());
        api.MapDelete("/rules/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteAlertRuleCommand(id), ct).ToHttpResult());
        api.MapPost("/rules/{id:guid}/run", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new RunAlertRuleCommand(id), ct).ToHttpResult());
        api.MapGet("/occurrences", (bool? open, Guid? ruleId, int? take, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetAlertOccurrencesQuery(open ?? true, ruleId, take ?? 200), ct).ToHttpResult());
        api.MapPost("/occurrences/acknowledge", (AcknowledgeAlertsRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new AcknowledgeAlertsCommand(body.Ids), ct).ToHttpResult());
    }
}
