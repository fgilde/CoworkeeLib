using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SchemasPage = Coworkee.Client.Blazor.DynamicEntities.Pages.Admin.Schemas;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

public sealed class SchemasPageTests : AdminTestBase
{
    private static string[] Rows(IRenderedComponent<SchemasPage> page) => [.. page.FindAll("[data-schema]").Select(r => r.GetAttribute("data-schema")!)];

    [Fact]
    public void The_list_shows_the_schemas_with_their_state_and_a_link_to_the_editor()
    {
        Listed.Add(Schema("Old", archived: DateTimeOffset.UtcNow));

        var page = Render<SchemasPage>();

        // archived ones last
        page.WaitForAssertion(() => Rows(page).ShouldBe(["Customer", "Move", "Old"]));
        page.Find("[data-schema='Move'] [data-testid='schema-open']").GetAttribute("href").ShouldBe("/admin/schemas/Move");
        page.FindAll("[data-schema='Move'] [data-testid='schema-draft']").ShouldBeEmpty();
        page.Find("[data-schema='Customer'] [data-testid='schema-draft']");
        page.Find("[data-schema='Old'] [data-testid='schema-archived']");
        page.Markup.ShouldContain("Not published");
    }

    [Fact]
    public void Without_a_schema_the_page_says_so()
    {
        Listed.Clear();

        var page = Render<SchemasPage>();

        page.WaitForAssertion(() => page.Find("[data-testid='schemas-empty']"));
        page.Find("[data-testid='schemas-export']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void The_list_reloads_when_another_admin_changes_a_schema()
    {
        var page = Render<SchemasPage>();
        page.WaitForAssertion(() => Rows(page).ShouldBe(["Customer", "Move"]));

        Listed.Add(Schema("Invoice"));
        Realtime.Push(DynamicEntitiesTopics.Schemas);

        page.WaitForAssertion(() => Rows(page).ShouldBe(["Customer", "Invoice", "Move"]));
    }

    [Fact]
    public async Task Export_downloads_the_selected_schemas()
    {
        Api.ExportAsync(default!, default).ReturnsForAnyArgs(call => new DynamicSchemaExport(1,
            [.. call.Arg<IReadOnlyList<string>>().Where(k => k != "Customer").Select(k => new DynamicSchemaExportItem(SchemaSettingsPanel.Request(Schema(k)), []))],
            [new DynamicProblemDto("dynamic.no_draft", "A schema without a version has nothing to export.", "Customer")]));
        var page = Render<SchemasPage>();
        page.WaitForAssertion(() => Rows(page).Length.ShouldBe(2));

        foreach (var box in page.FindAll("tbody input[type='checkbox']"))
        {
            await box.ChangeAsync(new() { Value = true });
        }

        await page.Find("[data-testid='schemas-export']").ClickAsync(new());

        await Api.Received(1).ExportAsync(Arg.Is<IReadOnlyList<string>>(keys => keys.Order().SequenceEqual(new[] { "Customer", "Move" })), Arg.Any<CancellationToken>());
        // the file has what the server gave; what it left out is told with the reason
        JSInterop.Invocations.SelectMany(i => i.Arguments).OfType<string>().ShouldContain("schemas.json");
        Snackbar.ShownSnackbars.ShouldContain(s => s.Severity == Severity.Warning && s.Message!.ToString()!.StartsWith("Customer:"));
    }

    [Fact]
    public async Task Import_shows_what_became_a_draft()
    {
        Api.ImportAsync(default!, default).ReturnsForAnyArgs(
        [
            new DynamicSchemaImportResult("Move", DynamicSchemaImportOutcome.Draft),
            new DynamicSchemaImportResult("Invoice", DynamicSchemaImportOutcome.Created, 2),
            new DynamicSchemaImportResult("Old", DynamicSchemaImportOutcome.Failed, 0, new DynamicProblemDto("dynamic.archived", "The schema is archived. Restore it first.", "Old")),
        ]);
        var page = Render<SchemasPage>();
        page.WaitForAssertion(() => Rows(page).Length.ShouldBe(2));
        _ = page.Find("[data-testid='schemas-import']").ClickAsync(new());
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='schema-import-dialog']"));

        Dialogs.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("{\"format\":1}", "schemas.json"));

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-import='Move']").TextContent.ShouldContain("Imported as draft"));
                Dialogs.Find("[data-import='Invoice']").TextContent.ShouldContain("Created");
        Dialogs.Find("[data-import='Old']").TextContent.ShouldContain("The schema is archived. Restore it first.");
        await Api.Received(1).ImportAsync("{\"format\":1}", Arg.Any<CancellationToken>());

