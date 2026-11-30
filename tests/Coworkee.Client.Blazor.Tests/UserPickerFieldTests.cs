using Bunit;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Users;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Data.Admin;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The user picker field: the user selection without "everyone matching" in a popup, the chosen users in the field.</summary>
public sealed class UserPickerFieldTests : ClientTestBase
{
    private static readonly Guid AdaId = Guid.CreateVersion7();
    private static readonly Guid BobId = Guid.CreateVersion7();
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    public UserPickerFieldTests()
    {
        JSInterop.Setup<MudBlazor.Extensions.Core.CssVariable[]>("MudExCssHelper.getCssVariables", _ => true).SetResult([]);
        Services.AddSingleton<IODataClient>(new FakeODataClient().With("Users",
            new UserRow(AdaId, "ada@acme.test", "Ada", "Lovelace", true, null, DateTimeOffset.UtcNow),
            new UserRow(BobId, "bob@acme.test", "Bob", "Builder", true, null, DateTimeOffset.UtcNow)));
        Api.GetUserNamesAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<IReadOnlyList<Guid>>().ToDictionary(id => id, id => id == AdaId ? "Ada Lovelace" : "Bob Builder"));
        _popovers = Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
    }

    [Fact]
    public void A_single_field_takes_the_last_checked_user_and_shows_the_name()
    {
        Guid? value = null;
        var field = Render<UserPickerField>(p => p.Add(f => f.Value, value).Add(f => f.ValueChanged, EventCallback.Factory.Create<Guid?>(this, v => value = v)));

        Open(field);
        Check("ada@acme.test");
        field.WaitForAssertion(() => value.ShouldBe(AdaId));
        // a single choice closes the popup
        _popovers.WaitForAssertion(() => _popovers.FindAll("[data-testid='choose-ada@acme.test']").ShouldBeEmpty());
        Open(field);
        Check("bob@acme.test");

        field.WaitForAssertion(() => value.ShouldBe(BobId));
        field.Render(p => p.Add(f => f.Value, value));
        field.WaitForAssertion(() => Text(field).ShouldBe("Bob Builder"));
        field.FindAll(".mud-chip").ShouldBeEmpty();
    }

    [Fact]
    public void A_multiple_field_shows_chips_adds_from_the_popup_and_a_chip_close_removes_that_user()
    {
        IReadOnlyList<Guid> values = [AdaId];
        var field = Render<UserPickerField>(p => p.Add(f => f.Multiple, true).Add(f => f.Values, values)
            .Add(f => f.ValuesChanged, EventCallback.Factory.Create<IReadOnlyList<Guid>>(this, v => values = v)));

        field.WaitForAssertion(() => Chips(field).ShouldBe(["Ada Lovelace"]));
        Text(field).ShouldBe("Ada Lovelace");
        Open(field);
        Check("bob@acme.test");

        field.WaitForAssertion(() => values.ShouldBe([AdaId, BobId]));
        field.Render(p => p.Add(f => f.Values, values));
        field.WaitForAssertion(() => Chips(field).ShouldBe(["Ada Lovelace", "Bob Builder"]));
        Text(field).ShouldBe("2 users");

        field.FindAll(".mud-chip").Single(c => c.TextContent.Contains("Ada")).QuerySelector(".mud-chip-close-button")!.Click();

        values.ShouldBe([BobId]);
    }

    [Fact]
    public void A_required_field_without_a_user_has_an_error_for_the_form()
    {
        var field = Render<UserPickerField>(p => p.Add(f => f.Required, true));

        field.Instance.HasError.ShouldBeTrue();
        field.Render(p => p.Add(f => f.Value, AdaId));
        field.Instance.HasError.ShouldBeFalse();
    }

    [Fact]
    public void A_required_field_marks_its_label_and_shows_no_bare_star_without_one()
    {
        Render<UserPickerField>(p => p.Add(f => f.Required, true)).FindComponent<MudBlazor.Extensions.Components.MudExPicker>().Instance.Label.ShouldBeNull();
        Render<UserPickerField>(p => p.Add(f => f.Required, true).Add(f => f.Label, "Owner")).FindComponent<MudBlazor.Extensions.Components.MudExPicker>().Instance.Label.ShouldBe("Owner *");
    }

    [Fact]
    public async Task A_form_is_invalid_while_a_required_field_is_empty_or_holds_more_than_the_maximum()
    {
        var form = Render<MudForm>(p => p.AddChildContent<UserPickerField>(f => f.Add(c => c.Required, true).Add(c => c.Multiple, true).Add(c => c.Max, 1)));
        var field = form.FindComponent<UserPickerField>();

        await form.InvokeAsync(() => form.Instance.Validate());
        form.Instance.IsValid.ShouldBeFalse();
        form.Instance.Errors.ShouldContain("Choose a user.");

        field.Render(p => p.Add(c => c.Values, [AdaId]));
        await form.InvokeAsync(() => form.Instance.Validate());
        form.Instance.IsValid.ShouldBeTrue();

        field.Render(p => p.Add(c => c.Values, [AdaId, BobId]));
        await form.InvokeAsync(() => form.Instance.Validate());
        form.Instance.IsValid.ShouldBeFalse();
        form.Instance.Errors.ShouldContain("Choose at most 1.");
    }

    [Fact]
    public async Task An_edit_dialog_renders_it_with_RenderWith()
    {
        var provider = Render<MudDialogProvider>();
        var shown = provider.InvokeAsync(() => Services.GetRequiredService<IDialogService>().ShowEditAsync("Edit", new OwnerForm { Owner = AdaId }, meta =>
            meta.Property(f => f.Owner).WithLabel("Owner").RenderWith<UserPickerField, Guid?>(f => f.Value)));

        await Task.WhenAny(shown, Task.Delay(3000));
        shown.Exception?.ToString().ShouldBeNull();
        provider.WaitForAssertion(() => provider.Find("[data-testid='user-picker'] input.mud-input-root").GetAttribute("value").ShouldBe("Ada Lovelace"));
    }

    [Fact]
    public void The_field_shows_a_person_icon_not_the_calendar()
    {
        var field = Render<UserPickerField>();

        IconPaths(field.Find(".mud-input-adornment svg")).ShouldBe(IconPaths(Icons.Material.Outlined.Person));
    }

    internal static string[] IconPaths(AngleSharp.Dom.IElement svg) => [.. svg.QuerySelectorAll("path").Select(p => p.GetAttribute("d")!)];

    internal static string[] IconPaths(string icon) => [.. System.Text.RegularExpressions.Regex.Matches(icon, "<path[^>]* d=\"([^\"]+)\"").Select(m => m.Groups[1].Value)];

    private void Open(IRenderedComponent<UserPickerField> field)
    {
        field.Find("input.mud-input-root").Click();
        _popovers.WaitForElement("[data-testid='choose-ada@acme.test']");
        _popovers.FindAll("[data-testid='selection-all']").ShouldBeEmpty();
    }

    private void Check(string email) => _popovers.Find($"input[data-testid='choose-{email}'], [data-testid='choose-{email}'] input").Change(true);

    private static string? Text(IRenderedComponent<UserPickerField> field) => field.Find("input.mud-input-root").GetAttribute("value");

    private static IEnumerable<string> Chips(IRenderedComponent<UserPickerField> field) => field.FindAll(".mud-chip").Select(c => c.TextContent.Trim());

    private sealed class OwnerForm
    {
        public Guid? Owner { get; set; }
    }
}
