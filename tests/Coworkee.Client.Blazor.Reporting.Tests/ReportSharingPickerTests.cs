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

    private (IRenderedComponent<MudDialogProvider> Dialogs, IRenderedComponent<MudPopoverProvider> Popovers, ReportSettings Model) OpenPicker(IReadOnlyList<ReportGroupDto>? groups = null)
    {
        Services.GetRequiredService<ICoworkeeApi>().GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns([ReportPermissions.Share]);
        Reports.GetGroupsAsync(default).ReturnsForAnyArgs(groups ?? [Hamburg, Berlin, Harbour]);
        Reports.GetRolesAsync(default).ReturnsForAnyArgs([]);
        var dialogs = Render<MudDialogProvider>();
        var popovers = Render<MudPopoverProvider>();
        var model = new ReportSettings { Name = "R", Visibility = ReportVisibility.Groups };

        _ = ReportSettingsDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), "Settings", model);

        dialogs.WaitForElement("[data-testid='report-share-groups'] input.mud-input-root").Click();
        popovers.WaitForElement($"[data-group-check='{Hamburg.Id}']");
        return (dialogs, popovers, model);
    }

    // the events are awaited: a plain Change or Click only queues the event while the popover service renders on the dispatcher, and the assertions after it
    // saw the model from before (CI)
    [Fact]
    public async Task Sharing_picks_groups_from_the_tree_and_shows_chips()
    {
        var (dialogs, popovers, model) = OpenPicker();
        const string Chips = "[data-testid='report-share-groups'] .mud-chip";

        await popovers.Find($"[data-group-check='{Hamburg.Id}']").ChangeAsync(true);
        await popovers.Find($"[data-group-check='{Berlin.Id}']").ChangeAsync(true);

        model.GroupIds.ShouldContain(Hamburg.Id);
        model.GroupIds.ShouldContain(Berlin.Id);
        model.GroupIds.ShouldContain(Harbour.Id); // sub-groups are included by default
        dialogs.WaitForAssertion(() => dialogs.FindAll(Chips).Count.ShouldBe(3));

        await dialogs.InvokeAsync(() => dialogs.FindAll(Chips).Single(c => c.TextContent.Contains("Berlin")).QuerySelector(".mud-chip-close-button")!.ClickAsync());
        dialogs.WaitForAssertion(() => dialogs.FindAll(Chips).Count.ShouldBe(2));
        model.GroupIds.ShouldNotContain(Berlin.Id);
        model.GroupIds.ShouldContain(Hamburg.Id);
    }

    [Fact]
    public async Task Without_sub_groups_only_the_checked_group_is_stored()
    {
        var (dialogs, popovers, model) = OpenPicker();

        await popovers.Find("[data-testid='report-share-include-subgroups']").ChangeAsync(false);
        await popovers.Find($"[data-group-check='{Hamburg.Id}']").ChangeAsync(true);

        model.GroupIds.ShouldBe([Hamburg.Id]);
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-testid='report-share-groups'] .mud-chip").Count.ShouldBe(1));
        dialogs.Find("[data-testid='report-share-count']").TextContent.Trim().ShouldBe($"1 of {SaveReportRequest.MaxGroups} groups");
    }

    [Fact]
    public async Task A_parent_whose_subtree_exceeds_the_limit_blocks_apply()
    {
        // the parent and as many sub-groups as a report may be shared with: one more than allowed
        List<ReportGroupDto> units = [.. Enumerable.Range(1, SaveReportRequest.MaxGroups).Select(i => new ReportGroupDto(Guid.NewGuid(), Hamburg.Id, $"00001.{i:D5}", $"Unit {i:D3}"))];
        var (dialogs, popovers, model) = OpenPicker([Hamburg, Berlin, .. units]);
        const string Apply = "[data-testid='report-settings-ok']";
        dialogs.Find(Apply).HasAttribute("disabled").ShouldBeFalse();

        await popovers.Find($"[data-group-check='{Hamburg.Id}']").ChangeAsync(true);

        model.GroupIds.Count.ShouldBe(SaveReportRequest.MaxGroups + 1);
        dialogs.Find(Apply).HasAttribute("disabled").ShouldBeTrue();
        var count = dialogs.Find("[data-testid='report-share-count']");
        count.TextContent.ShouldContain($"At most {SaveReportRequest.MaxGroups} groups.");
        count.TextContent.ShouldContain($"{SaveReportRequest.MaxGroups + 1} of {SaveReportRequest.MaxGroups} groups");
        count.ClassList.ShouldContain("mud-error-text");

        // without the sub-groups it fits again
        await popovers.Find("[data-testid='report-share-include-subgroups']").ChangeAsync(false);
        await popovers.Find($"[data-group-check='{Hamburg.Id}']").ChangeAsync(false);
        dialogs.Find(Apply).HasAttribute("disabled").ShouldBeFalse();
    }
}
