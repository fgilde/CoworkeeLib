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
            new(Guid.NewGuid(), (call.Arg<DynamicMappingPreviewRequest>()?.Rules ?? []).ToDictionary(r => r.Target, r => (object?)JsonSerializer.SerializeToElement(r.Target == "Size" ? 4m : (object)"M-1")),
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
        Dialogs.Find("[data-testid='mapping-explorer']").TextContent.ShouldContain("Volume");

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
    public async Task The_editor_maps_by_name_marks_required_fields_without_a_rule_and_shows_live_values_of_the_chosen_record()
    {
        Assistant.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new Contracts.Ai.AiStatusDto(false));
        Api.GetMappingFieldsAsync("Moves", "Leads", Arg.Any<CancellationToken>()).Returns(new DynamicMappingFieldsDto(["Customer", "Number", "Size"],
            [new ImportFieldDto("Code", "Code", "String", true), new ImportFieldDto("Size", "Size", "Decimal", false), new ImportFieldDto("Note", "Note", "String", true)],
            [new FormulaFieldDto("Number", "Text"), new FormulaFieldDto("Size", "Number"), new FormulaFieldDto("Customer", "Customer", FormulaFieldKind.Reference),
                new FormulaFieldDto("Customer.Name", "Text")]));
        var sizes = new[] { 4m, 7m };
        Api.PreviewMappingAsync(default!, default).ReturnsForAnyArgs(call => Task.FromResult<IReadOnlyList<DynamicMappedRecordDto>>([.. sizes.Select(size =>
            new DynamicMappedRecordDto(Guid.NewGuid(), call.Arg<DynamicMappingPreviewRequest>().Rules.ToDictionary(r => r.Target, r => (object?)JsonSerializer.SerializeToElement(size)),
                new Dictionary<string, string>()))]));

        _ = await OpenAsync(() => MappingDialog.ShowAsync(DialogService, L, Leads with { Rules = [] }), "mapping-dialog");
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-required-Code']"));
        Dialogs.Find("[data-testid='mapping-required-Note']");
        // no AI in this app: no button for it
        Dialogs.FindAll("[data-testid='mapping-suggest']").ShouldBeEmpty();
        // the explorer offers the reference with its members
        Dialogs.Find("[data-testid='mapping-explorer'] [data-path='Customer']");

        await Dialogs.Find("[data-testid='mapping-by-name']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Find("input[data-testid='mapping-rule-Size-input']").GetAttribute("value").ShouldBe("{Size}"));
        Dialogs.FindAll("[data-testid='mapping-required-Code']").ShouldNotBeEmpty();
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-rule-Size-live']").TextContent.ShouldContain("4"));

        // another record of the preview: its values
        await Dialogs.FindAll("[data-testid='mapping-preview'] tbody tr")[1].ClickAsync(new());
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-rule-Size-live']").TextContent.ShouldContain("7"));
        Dialogs.FindAll("[data-testid='mapping-preview'] tbody tr")[1].GetAttribute("data-sample").ShouldBe("true");
    }

    [Fact]
    public async Task The_live_value_of_a_field_that_takes_a_record_is_the_record_s_title()
    {
        Assistant.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new Contracts.Ai.AiStatusDto(false));
        var acme = Guid.NewGuid();
        Api.GetMappingFieldsAsync("Moves", "Leads", Arg.Any<CancellationToken>()).Returns(new DynamicMappingFieldsDto(["Customer"],
            [new ImportFieldDto("Customer", "Customer", "Guid", false, LookupSet: "Customers")],
            [new FormulaFieldDto("Customer", "Customer", FormulaFieldKind.Reference)]));
        Api.PreviewMappingAsync(default!, default).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<DynamicMappedRecordDto>>(
            [new DynamicMappedRecordDto(Guid.NewGuid(), new Dictionary<string, object?> { ["Customer"] = JsonSerializer.SerializeToElement(acme) }, new Dictionary<string, string>())]));
        Api.LookupAsync("Customers", Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns([new ReferenceTitleDto(acme, "Acme Ltd")]);

        _ = await OpenAsync(() => MappingDialog.ShowAsync(DialogService, L, Leads with { Rules = [new MappingRule("Customer", "{Customer}")] }), "mapping-dialog");

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='mapping-rule-Customer-live']").TextContent.ShouldContain("Acme Ltd"));
        Dialogs.Find("[data-testid='mapping-preview'] tbody td").TextContent.ShouldContain("Acme Ltd");
        await Api.Received(1).LookupAsync("Customers", Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids!.SequenceEqual(new[] { acme })), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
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

    [Fact]
    public async Task A_list_transfers_only_its_selected_records_and_the_confirmation_names_how_many()
    {
        var menu = Render<MappingMenu>(p => p.Add(m => m.Set, "Moves").Add(m => m.OnList, true).Add(m => m.Ids, Array.Empty<Guid>()));
        await menu.WaitForElement("[data-testid='mapping-menu'] button").ClickAsync(new());
        Popovers.WaitForElement("[data-testid='mapping-transfer']").ClassList.ShouldContain("mud-disabled");

        Guid[] chosen = [Guid.NewGuid(), Guid.NewGuid()];
        // the open menu follows the selection
        menu.Render(p => p.Add(m => m.Set, "Moves").Add(m => m.OnList, true).Add(m => m.Ids, chosen));
        Popovers.WaitForAssertion(() => Popovers.Find("[data-testid='mapping-transfer']").ClassList.ShouldNotContain("mud-disabled"));
        _ = Popovers.Find("[data-testid='mapping-transfer']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Markup.ShouldContain("The 2 selected records become new records of Leads."));
    }
}
