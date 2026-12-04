using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Authentication;
using Coworkee.AspNetCore.Http;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Outbox;
using Coworkee.ResponseFilters;
using MyApp.Application.System;
#if (samples)
using MyApp.Catalog;
#endif
#if (withElsa && samples)
using Coworkee.Workflows.Elsa;
#endif
using MyApp.Infrastructure;

namespace MyApp.Api;

#if (withElsa && developerPortal)
[DependsOn(typeof(MyAppDatabaseModule), typeof(Coworkee.Workflows.Elsa.CoworkeeWorkflowsElsaModule), typeof(Coworkee.Developer.CoworkeeDeveloperModule))]
#elseif (withElsa)
[DependsOn(typeof(MyAppDatabaseModule), typeof(Coworkee.Workflows.Elsa.CoworkeeWorkflowsElsaModule))]
#elseif (developerPortal)
[DependsOn(typeof(MyAppDatabaseModule), typeof(Coworkee.Developer.CoworkeeDeveloperModule))]
#else
[DependsOn(typeof(MyAppDatabaseModule))]
#endif
public sealed class MyAppApiModule : CoworkeeModule, IWebModule
{
    public const string Audience = "myapp_api";

    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeOutboxProcessing<MyAppDbContext>();
#if (samples)
        context.Services.AddCoworkeeResponseFilters([typeof(MyAppCatalogModule).Assembly]);
#else
        context.Services.AddCoworkeeResponseFilters([typeof(MyAppApiModule).Assembly]);
#endif
        context.Services.AddCoworkeeApiAuthentication(context.Configuration, Audience);
#if (withElsa && samples)
        context.Services.AddWorkflow<Workflows.ProductApprovedWorkflow>();
        // changes of these types start the trigger Entity changed, also in workflows drawn in Elsa Studio; watch more types the same way
        context.Services.AddCoworkeeElsa(elsa => elsa.Watch<Catalog.Domain.Product>("Products").Watch<Catalog.Domain.Brand>("Brands"));
#endif
    }

    public void ConfigureApplication(WebApplication app)
    {
        var system = app.MapGroup("/api/v1/system").WithTags("System");
        system.MapGet("/info", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.SendAsync(new GetSystemInfo(), ct).ToHttpResult())
            .WithName("GetSystemInfo");
    }
}
