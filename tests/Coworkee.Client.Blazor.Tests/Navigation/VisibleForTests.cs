using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Contracts;
using Coworkee.Contracts.Identity;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class VisibleForTests : ClientTestBase
{
    private static readonly Guid Parent = Guid.CreateVersion7();
    private static readonly Guid Child = Guid.CreateVersion7();
    private static readonly Guid Unrelated = Guid.CreateVersion7();
    private static readonly Guid Gone = Guid.CreateVersion7();

    public VisibleForTests()
    {
        // member of Child, so the lineage holds Child and its ancestor Parent
        Api.GetMyGroupLineageAsync(Arg.Any<CancellationToken>()).Returns(_ => new[] { Child, Parent });
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs(["A"]);
    }

    private Task<bool> PassesAsync(VisibleFor? rule) =>
        VisibleFor.PassesAsync(rule, Services.GetRequiredService<PermissionStore>(), Services.GetRequiredService<GroupLineage>());

    [Fact]
    public void Old_header_json_without_groups_parses()
    {
        var parsed = HeaderItems.Parse("""[{"id":"about","placement":"Bar","permissions":["A"]}]""");
        parsed[0].Groups.ShouldBeNull();
        parsed[0].Rule.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void Groups_round_trip_in_json()
    {
        var json = HeaderItems.Serialize([new HeaderItemSetting("about", HeaderPlacement.Bar, Groups: [Parent]), new HeaderItemSetting("rtl", HeaderPlacement.Bar)]);
        json.ShouldBe($$"""[{"id":"about","placement":"Bar","groups":["{{Parent}}"]},{"id":"rtl","placement":"Bar"}]""");
        HeaderItems.Parse(json)[0].Groups.ShouldBe([Parent]);
        JsonDocument.Parse(json).RootElement[1].TryGetProperty("groups", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task PassesAsync_needs_a_group_of_the_lineage()
    {
        (await PassesAsync(new VisibleFor(Groups: [Parent]))).ShouldBeTrue();
        (await PassesAsync(new VisibleFor(Groups: [Unrelated]))).ShouldBeFalse();
        (await PassesAsync(null)).ShouldBeTrue();
        (await PassesAsync(new VisibleFor())).ShouldBeTrue();
    }

    [Fact]
    public async Task PassesAsync_needs_permissions_and_groups_when_both_are_set()
    {
        (await PassesAsync(new VisibleFor(["A"], Groups: [Parent]))).ShouldBeTrue();
        (await PassesAsync(new VisibleFor(["B"], Groups: [Parent]))).ShouldBeFalse();
        (await PassesAsync(new VisibleFor(["A"], Groups: [Unrelated]))).ShouldBeFalse();
    }

    [Fact]
    public async Task Unknown_groups_only_hide_the_item()
    {
        (await PassesAsync(new VisibleFor(Groups: [Gone]))).ShouldBeFalse();
        (await PassesAsync(new VisibleFor(Groups: [Gone, Child]))).ShouldBeTrue();
    }

    [Fact]
    public async Task Dropping_unknown_groups_touches_only_the_edited_rules()
    {
        Api.GetGroupsAsync(Arg.Any<PageRequest>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<GroupDto>([new GroupDto(Child, "Child", null, [], [])], 1, 1, 200));
        var rules = new Dictionary<string, VisibleFor>
        {
            ["edited"] = new(Groups: [Child, Gone]),
            ["emptied"] = new(Groups: [Gone]),
            ["untouched"] = new(Groups: [Unrelated]),
        };

        await VisibleFor.DropUnknownGroupsAsync(Api, rules, new HashSet<string> { "edited", "emptied" });

        rules["edited"].Groups.ShouldBe([Child]);
        rules.ShouldNotContainKey("emptied");
        rules["untouched"].Groups.ShouldBe([Unrelated]);
    }

    [Fact]
    public void The_summary_names_the_groups()
    {
        var names = new Dictionary<Guid, string> { [Parent] = "Alpha", [Child] = "Beta", [Unrelated] = "Gamma", [Gone] = "Delta" };

        Render<VisibleForSummary>(p => p.Add(s => s.Rule, new VisibleFor(Groups: [Parent, Child, Unrelated, Gone, Guid.CreateVersion7()])).Add(s => s.GroupNames, names))
            .Find("[data-testid='nav-access-groups']").TextContent.ShouldContain("Visible for groups: Alpha, Beta, Gamma +2");
        Render<VisibleForSummary>(p => p.Add(s => s.Rule, new VisibleFor(Groups: [Parent])).Add(s => s.GroupNames, names))
            .Find("[data-testid='nav-access-groups']").TextContent.ShouldContain("Visible for groups: Alpha");
        // names unknown: the count, singular for one
        Render<VisibleForSummary>(p => p.Add(s => s.Rule, new VisibleFor(Groups: [Guid.CreateVersion7()])))
            .Find("[data-testid='nav-access-groups']").TextContent.ShouldContain("Visible for: 1 group");
        Render<VisibleForSummary>(p => p.Add(s => s.Rule, new VisibleFor(Groups: [Guid.CreateVersion7(), Guid.CreateVersion7()])))
            .Find("[data-testid='nav-access-groups']").TextContent.ShouldContain("Visible for: 2 groups");
    }

    [Fact]
    public void The_lazy_group_picker_shows_known_names_of_preset_groups()
    {
        var picker = Render<GroupPickerField>(p => p.Add(f => f.Value, [Parent]).Add(f => f.KnownNames, new Dictionary<Guid, string> { [Parent] = "Alpha" }));

        picker.FindAll(".mud-chip").ShouldHaveSingleItem().TextContent.ShouldContain("Alpha");
        picker.Find("input").GetAttribute("value").ShouldBe("Alpha");
    }
}
