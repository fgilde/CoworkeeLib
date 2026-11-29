using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Reporting.Components;
using Coworkee.Contracts.Reporting;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Reporting.Tests;

public sealed class ReportSharingPickerTests : ReportingTestBase
{
    private static readonly ReportGroupDto Hamburg = new(Guid.NewGuid(), null, "00001", "Hamburg");
    private static readonly ReportGroupDto Berlin = new(Guid.NewGuid(), null, "00002", "Berlin");
    private static readonly ReportGroupDto Harbour = new(Guid.NewGuid(), Hamburg.Id, "00001.00001", "Harbour");

    private (IRenderedComponent<MudDialogProvider> Dialogs, IRenderedComponent<MudPopoverProvider> Popovers, ReportSettings Model) OpenPicker()
    {
        Services.GetRequiredService<ICoworkeeApi>().GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns([ReportPermissions.Share]);
        Reports.GetGroupsAsync(default).ReturnsForAnyArgs([Hamburg, Berlin, Harbour]);
        Reports.GetRolesAsync(default).ReturnsForAnyArgs([]);
        var dialogs = Render<MudDialogProvider>();
        var popovers = Render<MudPopoverProvider>();
        var model = new ReportSettings { Name = "R", Visibility = ReportVisibility.Groups };

        _ = ReportSettingsDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), "Settings", model);

        dialogs.WaitForElement("[data-testid='report-share-groups'] input.mud-input-root").Click();
        popovers.WaitForElement($"[data-group-check='{Hamburg.Id}']");
        return (dialogs, popovers, model);
    }

    [Fact]
    public void Sharing_picks_groups_from_the_tree_and_shows_chips()
    {
        var (dialogs, popovers, model) = OpenPicker();
        const string Chips = "[data-testid='report-share-groups'] .mud-chip";

        popovers.Find($"[data-group-check='{Hamburg.Id}']").Change(true);
        popovers.Find($"[data-group-check='{Berlin.Id}']").Change(true);

        model.GroupIds.ShouldContain(Hamburg.Id);
        model.GroupIds.ShouldContain(Berlin.Id);
        model.GroupIds.ShouldContain(Harbour.Id); // sub-groups are included by default
        dialogs.WaitForAssertion(() => dialogs.FindAll(Chips).Count.ShouldBe(3));

        dialogs.FindAll(Chips).Single(c => c.TextContent.Contains("Berlin")).QuerySelector(".mud-chip-close-button")!.Click();
        dialogs.WaitForAssertion(() => dialogs.FindAll(Chips).Count.ShouldBe(2));
        model.GroupIds.ShouldNotContain(Berlin.Id);
        model.GroupIds.ShouldContain(Hamburg.Id);
    }

    [Fact]
    public void Without_sub_groups_only_the_checked_group_is_stored()
    {
        var (dialogs, popovers, model) = OpenPicker();

        popovers.Find("[data-testid='report-share-include-subgroups']").Change(false);
        popovers.Find($"[data-group-check='{Hamburg.Id}']").Change(true);

        model.GroupIds.ShouldBe([Hamburg.Id]);
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-testid='report-share-groups'] .mud-chip").Count.ShouldBe(1));
    }
}
