using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Reporting;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Reporting.Tests;

public sealed class ReportNavigationTargetsTests : ReportingTestBase
{
    private static ReportSummaryDto Report(string name, ReportVisibility visibility = ReportVisibility.Private) =>
        new(Guid.CreateVersion7(), name, null, null, visibility, "Ada", true, false, 1, [], null);

    private INavigationTargetProvider Provider()
    {
        Services.AddScoped<INavigationTargetProvider, ReportNavigationTargets>();
        return Services.GetRequiredService<INavigationTargetProvider>();
    }

    [Fact]
    public void Href_opens_the_report()
    {
        var id = Guid.CreateVersion7().ToString();

        Provider().Href(id).ShouldBe($"/reports/{id}");
    }

    [Fact]
    public async Task Openable_are_the_reports_the_user_sees()
    {
        var mine = Report("Mine");
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([mine]);

        var openable = await Provider().OpenableAsync([mine.Id.ToString(), Guid.CreateVersion7().ToString()]);

        openable.ShouldBe([mine.Id.ToString()]);
    }

    [Fact]
    public async Task Pickable_names_the_sharing()
    {
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([Report("A"), Report("B", ReportVisibility.Organisation)]);

        var targets = await Provider().PickableAsync();

        targets.Select(t => (t.Title, t.Access)).ShouldBe([("A", "Only the owner"), ("B", "Everyone")]);
    }
}
