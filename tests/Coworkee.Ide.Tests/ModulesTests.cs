using AngleSharp.Dom;
using Bunit;
using Coworkee.Cli.Spec;
using Coworkee.Ide.Components;
using Coworkee.Ide.Pages;
using MudBlazor;

namespace Coworkee.Ide.Tests;

public sealed class ModulesTests : IdeTest
{
    [Fact]
    public void New_module_runs_module_add_with_the_grid_as_properties()
    {
        var page = RenderPage<ModuleNew>();

        page.Find("[data-testid=module-name]").Input("Sales");
        page.Markup.ShouldContain("Default: Sale");
        var grid = page.FindComponent<PropertyGrid>();
        Type(page, 0, "Number");
        Pick(page, 0, PropertyType.String);
        page.FindAll("[data-testid=property-required]")[0].Change(true);
        page.FindComponents<MudNumericField<int?>>()[0].InvokeAsync(() => page.FindComponents<MudNumericField<int?>>()[0].Instance.ValueChanged.InvokeAsync(20));
        page.FindAll("[data-testid=property-unique]")[0].Change(true);
        page.Find("[data-testid=property-add]").Click();
        Type(page, 1, "Total");
        Pick(page, 1, PropertyType.Money);
        grid.Instance.Properties.Count.ShouldBe(2);

        page.Find("form").Submit();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["module add Sales --entity Sale --property Number:string:required:20:unique --property Total:money"]));
        page.WaitForAssertion(() => page.Find("[data-testid=module-added]"));
    }

    [Theory]
    [InlineData("class", "That is a C# keyword.")]
    [InlineData("1a", "Letters, digits and _ only, not starting with a digit.")]
    [InlineData("Id", "Every entity has Id and TenantId already.")]
    [InlineData("name", "Another property has that name.")]
    public void The_grid_refuses_bad_names(string name, string error)
    {
        var page = RenderPage<ModuleNew>();
        page.Find("[data-testid=module-name]").Input("Sales");
        page.Find("[data-testid=property-add]").Click();

        Type(page, 1, name);

        page.Markup.ShouldContain(error);
        page.Find("[data-testid=module-add]").HasAttribute("disabled").ShouldBeTrue();
        Type(page, 1, "Price");
        page.Find("[data-testid=module-add]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void References_need_a_target_and_new_enums_their_values()
    {
        List<PropertySpec> properties = [new() { Name = "Customer", Type = PropertyType.Reference }, new() { Name = "Status", Type = PropertyType.Enum, Enum = "OrderStatus" }];
        var errors = PropertyGrid.Errors(properties, [], new Dictionary<string, string>());
        errors.Values.ShouldBe(["Choose the referenced entity.", "Give the values of the new enum."]);

        properties[0].Reference = "Crm.Customer";
        PropertyGrid.Errors(properties, ["OrderStatus"], new Dictionary<string, string>()).ShouldBeEmpty();
        PropertyGrid.EnumArguments(properties, [], new Dictionary<string, string> { ["OrderStatus"] = "Open, Paid" }).ShouldBe(["--enum", "OrderStatus=Open,Paid"]);
        PropertyGrid.EnumArguments(properties, ["OrderStatus"], new Dictionary<string, string>()).ShouldBeEmpty();
    }

    [Fact]
    public void The_entity_name_follows_the_cli_rule()
    {
        ModuleNew.DefaultEntity("Orders").ShouldBe("Order");
        ModuleNew.DefaultEntity("Crm").ShouldBe("CrmItem");
        ModuleNew.DefaultEntity("").ShouldBe("");
    }

    [Fact]
    public void Remove_shows_the_plan_and_runs_after_confirming()
    {
        Backend.EntityList.Add(new KnownEntity("Sales", "Order", "Orders", "Number"));
        Backend.EntityList.Add(new KnownEntity("Crm", "Contact", "Contacts", "Name"));
        Directory.CreateDirectory(Path.Combine(App.Path, "src", "Shop.Sales"));
        File.WriteAllText(Path.Combine(App.Path, "src", "Shop.Sales", "ShopSalesModule.cs"), "");
        Launcher.Answer(0, "would delete src/Shop.Sales/Shop.Sales.csproj", "not changed src/Shop.Web/Reports.cs: uses Sales");
        var page = RenderPage<Modules>();
        page.FindAll("[data-testid=module-row]").Select(r => r.TextContent.Contains("generated", StringComparison.Ordinal)).ShouldBe([false, true]);

        page.FindAll("[data-testid=module-remove]")[1].Click();
        page.WaitForAssertion(() => page.Find("[data-testid=plan]").TextContent.ShouldContain("would delete src/Shop.Sales/Shop.Sales.csproj"));
        page.Find("[data-testid=plan] .mud-warning-text").TextContent.ShouldContain("not changed");
        page.Find("[data-testid=confirm-ok]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["module remove Sales --dry-run", "module remove Sales"]));
        page.WaitForAssertion(() => page.Find("[data-testid=module-removed] a").GetAttribute("href").ShouldBe("migrations?name=RemoveSales"));
    }

    [Fact]
    public void Cancelling_the_remove_runs_nothing_more()
    {
        Backend.EntityList.Add(new KnownEntity("Sales", "Order", "Orders", "Number"));
        var page = RenderPage<Modules>();

        page.Find("[data-testid=module-remove]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=confirm-cancel]"));
        page.Find("[data-testid=confirm-cancel]").Click();

        page.WaitForAssertion(() => page.FindAll("[data-testid=confirm-cancel]").ShouldBeEmpty());
        Launcher.Texts.ShouldBe(["module remove Sales --dry-run"]);
    }

    internal static void Type(IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> page, int row, string name) =>
        page.FindAll("[data-testid=property-name]")[row].Input(name);

    internal static void Pick(IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> page, int row, PropertyType type)
    {
        var select = page.FindComponents<MudSelect<PropertyType>>()[row];
        select.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(type));
    }
}
