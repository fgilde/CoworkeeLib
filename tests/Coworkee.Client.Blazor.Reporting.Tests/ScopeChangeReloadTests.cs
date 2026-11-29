using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Reporting.Api;
using Coworkee.Client.Blazor.Reporting.Components;
using Coworkee.Client.Blazor.Reporting.Pages;
using Coworkee.Contracts.Reporting;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Reporting.Tests;

/// <summary>Another group selection shows other rows: facet counts, the dashboard and the report list load again.</summary>
public sealed class ScopeChangeReloadTests : ReportingTestBase
{
    public ScopeChangeReloadTests()
    {
        Services.AddScoped<GroupScopeState>();
        Services.GetRequiredService<ICoworkeeApi>().GetMyPermissionsAsync(default).ReturnsForAnyArgs([ReportPermissions.View]);
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([]);
        Reports.GetDashboardAsync(default).ReturnsForAnyArgs(new DashboardReportDto(null, null, null));
    }

    private void SelectGroups() => Services.GetRequiredService<GroupScopeState>().SelectAsync([]).GetAwaiter().GetResult();

    [Fact]
    public void Facet_counts_reload_on_scope_change()
    {
        var facet = Render<ReportFacetFilter>(p => p.Add(x => x.EntitySet, "SalesOrders").Add(x => x.Selection, new FacetSelection()));
        var before = OData.ReceivedCalls().Count();
        before.ShouldBeGreaterThan(0);

        SelectGroups();

        facet.WaitForAssertion(() => OData.ReceivedCalls().Count().ShouldBeGreaterThan(before));
    }

    [Fact]
    public void Dashboard_reloads_on_scope_change()
    {
        var dashboard = Render<ReportDashboard>();
        dashboard.WaitForAssertion(() => Reports.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IReportsApi.GetDashboardAsync)).ShouldBe(1));

        SelectGroups();

        dashboard.WaitForAssertion(() => Reports.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IReportsApi.GetDashboardAsync)).ShouldBe(2));
    }

    [Fact]
    public void Report_list_reloads_on_scope_change()
    {
        var list = Render<Reports>();
        list.WaitForAssertion(() => Reports.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IReportsApi.GetReportsAsync)).ShouldBe(1));

        SelectGroups();

        list.WaitForAssertion(() => Reports.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IReportsApi.GetReportsAsync)).ShouldBe(2));
    }
}
