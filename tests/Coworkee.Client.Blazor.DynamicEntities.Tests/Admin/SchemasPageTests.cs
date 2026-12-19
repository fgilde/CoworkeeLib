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
}
