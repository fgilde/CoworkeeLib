using System.Text.Json;
using Coworkee.Client.Blazor.Components.Groups;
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
}