        // closing loads the list again
        Listed.Add(Schema("Invoice"));
        await Dialogs.Find("[data-testid='schema-import-close']").ClickAsync(new());
        page.WaitForAssertion(() => Rows(page).ShouldContain("Invoice"));
    }

    [Fact]
    public async Task A_file_the_server_refuses_is_told_in_the_dialog()
    {
        Api.ImportAsync(default!, default).ThrowsAsyncForAnyArgs(new ApiException(400, "dynamic.export_format", null, "The file is no schema export."));
        var shown = await OpenAsync(() => SchemaImportDialog.ShowAsync(DialogService, L), "schema-import-dialog");

        Dialogs.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("nothing", "x.json"));

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='schema-import-problem']").TextContent.ShouldContain("The file is no schema export."));
        await Dialogs.Find("[data-testid='schema-import-close']").ClickAsync(new());
        (await Done(shown)).ShouldBeFalse();
    }

    [Fact]
    public void The_checkboxes_have_names_and_the_links_go_where_the_app_serves_the_pages()
    {
        var page = Render<SchemasPage>();
        page.WaitForAssertion(() => Rows(page).Length.ShouldBe(2));

        page.FindAll("input[type='checkbox']").Select(b => b.GetAttribute("aria-label")).ShouldBe(["Select all", "Select: Customers", "Select: Moves"]);

        // the library's admin pages live under a prefix (default /cw); a link names the address of today, not one that is redirected
        var pages = new Coworkee.Client.Blazor.Navigation.CoworkeePages(
            [new("dynamic-schemas", typeof(SchemasPage), "admin/schemas"), new("dynamic-schema", typeof(Pages.Admin.SchemaEditor), "admin/schemas/{Key}")], new CoworkeeClientOptions());
        SchemasPage.Href(pages).ShouldBe("/cw/admin/schemas");
        SchemasPage.Href(pages, "Move").ShouldBe("/cw/admin/schemas/Move");
    }

    [Fact]
    public async Task A_new_schema_takes_key_and_list_name_from_its_title_until_they_are_typed()
    {
        Api.CreateSchemaAsync(default!, default).ReturnsForAnyArgs(call => Schema(call.Arg<SchemaRequest>().Key, version: 0));
        var shown = await OpenAsync(() => NewSchemaDialog.ShowAsync(DialogService, L), "new-schema-dialog");

        Dialogs.Find("input[data-testid='new-schema-title']").Input("Moving customer");
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='new-schema-summary']").TextContent.ShouldContain("Saved as MovingCustomer, the list as MovingCustomers."));

        // typed names stay; the list follows a typed key until it is typed itself
        await Dialogs.Find("[data-testid='new-schema-names']").ClickAsync(new());
        Dialogs.Find("input[data-testid='new-schema-key']").Input("Company");
        Dialogs.Find("input[data-testid='new-schema-set']").GetAttribute("value").ShouldBe("Companies");
        Dialogs.Find("input[data-testid='new-schema-title']").Input("Firma");
        Dialogs.Find("input[data-testid='new-schema-key']").GetAttribute("value").ShouldBe("Company");
        Dialogs.Find("input[data-testid='new-schema-set']").Input("Company");
        Dialogs.Markup.ShouldContain("The list needs another name than one record.");
        Dialogs.Find("[data-testid='new-schema-create']").HasAttribute("disabled").ShouldBeTrue();
        Dialogs.Find("input[data-testid='new-schema-set']").Input("Firms");

        await Dialogs.Find("[data-testid='new-schema-create']").ClickAsync(new());

        (await Done(shown))!.Key.ShouldBe("Company");
        await Api.Received(1).CreateSchemaAsync(Arg.Is<SchemaRequest>(r => r.Key == "Company" && r.EntitySet == "Firms" && r.Titles["en"] == "Firma"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_refused_new_schema_stays_open_with_the_reason_and_the_names()
    {
        Api.CreateSchemaAsync(default!, default).ThrowsAsyncForAnyArgs(new ApiException(409, "dynamic.key_taken", null, "Another schema has this key."));
        await OpenAsync(() => NewSchemaDialog.ShowAsync(DialogService, L), "new-schema-dialog");
        Dialogs.Find("input[data-testid='new-schema-title']").Input("Order");

        await Dialogs.Find("[data-testid='new-schema-create']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='new-schema-problem']").TextContent.ShouldContain("Another schema has this key."));
        Dialogs.Find("input[data-testid='new-schema-key']").GetAttribute("value").ShouldBe("Order");
    }

    [Theory]
    [InlineData("Moving customer", "MovingCustomer")]
    [InlineData("Umzugskunde", "Umzugskunde")]
    [InlineData("Größe & Maß", "GroesseMass")]
    [InlineData("  3 café orders ", "CafeOrders")]
    [InlineData("eMail 2", "EMail2")]
    [InlineData("!!", "")]
    public void A_key_from_a_title_is_a_valid_name(string title, string key)
    {
        DynamicNames.FromTitle(title).ShouldBe(key);
        if (key.Length > 0)
        {
            DynamicNames.CheckSchema(key).ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("Order", "Orders")]
    [InlineData("Company", "Companies")]
    [InlineData("Day", "Days")]
    [InlineData("Box", "Boxes")]
    [InlineData("Branch", "Branches")]
    public void The_list_name_is_the_plural_the_code_builder_makes(string key, string set) => DynamicNames.Plural(key).ShouldBe(set);
}
