using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ValueListsPage = Coworkee.Client.Blazor.DynamicEntities.Pages.Admin.ValueLists;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

/// <summary>The value lists, their values and the constants of the installation.</summary>
public sealed class ValueListsPageTests : AdminTestBase
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    private static JsonElement Periods(params DynamicPeriodValue[] periods) => JsonSerializer.SerializeToElement(periods, CoworkeeJson.Web);

    private static DynamicListValueDto Value(string label, decimal rate, DateOnly? validTo = null) => new(
        Guid.NewGuid(), label, new Dictionary<string, string> { ["en"] = label }, [], null, validTo, 0,
        new Dictionary<string, JsonElement> { ["Rate"] = Periods(new(null, Today.AddDays(-1), JsonSerializer.SerializeToElement(rate - 1)), new(Today, null, JsonSerializer.SerializeToElement(rate))) }, 1);

    private static Task ConstantsAsync(IRenderedComponent<ValueListsPage> page) => page.InvokeAsync(() => page.FindComponent<MudTabs>().Instance.ActivatePanelAsync(1));

    [Fact]
    public void The_first_list_shows_with_its_values_and_the_attribute_valid_today()
    {
        Values["Countries"] = [Value("Germany", 0.19m), Value("Austria", 0.2m, new DateOnly(2030, 1, 1))];

        var page = Render<ValueListsPage>();

        page.WaitForAssertion(() => page.FindAll("[data-value]").Select(v => v.GetAttribute("data-value")).ShouldBe(["Germany", "Austria"], ignoreOrder: true));
        page.Find("[data-list='Countries']").TextContent.ShouldContain("Countries");
        page.Find("[data-testid='list-values-table']").TextContent.ShouldContain(0.19m.ToString(System.Globalization.CultureInfo.CurrentCulture));
        page.Find("[data-testid='list-values-table']").TextContent.ShouldContain("Always");
        // the list is used by a schema: it cannot be deleted
        page.Markup.ShouldContain("Move");
    }

    [Fact]
    public void The_short_column_headers_stay_on_one_line()
    {
        var page = Render<ValueListsPage>();

        // "Used by" broke into two lines in the narrow list column at 1440 px
        page.WaitForAssertion(() => page.FindAll("[data-testid='value-lists-head']").Select(h => h.TextContent.Trim()).ShouldBe(["Values", "Used by"]));
        page.FindAll("[data-testid='value-lists-head']").ShouldAllBe(h => h.GetAttribute("style") == "white-space:nowrap");
    }

    [Fact]
    public async Task Without_lists_and_constants_the_page_says_so()
    {
        Lists.Clear();

        var page = Render<ValueListsPage>();

        page.WaitForAssertion(() => page.Find("[data-testid='value-lists-empty']"));
        await ConstantsAsync(page);
        page.Find("[data-testid='constants-empty']");
        // the header offers what the tab is about
        page.Find("[data-testid='constants-add']");
    }

    [Fact]
    public async Task A_change_of_another_administrator_shows_at_once()
    {
        var page = Render<ValueListsPage>();
        page.WaitForAssertion(() => page.FindAll("[data-list]").Count.ShouldBe(1));

        Lists.Add(Lists[0] with { Id = Guid.NewGuid(), Key = "Units", Titles = new Dictionary<string, string> { ["en"] = "Units" }, UsedBy = [] });
        Constants.Add(new(Guid.NewGuid(), "Rate", "VAT", [new(null, null, JsonSerializer.SerializeToElement(0.19m))], 1));
        Realtime.Push(DynamicEntitiesTopics.Schemas);

        page.WaitForAssertion(() => page.FindAll("[data-list]").Count.ShouldBe(2));
        await ConstantsAsync(page);
        page.Find("[data-constant='Rate']").TextContent.ShouldContain("const(\"Rate\")");
    }

    [Fact]
    public async Task A_new_list_is_saved_with_its_attributes_and_a_refusal_stays_in_the_dialog()
    {
        ValueListRequest? sent = null;
        Api.CreateValueListAsync(default!, default).ThrowsAsyncForAnyArgs(new ApiException(400, "dynamic.name_taken", null, "The key 'Units' is taken already."));
        var shown = await OpenAsync(() => ValueListDialog.ShowAsync(DialogService, L, null), "value-list-dialog");
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Key").Instance.ValueChanged.InvokeAsync("Units"));
        await Dialogs.Find("[data-testid='value-list-add-attribute']").ClickAsync(new());
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Name").Instance.ValueChanged.InvokeAsync("Factor"));

        await Dialogs.Find("[data-testid='value-list-save']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='value-list-problem']").TextContent.ShouldContain("taken already"));
        shown.IsCompleted.ShouldBeFalse();
        Api.CreateValueListAsync(default!, default).ReturnsForAnyArgs(call =>
        {
            sent = call.Arg<ValueListRequest>();
            return Lists[0] with { Key = sent.Key };
        });
        await Dialogs.Find("[data-testid='value-list-save']").ClickAsync(new());

        (await Done(shown)).ShouldNotBeNull();
        (sent!.Key, sent.Attributes.ShouldHaveSingleItem().Name, sent.Attributes[0].Type).ShouldBe(("Units", "Factor", DynamicAttributeType.Text));
    }

    [Fact]
    public async Task A_value_has_its_attribute_per_period()
    {
        ListValueRequest? sent = null;
        Api.CreateListValueAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            sent = call.ArgAt<ListValueRequest>(1);
            return Value(sent.Label, 0.19m);
        });
        var shown = await OpenAsync(() => ListValueDialog.ShowAsync(DialogService, L, Lists[0], null, 3), "list-value-dialog");
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Label").Instance.ValueChanged.InvokeAsync("France"));
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Aliases").Instance.ValueChanged.InvokeAsync("FR, Frankreich"));
        await Dialogs.Find("[data-testid='period-add']").ClickAsync(new());
        await Dialogs.InvokeAsync(() => Dialogs.FindComponent<AttributeInput>().FindComponent<MudNumericField<decimal?>>().Instance.ValueChanged.InvokeAsync(0.2m));

        await Dialogs.Find("[data-testid='list-value-save']").ClickAsync(new());

        (await Done(shown)).ShouldNotBeNull();
        (sent!.Label, sent.Order).ShouldBe(("France", 3));
        sent.Aliases.ShouldBe(["FR", "Frankreich"]);
        var period = ListValueDialog.ReadPeriods(sent.Attributes!["Rate"]).ShouldHaveSingleItem();
        (period.From, period.To, period.Value.GetDecimal()).ShouldBe((null, null, 0.2m));
    }

    [Fact]
    public async Task A_period_shows_its_whole_dates()
    {
        await OpenAsync(() => ListValueDialog.ShowAsync(DialogService, L, Lists[0], null, 3), "list-value-dialog");
        await Dialogs.Find("[data-testid='period-add']").ClickAsync(new());

        // a capped width cut "12/31/2026" to "12/31/202" beside the clear and calendar buttons; a width on the picker itself left its flex item wide
        var editor = Dialogs.FindComponent<PeriodValuesEditor>();
        editor.FindComponents<MudDatePicker>().Count.ShouldBe(2);
        var boxes = editor.FindAll("[data-testid='period-date']");
        boxes.Count.ShouldBe(2);
        boxes.ShouldAllBe(b => b.GetAttribute("style") == "width:210px;flex:none" && b.QuerySelector(".mud-picker") != null);
        editor.FindComponents<MudDatePicker>().ShouldAllBe(p => p.Instance.Style == null);
    }

    [Fact]
    public async Task A_constant_reads_a_number_a_flag_or_a_text()
    {
        AttributeInput.Read("0.19", null).GetDecimal().ShouldBe(0.19m);
        AttributeInput.Read("true", null).GetBoolean().ShouldBeTrue();
        AttributeInput.Read("EUR", null).GetString().ShouldBe("EUR");
        AttributeInput.Read(" ", null).ValueKind.ShouldBe(JsonValueKind.Null);
        AttributeInput.Read("0.19", DynamicAttributeType.Text).GetString().ShouldBe("0.19");

        ConstantRequest? sent = null;
        Api.CreateConstantAsync(default!, default).ReturnsForAnyArgs(call =>
        {
            sent = call.Arg<ConstantRequest>();
            return new DynamicConstantDto(Guid.NewGuid(), sent.Name, sent.Description, sent.Values, 1);
        });
        var shown = await OpenAsync(() => ConstantDialog.ShowAsync(DialogService, L, null), "constant-dialog");
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Name").Instance.ValueChanged.InvokeAsync("Rate"));
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Value").Instance.ValueChanged.InvokeAsync("0.16"));

        await Dialogs.Find("[data-testid='constant-save']").ClickAsync(new());

        (await Done(shown)).ShouldNotBeNull();
        (sent!.Name, sent.Values.ShouldHaveSingleItem().Value.GetDecimal()).ShouldBe(("Rate", 0.16m));
    }
}
