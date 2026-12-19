using Bunit;
using Coworkee.Client.Blazor.Components.Fields;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Tests;

public sealed class FieldInputTests : ClientTestBase
{
    [Theory]
    [InlineData(FieldInputKind.Number, typeof(MudNumericField<decimal?>))]
    [InlineData(FieldInputKind.Integer, typeof(MudNumericField<long?>))]
    [InlineData(FieldInputKind.Date, typeof(MudDatePicker))]
    [InlineData(FieldInputKind.DateTime, typeof(MudTextField<DateTime?>))]
    [InlineData(FieldInputKind.Boolean, typeof(MudSwitch<bool>))]
    [InlineData(FieldInputKind.Choice, typeof(MudSelect<string>))]
    [InlineData(FieldInputKind.Text, typeof(MudTextField<string>))]
    [InlineData(FieldInputKind.MultilineText, typeof(MudTextField<string>))]
    [InlineData(FieldInputKind.Email, typeof(MudTextField<string>))]
    public void Each_kind_renders_its_input(FieldInputKind kind, Type input)
    {
        Render<MudPopoverProvider>();

        var field = Render<FieldInput>(p => p.Add(f => f.Kind, kind).Add(f => f.Label, "Volume").Add(f => f.Error, "Too much"));

        field.FindComponents<IComponent>().ShouldContain(c => c.Instance.GetType() == input);
        field.Markup.ShouldContain("Volume");
        // the problem shows under the input
        field.Markup.ShouldContain("Too much");
    }

    [Fact]
    public async Task A_value_comes_back_in_the_type_of_its_kind_and_an_emptied_text_as_null()
    {
        object? got = "unset";
        Render<MudPopoverProvider>();
        IRenderedComponent<FieldInput> Field(FieldInputKind kind, object? value) =>
            Render<FieldInput>(p => p.Add(f => f.Kind, kind).Add(f => f.Value, value).Add(f => f.ValueChanged, v => got = v));

        var number = Field(FieldInputKind.Number, 7.5m).FindComponent<MudNumericField<decimal?>>();
        number.Instance.Value.ShouldBe(7.5m);
        // found in the browser: a number of a column with eight decimals showed as 12.50000000
        Field(FieldInputKind.Number, 12.50000000m).FindComponent<MudNumericField<decimal?>>().Instance.Value!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture).ShouldBe("12.5");
        await number.InvokeAsync(() => number.Instance.ValueChanged.InvokeAsync(8m));
        got.ShouldBe(8m);

        var whole = Field(FieldInputKind.Integer, 3L).FindComponent<MudNumericField<long?>>();
        await whole.InvokeAsync(() => whole.Instance.ValueChanged.InvokeAsync(4));
        got.ShouldBe(4L);

        var day = Field(FieldInputKind.Date, new DateOnly(2026, 12, 18)).FindComponent<MudDatePicker>();
        day.Instance.Date.ShouldBe(new DateTime(2026, 12, 18));
        await day.InvokeAsync(() => day.Instance.DateChanged.InvokeAsync(new DateTime(2026, 12, 19)));
        got.ShouldBe(new DateOnly(2026, 12, 19));

        var flag = Field(FieldInputKind.Boolean, true).FindComponent<MudSwitch<bool>>();
        flag.Instance.Value.ShouldBeTrue();
        await flag.InvokeAsync(() => flag.Instance.ValueChanged.InvokeAsync(false));
        got.ShouldBe(false);

        var text = Field(FieldInputKind.Text, "M-1").FindComponent<MudTextField<string>>();
        await text.InvokeAsync(() => text.Instance.ValueChanged.InvokeAsync(string.Empty));
        got.ShouldBeNull();
    }

    [Fact]
    public void A_choice_has_its_value_and_read_only_disables_the_input()
    {
        Render<MudPopoverProvider>();

        var field = Render<FieldInput>(p => p.Add(f => f.Kind, FieldInputKind.Choice).Add(f => f.Value, "sea").Add(f => f.ReadOnly, true)
            .Add(f => f.Choices, [("sea", "By sea"), ("air", "By air")]));

        var select = field.FindComponent<MudSelect<string>>();
        (select.Instance.Value, select.Instance.Disabled).ShouldBe(("sea", true));
    }
}
