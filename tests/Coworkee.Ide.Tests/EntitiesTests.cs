using Bunit;
using Coworkee.Cli.Spec;
using Coworkee.Ide.Components;
using Coworkee.Ide.Pages;
using MudBlazor;

namespace Coworkee.Ide.Tests;

public sealed class EntitiesTests : IdeTest
{
    public EntitiesTests()
    {
        Backend.EntityList.AddRange([new KnownEntity("Orders", "Order", "Orders", "Number"), new KnownEntity("Crm", "Customer", "Customers", "Name")]);
    }

    [Fact]
    public void The_designer_adds_an_entity_to_the_module_from_the_query()
    {
        NavigateTo("/entities/new?module=Orders");
        var page = RenderPage<EntityNew>();

        page.Find("[data-testid=entity-name]").Input("Invoice");
        ModulesTests.Type(page, 0, "Number");
        page.FindComponents<MudNumericField<int?>>()[0].InvokeAsync(() => page.FindComponents<MudNumericField<int?>>()[0].Instance.ValueChanged.InvokeAsync(30));
        page.Find("form").Submit();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["entity add Orders Invoice --property Number:string:required:30"]));
        page.WaitForAssertion(() => page.Find("[data-testid=entity-added]"));
    }

    [Fact]
    public void An_existing_entity_name_is_refused()
    {
        NavigateTo("/entities/new?module=Orders");
        var page = RenderPage<EntityNew>();

        page.Find("[data-testid=entity-name]").Input("customer");

        page.Markup.ShouldContain("The app has an entity of that name.");
        page.Find("[data-testid=entity-add]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void Editing_runs_add_change_and_remove_after_the_dry_run()
    {
        Backend.PropertyMap["Orders.Order"] = [new() { Name = "Number", Required = true, MaxLength = 30 }, new() { Name = "Total", Type = PropertyType.Decimal }];
        Launcher.Answer(0, "would change src/Shop.Orders/Domain/Order.cs: property");
        NavigateTo("/entities/edit?module=Orders&entity=Order");
        var page = RenderPage<EntityEdit>();

        ModulesTests.Pick(page, 1, PropertyType.Money);
        page.FindAll("[data-testid=property-remove]")[0].Click();
        page.Find("[data-testid=property-add]").Click();
        ModulesTests.Type(page, 1, "Note");
        ModulesTests.Pick(page, 1, PropertyType.Text);
        page.Find("[data-testid=entity-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=confirm-ok]"));
        Launcher.Texts.ShouldBe(
        [
            "entity property change Orders Order Total:money --dry-run",
            "entity property remove Orders Order Number --dry-run",
            "entity property add Orders Order Note:text --dry-run",
        ]);
        page.Find("[data-testid=plan]").TextContent.ShouldContain("> coworkee entity property remove Orders Order Number");
        page.Find("[data-testid=confirm-ok]").Click();

        page.WaitForAssertion(() => Launcher.Texts.Skip(3).ShouldBe(
        [
            "entity property change Orders Order Total:money",
            "entity property remove Orders Order Number",
            "entity property add Orders Order Note:text",
        ]));
        page.WaitForAssertion(() => page.Find("[data-testid=entity-saved] a").GetAttribute("href").ShouldBe("migrations?name=ChangeOrder"));
    }

    [Fact]
    public void Editing_stops_at_the_first_failure()
    {
        Backend.PropertyMap["Orders.Order"] = [new() { Name = "Number" }, new() { Name = "Total" }];
        Launcher.Handler = (command, _, _) => Task.FromResult(command.Contains("--dry-run") || command.Contains("Number") ? 0 : 1);
        NavigateTo("/entities/edit?module=Orders&entity=Order");
        var page = RenderPage<EntityEdit>();
        page.FindAll("[data-testid=property-remove]")[1].Click();
        page.FindAll("[data-testid=property-remove]")[0].Click();
        page.Find("[data-testid=property-add]").Click();
        ModulesTests.Type(page, 0, "Note");

        page.Find("[data-testid=entity-save]").Click();
        page.WaitForElement("[data-testid=confirm-ok]").Click();

        page.WaitForAssertion(() => Launcher.Texts.Skip(3).ShouldBe(["entity property remove Orders Order Number", "entity property remove Orders Order Total"]));
        page.FindAll("[data-testid=entity-saved]").ShouldBeEmpty();
    }

    [Fact]
    public void A_second_row_with_a_taken_name_is_an_error_not_a_crash()
    {
        Backend.PropertyMap["Orders.Order"] = [new() { Name = "Number" }];
        NavigateTo("/entities/edit?module=Orders&entity=Order");
        var page = RenderPage<EntityEdit>();
        page.Find("[data-testid=property-add]").Click();

        ModulesTests.Type(page, 1, "Number");

        page.Markup.ShouldContain("Another property has that name.");
        page.Find("[data-testid=entity-save]").HasAttribute("disabled").ShouldBeTrue();
        page.FindAll("[data-testid=property-grid]").ShouldNotBeEmpty();
    }

    [Fact]
    public void A_hand_written_entity_has_no_designer()
    {
        NavigateTo("/entities/edit?module=Crm&entity=Customer");

        var page = RenderPage<EntityEdit>();

        page.Find("[data-testid=not-generated]").TextContent.ShouldContain("not in the generated shape");
        page.FindAll("[data-testid=property-grid]").ShouldBeEmpty();
    }

    [Fact]
    public void Not_changed_lines_show_as_warnings()
    {
        Backend.PropertyMap["Orders.Order"] = [new() { Name = "Number" }];
        Launcher.Answer(0, "would change src/Shop.Orders/Domain/Order.cs: property", "not changed src/Shop.Orders/Features/Orders/OrderMapper.cs: hand-written mapping");
        NavigateTo("/entities/edit?module=Orders&entity=Order");
        var page = RenderPage<EntityEdit>();
        page.Find("[data-testid=property-add]").Click();
        ModulesTests.Type(page, 1, "Note");

        page.Find("[data-testid=entity-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=plan] .mud-warning-text").TextContent.ShouldStartWith("not changed src/Shop.Orders/Features/Orders/OrderMapper.cs"));
    }

    [Fact]
    public void Import_runs_the_dry_run_first()
    {
        Launcher.Answer(0, "Module Orders: 1 entities", "  Invoice: Number:string");
        var page = RenderPage<Entities>();

        page.FindAll("[data-testid=entity-module] button").First(b => b.TextContent.Contains("Import", StringComparison.Ordinal)).Click();
        page.WaitForElement("[data-testid=import-source]").Input("C:/data/invoices.csv");
        var from = page.FindComponents<MudSelect<string>>().First();
        from.InvokeAsync(() => from.Instance.ValueChanged.InvokeAsync("csv"));
        page.Find("[data-testid=import-ok]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=confirm-ok]"));
        Launcher.Texts.ShouldBe(["entity import C:/data/invoices.csv --from csv --module Crm --dry-run"]);
        page.Find("[data-testid=confirm-ok]").Click();
        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["entity import C:/data/invoices.csv --from csv --module Crm --dry-run", "entity import C:/data/invoices.csv --from csv --module Crm"]));
    }

    [Fact]
    public void Import_arguments_leave_out_what_is_empty()
    {
        EntityImport.Arguments("db", " Host=x ", null, "orders", "postgres", true).ShouldBe(["entity", "import", "Host=x", "--from", "db", "--tables", "orders", "--provider", "postgres", "--codegen"]);
        EntityImport.Arguments("openapi", "api.json", "Sales", "orders", "postgres", false).ShouldBe(["entity", "import", "api.json", "--from", "openapi", "--module", "Sales"]);
    }

    [Fact]
    public void Removing_an_entity_asks_first()
    {
        var page = RenderPage<Entities>();

        page.FindAll("[data-testid=entity-remove]")[1].Click();
        page.WaitForElement("[data-testid=confirm-ok]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["entity remove Orders Order --dry-run", "entity remove Orders Order"]));
        page.WaitForAssertion(() => page.Find("[data-testid=entities-done] a").GetAttribute("href").ShouldBe("migrations?name=RemoveOrder"));
    }
}
