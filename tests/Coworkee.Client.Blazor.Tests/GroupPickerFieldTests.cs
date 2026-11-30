using Bunit;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class GroupPickerFieldTests : ClientTestBase
{
    private static readonly GroupNodeDto Hamburg = new(Guid.CreateVersion7(), null, "00001", "Hamburg", null, 0, 0);
    private static readonly GroupNodeDto Berlin = new(Guid.CreateVersion7(), null, "00002", "Berlin", null, 0, 0);
    private static readonly GroupNodeDto Bremen = new(Guid.CreateVersion7(), null, "00003", "Bremen", null, 0, 0);
    private List<Guid> _value = [];
    private IRenderedComponent<MudPopoverProvider> _popovers = null!;

    private IRenderedComponent<GroupPickerField> Render(IReadOnlyList<GroupNodeDto>? nodes, IEnumerable<Guid>? preset = null, int? max = null)
    {
        _value = [.. preset ?? []];
        _popovers = Render<MudPopoverProvider>();
        return Render<GroupPickerField>(p => p
            .Add(c => c.Nodes, nodes)
            .Add(c => c.Max, max)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<IEnumerable<Guid>>(this, v => _value = [.. v])));
    }

    private void Open(IRenderedComponent<GroupPickerField> field, GroupNodeDto first)
    {
        field.Find("input.mud-input-root").Click();
        _popovers.WaitForElement($"[data-group-check='{first.Id}']");
    }

    private static IEnumerable<string> Chips(IRenderedComponent<GroupPickerField> field) => field.FindAll(".mud-chip").Select(c => c.TextContent.Trim());

    [Fact]
    public void The_field_shows_a_group_icon_not_the_calendar()
    {
        var field = Render([Hamburg]);

        UserPickerFieldTests.IconPaths(field.Find(".mud-input-adornment svg")).ShouldBe(UserPickerFieldTests.IconPaths(Icons.Material.Outlined.Groups));
    }

    [Fact]
    public void Chips_show_the_preset_groups()
    {
        var field = Render([Hamburg, Berlin], [Hamburg.Id, Berlin.Id]);

        Chips(field).ShouldBe(["Hamburg", "Berlin"]);
        field.Find("input.mud-input-root").GetAttribute("value").ShouldBe("2 groups");
    }

    [Fact]
    public void Checking_in_the_tree_updates_the_value_and_a_chip_close_removes_only_that_group()
    {
        var field = Render([Hamburg, Berlin]);
        Open(field, Hamburg);

        _popovers.Find($"[data-group-check='{Hamburg.Id}']").Change(true);
        _popovers.Find($"[data-group-check='{Berlin.Id}']").Change(true);

        _value.ShouldBe([Hamburg.Id, Berlin.Id]);
        field.WaitForAssertion(() => Chips(field).ShouldBe(["Hamburg", "Berlin"]));

        field.FindAll(".mud-chip").Single(c => c.TextContent.Contains("Hamburg")).QuerySelector(".mud-chip-close-button")!.Click();

        _value.ShouldBe([Berlin.Id]);
        field.WaitForAssertion(() => Chips(field).ShouldBe(["Berlin"]));
    }

    [Fact]
    public void More_groups_than_the_maximum_show_an_error()
    {
        var field = Render([Hamburg, Berlin, Bremen], [Hamburg.Id, Berlin.Id], max: 2);

        field.Instance.HasError.ShouldBeFalse();
        field.Find("[data-testid='group-picker-count']").TextContent.Trim().ShouldBe("2 of 2 groups");

        Open(field, Hamburg);
        _popovers.Find($"[data-group-check='{Bremen.Id}']").Change(true);

        field.WaitForAssertion(() => field.Instance.HasError.ShouldBeTrue());
        var count = field.Find("[data-testid='group-picker-count']");
        count.TextContent.ShouldContain("At most 2 groups.");
        count.TextContent.ShouldContain("3 of 2 groups");
    }

    [Fact]
    public async Task A_form_is_invalid_above_the_maximum()
    {
        _popovers = Render<MudPopoverProvider>();
        var form = Render<MudForm>(p => p.AddChildContent<GroupPickerField>(f => f.Add(c => c.Nodes, [Hamburg, Berlin]).Add(c => c.Max, 1).Add(c => c.Value, [Hamburg.Id])));
        var field = form.FindComponent<GroupPickerField>();

        await form.InvokeAsync(() => form.Instance.Validate());
        form.Instance.IsValid.ShouldBeTrue();

        field.Render(p => p.Add(c => c.Value, [Hamburg.Id, Berlin.Id]));
        await form.InvokeAsync(() => form.Instance.Validate());
        form.Instance.IsValid.ShouldBeFalse();
        form.Instance.Errors.ShouldContain("At most 1 groups.");
    }

    [Fact]
    public void The_lazy_tree_keeps_the_names_of_the_groups_checked_from_it()
    {
        Api.GetGroupChildrenAsync(null, Arg.Any<CancellationToken>()).Returns([Hamburg, Berlin]);
        var field = Render(null);
        Open(field, Hamburg);

        _popovers.Find($"[data-group-check='{Berlin.Id}']").Change(true);

        _value.ShouldBe([Berlin.Id]);
        field.WaitForAssertion(() => Chips(field).ShouldBe(["Berlin"]));
        field.Find("input.mud-input-root").GetAttribute("value").ShouldBe("Berlin");
    }
}
