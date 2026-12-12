using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.GlobalSearch;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Shop.Sales.Domain;
using Shop.Sales.Endpoints;
using Shop.Sales.Permissions;
using Shop.Sales.Persistence;
using Shop.Contracts.Sales;

namespace Shop.Sales;

[DependsOn(typeof(CoworkeeODataModule))]
public sealed class ShopSalesModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddMessagingFromAssembly(typeof(ShopSalesModule).Assembly);
        context.Services.AddSingleton<IModelContributor, OrderModelContributor>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, OrderPermissionDefinitions>();
        context.Services.AddODataEntity<Order>("Orders", SalesPermissions.Orders.View);
        context.Services.AddGlobalSearch<Order>(s => s.Fields(e => e.Number, e => e.Contact, e => e.Mail, e => e.Site, e => e.Note, e => e.Code, e => e.Tag).Page("/sales/orders"));
        context.Services.AddSingleton<IModelContributor, LineModelContributor>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, LinePermissionDefinitions>();
        context.Services.AddODataEntity<Line>("Lines", SalesPermissions.Lines.View);
        context.Services.AddGlobalSearch<Line>(s => s.Fields(e => e.Product).Page("/sales/lines"));
        context.Services.AddSingleton<IModelContributor, TicketModelContributor>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, TicketPermissionDefinitions>();
        context.Services.AddODataEntity<Ticket>("Tickets", SalesPermissions.Tickets.View);
        context.Services.AddGlobalSearch<Ticket>(s => s.Fields(e => e.Title, e => e.Status).Page("/sales/tickets"));
        Features.Tickets.TicketWorkflow.AddTicketWorkflow(context.Services);
        context.Services.AddSingleton<IModelContributor, TagModelContributor>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, TagPermissionDefinitions>();
        context.Services.AddODataEntity<Tag>("Tags", SalesPermissions.Tags.View);
    }

    public void ConfigureApplication(WebApplication app)
    {
        app.MapOrderEndpoints();
        app.MapLineEndpoints();
        app.MapTicketEndpoints();
        app.MapTagEndpoints();
    }
}
