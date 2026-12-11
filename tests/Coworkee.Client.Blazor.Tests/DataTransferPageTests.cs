using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Components.Exports;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class DataTransferPageTests : ClientTestBase
{
    private static readonly DataTransferSetDto UsersSet = new("Users", System: true, CanImport: true, ["Email", "FirstName", "LastName"]);
    private static readonly DataTransferSetDto RolesSet = new("Roles", System: true, CanImport: false, ["Name", "Description"]);
    private static readonly DataTransferSetDto ShipmentsSet = new("Shipments", System: false, CanImport: false, ["Number"]);
    private static readonly DataTransferSetDto CarriersSet = new("Carriers", System: false, CanImport: true, ["Name"]);

    public DataTransferPageTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Guid.CreateVersion7().ToString()))
            .SetPolicies(Security.PermissionPolicy.For(DataTransferPermissions.Use), Security.PermissionPolicy.For(DataTransferPermissions.ExportSchedules));
        Services.AddSingleton<INavigationContributor, AdminNavigation>();
        Services.AddSingleton<INavigationContributor>(new AppNavigation());
        Transfer.GetJobsAsync(null, Arg.Any<CancellationToken>()).Returns([]);
        Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
    }

    [Fact]
    public void Tiles_show_every_exportable_set_grouped_with_badges_and_links()
    {
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([UsersSet, RolesSet, ShipmentsSet, CarriersSet]);

        var page = Render<Pages.Admin.DataTransfer>();

        page.WaitForAssertion(() => page.Find("[data-testid='transfer-set-Users']"));
        page.Find("[data-testid='transfer-intro']").TextContent.ShouldContain("dry run writes nothing");
        page.FindAll("[data-testid^='transfer-group-']").Select(g => g.TextContent).ShouldBe(["System", "App data", "Logistics"]);
        page.Find("[data-testid='transfer-import-Users']");
        page.FindAll("[data-testid='transfer-import-Roles']").ShouldBeEmpty();
        page.Find("[data-testid='transfer-set-Roles']").TextContent.ShouldNotContain("Import");
        page.Find("[data-testid='transfer-open-Users']").GetAttribute("href").ShouldBe("/admin/users");
        page.Find("[data-testid='transfer-open-Shipments']").GetAttribute("href").ShouldBe("/logistics/shipments");
        page.FindAll("[data-testid='transfer-open-Carriers']").ShouldBeEmpty();
        page.Find("[data-testid='transfer-import-Carriers']");
    }

    [Fact]
    public void Tiles_are_titled_by_the_sets_title_from_the_server_else_the_name_in_words()
    {
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([
            new DataTransferSetDto("CmsPages", System: true, CanImport: false, ["Title"]) { Title = "CMS pages" },
            new DataTransferSetDto("DocumentTypes", System: false, CanImport: false, ["Name"])]);

        var page = Render<Pages.Admin.DataTransfer>();

        page.WaitForAssertion(() => page.Find("[data-testid='transfer-set-CmsPages']").TextContent.ShouldContain("CMS pages"));
        page.Find("[data-testid='transfer-set-CmsPages']").TextContent.ShouldNotContain("Cms pages", Case.Sensitive);
        page.Find("[data-testid='transfer-set-DocumentTypes']").TextContent.ShouldContain("Document types");
    }

    [Fact]
    public void The_search_narrows_the_tiles_and_says_when_nothing_matches()
    {
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([UsersSet, ShipmentsSet]);
        var page = Render<Pages.Admin.DataTransfer>();
        page.WaitForAssertion(() => page.Find("[data-testid='transfer-set-Users']"));

        page.Find("input[data-testid='transfer-search'], [data-testid='transfer-search'] input").Input("ship");

        page.WaitForAssertion(() => page.FindAll("[data-testid='transfer-set-Users']").ShouldBeEmpty());
        page.Find("[data-testid='transfer-set-Shipments']");
        page.Find("input[data-testid='transfer-search'], [data-testid='transfer-search'] input").Input("nothing like it");
        page.WaitForAssertion(() => page.Find("[data-testid='transfer-no-match']"));
    }

    [Fact]
    public void Without_readable_sets_the_page_says_so()
    {
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([]);

        var page = Render<Pages.Admin.DataTransfer>();

        page.WaitForAssertion(() => page.Find("[data-testid='transfer-empty']").TextContent.ShouldContain("no data you may import or export"));
        page.FindAll("[data-testid='transfer-search']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_export_dialog_returns_the_chosen_columns_and_file_name_and_all_columns_as_the_default()
    {
        var dialogs = Render<MudDialogProvider>();
        var choosing = dialogs.InvokeAsync(() => ExportSetDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), "Export Users", "Users", "Users", UsersSet.Fields));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='export-column-LastName']"));

        dialogs.Find("input[data-testid='export-column-LastName'], [data-testid='export-column-LastName'] input").Change(false);
        dialogs.Find("input[data-testid='export-set-file-name'], [data-testid='export-set-file-name'] input").Change("staff");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='export-set-start']").ClickAsync(new()));
        var choice = (await choosing)!;

        choice.Schedule.ShouldBeFalse();
        choice.FileName.ShouldBe("staff");
        choice.Query.ShouldContain("format=xlsx");
        choice.Query.ShouldContain($"columns={Uri.EscapeDataString("Email,FirstName")}");
        choice.Query.ShouldContain("fileName=staff");

        var all = dialogs.InvokeAsync(() => ExportSetDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), "Export Users", "Users", "Users", UsersSet.Fields));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='export-set-start']"));
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='export-set-start']").ClickAsync(new()));
        (await all)!.Query.ShouldNotContain("columns=");
    }

    [Fact]
    public void Without_columns_the_export_cannot_start()
    {
        var dialogs = Render<MudDialogProvider>();
        _ = dialogs.InvokeAsync(() => ExportSetDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), "Export Users", "Users", "Users", UsersSet.Fields));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='export-set-none']"));

        dialogs.Find("[data-testid='export-set-none']").Click();

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='export-set-no-columns']"));
        dialogs.Find("[data-testid='export-set-start']").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task Schedule_from_a_tile_opens_the_schedule_dialog_with_the_export_prefilled()
    {
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([UsersSet]);
        Transfer.SaveExportScheduleAsync(null, Arg.Any<SaveExportScheduleRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExportScheduleDto(Guid.CreateVersion7(), "Users", "Users", call.Arg<SaveExportScheduleRequest>().Query, call.Arg<SaveExportScheduleRequest>().Schedule,
                null, [], DateTimeOffset.UtcNow.AddDays(1), null, null));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Pages.Admin.DataTransfer>();
        page.WaitForAssertion(() => page.Find("[data-testid='transfer-export-Users']"));

        // the click waits for both dialogs, so it completes only after the save below
        var exporting = page.InvokeAsync(() => page.Find("[data-testid='transfer-export-Users']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='export-set-format']"));
        dialogs.Find("input[data-testid='export-column-Email'], [data-testid='export-column-Email'] input").Change(false);
        dialogs.Find("input[data-testid='export-set-file-name'], [data-testid='export-set-file-name'] input").Change("people");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='export-set-schedule']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("input[data-testid='export-schedule-name'], [data-testid='export-schedule-name'] input").GetAttribute("value").ShouldBe("Users"));
        InputByLabel(dialogs.Find("[data-testid='export-schedule']"), "File name").GetAttribute("value").ShouldBe("people");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='export-schedule-save']").ClickAsync(new()));
        await exporting;

        await Transfer.Received(1).SaveExportScheduleAsync(null, Arg.Is<SaveExportScheduleRequest>(r =>
            r.EntitySet == "Users" && r.Name == "Users" && r.FileName == "people" && r.Query.Contains("format=xlsx")
            && r.Query.Contains($"columns={Uri.EscapeDataString("FirstName,LastName")}")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_set_is_linked_to_the_navigation_entry_of_its_list()
    {
        CoworkeeNavItem[] items =
        [
            new("API keys", "/admin/api-keys", "key"), new("Orders", "/sales/orders", "cart"), new("Sessions", "/admin/sessions", "devices"),
        ];

        Pages.Admin.DataTransfer.NavItemOf("ApiKeys", items)!.Href.ShouldBe("/admin/api-keys");
        Pages.Admin.DataTransfer.NavItemOf("orders", items)!.Title.ShouldBe("Orders");
        Pages.Admin.DataTransfer.NavItemOf("UserSessions", items).ShouldBeNull();
    }

    [Fact]
    public void Jobs_show_their_start_in_the_browsers_time_zone()
    {
        // an offset no test machine has, so the raw value and the local time differ everywhere
        var started = new DateTimeOffset(2026, 12, 8, 23, 1, 0, TimeSpan.FromHours(13.75));
        Transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([UsersSet]);
        Transfer.GetJobsAsync(null, Arg.Any<CancellationToken>()).Returns([
            new DataTransferJobDto(Guid.CreateVersion7(), DataTransferKind.Export, "Users", DataTransferStatus.Completed, false, 1, 1, 0, 0, 0, null, "Users.xlsx", null, started, started, false)]);

        var page = Render<Pages.Admin.DataTransfer>();

        page.WaitForAssertion(() => page.Find("[data-testid='transfer-jobs']").TextContent.ShouldContain(started.ToLocalTime().ToString("g")));
        page.Find("[data-testid='transfer-jobs']").TextContent.ShouldNotContain(started.ToString("g"));
    }

    private sealed class AppNavigation : INavigationContributor
    {
        public IEnumerable<CoworkeeNavItem> Items => [new("Shipments", "/logistics/shipments", Icons.Material.Outlined.LocalShipping, Group: "Logistics")];
    }
}

public sealed class UserImportButtonTests : ClientTestBase
{
    private readonly FakeODataClient _odata = new();

    public UserImportButtonTests()
    {
        Services.AddSingleton<Data.IODataClient>(_odata);
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([]);
    }

    [Fact]
    public void Users_who_may_manage_users_see_the_import_button_of_the_users_list()
    {
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Security.PermissionPolicy.For(IdentityPermissions.Users.View), Security.PermissionPolicy.For(IdentityPermissions.Users.Manage));
        Render<MudPopoverProvider>();

        var page = Render<Pages.Admin.Users>();

        page.WaitForAssertion(() => page.Find("[data-testid='import']"));
    }

    [Fact]
    public void Viewers_see_no_import_button()
    {
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Security.PermissionPolicy.For(IdentityPermissions.Users.View));
        Render<MudPopoverProvider>();

        var page = Render<Pages.Admin.Users>();

        page.WaitForAssertion(() => page.Find("[data-testid='export']"));
        page.FindAll("[data-testid='import']").ShouldBeEmpty();
    }
}
