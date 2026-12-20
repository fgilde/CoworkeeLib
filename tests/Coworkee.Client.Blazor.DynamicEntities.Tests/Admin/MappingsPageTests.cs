using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using NSubstitute;
using MappingsPage = Coworkee.Client.Blazor.DynamicEntities.Pages.Admin.Mappings;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

/// <summary>The mappings page, its editor with the live preview and the AI, and "view as" on a list.</summary>
public sealed class MappingsPageTests : AdminTestBase
{
    private static readonly DynamicMappingDto Leads = new(Guid.NewGuid(), "Moves as leads", "Moves", "Leads", [new("Code", "{Number}")], 4);

    private List<DynamicMappingDto> Mappings { get; } = [Leads];

    public MappingsPageTests()
    {
        Api.GetMappingsAsync(default, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<DynamicMappingDto>>([.. Mappings]));
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([new DataTransferSetDto("Moves", false, true, []), new DataTransferSetDto("Leads", false, true, [])]);
        Api.GetMappingFieldsAsync("Moves", "Leads", Arg.Any<CancellationToken>()).Returns(new DynamicMappingFieldsDto(["Number", "Volume"],
            [new ImportFieldDto("Code", "Code", "String", true), new ImportFieldDto("Size", "Size", "Decimal", false)]));
        Api.PreviewMappingAsync(default!, default).ReturnsForAnyArgs(call => Task.FromResult<IReadOnlyList<DynamicMappedRecordDto>>(
        [
            new(Guid.NewGuid(), call.Arg<DynamicMappingPreviewRequest>().Rules.ToDictionary(r => r.Target, r => (object?)JsonSerializer.SerializeToElement(r.Target == "Size" ? 4m : (object)"M-1")),
                new Dictionary<string, string>()),
        ]));
    }

    [Fact]
    public void The_mappings_show_and_follow_changes_of_other_administrators()
    {
        var page = Render<MappingsPage>();
        page.WaitForAssertion(() => page.Find("[data-mapping='Moves as leads']"));

        Mappings.Add(Leads with { Id = Guid.NewGuid(), Title = "Moves as offers" });
        Realtime.Push(DynamicEntitiesTopics.Schemas);

        page.WaitForAssertion(() => page.FindAll("[data-mapping]").Count.ShouldBe(2));
    }

    [Fact]
    public async Task The_editor_previews_each_rule_takes_the_ai_suggestions_for_empty_fields_and_saves_with_the_token()
    {
        Api.SuggestMappingAsync(default!, default).ReturnsForAnyArgs([new MappingRule("Size", "{Volume} * 2")]);
        Api.UpdateMappingAsync(default, default!, default, default).ReturnsForAnyArgs(Leads);

        var shown = await OpenAsync(() => MappingDialog.ShowAsync(DialogService, L, Leads), "mapping-dialog");

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-preview']").TextContent.ShouldContain("M-1"));
        Dialogs.Find("[data-testid='mapping-source-names']").TextContent.ShouldContain("{Volume}");

        await Dialogs.Find("[data-testid='mapping-suggest']").ClickAsync(new());
        await Api.Received(1).SuggestMappingAsync(Arg.Is<DynamicMappingSuggestRequest>(r => r.SourceSet == "Moves" && r.TargetSet == "Leads" && r.Rules!.Single().Target == "Code"),
            Arg.Any<CancellationToken>());
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-preview']").TextContent.ShouldContain("4"));

        await Dialogs.Find("[data-testid='mapping-save']").ClickAsync(new());
        (await shown).ShouldBe(Leads);
        await Api.Received(1).UpdateMappingAsync(Leads.Id,
            Arg.Is<DynamicMappingRequest>(r => r.Rules.Count == 2 && r.Rules.Any(x => x.Target == "Size" && x.Formula == "{Volume} * 2")), 4, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_list_views_its_records_as_the_target_of_a_mapping()
    {
        Api.ViewMappingAsync(Leads.Id, null, Arg.Any<CancellationToken>()).Returns(new DynamicMappingViewDto(
            [new ImportFieldDto("Code", "Code", "String", true)],
            [new(Guid.NewGuid(), new Dictionary<string, object?> { ["Code"] = JsonSerializer.SerializeToElement("L-1") }, new Dictionary<string, string>())]));
        var menu = Render<MappingMenu>(p => p.Add(m => m.Set, "Moves"));

        await menu.WaitForElement("[data-testid='mapping-menu'] button").ClickAsync(new());
        Popovers.WaitForElement("[data-testid='mapping-transfer']").TextContent.ShouldContain("Moves as leads");
        _ = Popovers.Find("[data-testid='mapping-view-as']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-view-table']").TextContent.ShouldContain("L-1"));
    }
}
