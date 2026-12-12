using Coworkee.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Shop.Sales.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Features.Tickets;

/// <summary>The process of tickets, written from the workflow of the spec; guards (When), actions (Then, OnEnter) and more belong here.</summary>
public static class TicketWorkflow
{
    public const string EntityType = "Tickets";

    public static IServiceCollection AddTicketWorkflow(this IServiceCollection services) =>
        services.AddCoworkeeWorkflows(workflows => workflows.Entity<Ticket>(EntityType, flow =>
        {
            flow.Initial("Open").Describe(e => e.Title).Link(_ => "/sales/tickets").MirrorTo(e => e.Status);
            flow.Transition("Close", ["Open"], "Closed").RequiresPermission(SalesPermissions.Tickets.Edit);
        }));
}
