using Bunit;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class SystemStatusPageTests : ClientTestBase
{
    [Fact]
    public async Task Shows_the_sections_with_their_levels_problems_and_links_and_refreshes()
    {
        Services.AddSingleton(new CoworkeePages(LibraryPages.All, new CoworkeeClientOptions()));
        Api.GetSystemStatusAsync(Arg.Any<CancellationToken>()).Returns(new SystemStatusDto(DateTimeOffset.UtcNow,
        [
            new SystemStatusSection("jobs", "Background jobs", [new("Failed", "2", SystemStatusLevel.Error)],
                [new SystemStatusProblem("MailJob.Send", "SMTP down")], Link: "/admin/jobs", ExternalLink: true),
            new SystemStatusSection("mail", "Mail", [SystemStatusEntry.Text("Provider", "Connected", SystemStatusLevel.Ok)], Link: "/admin/mail/log"),
        ]));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<SystemStatus>();

        page.WaitForAssertion(() => page.FindAll("[data-section]").Count.ShouldBe(2));
        page.Find("[data-section='jobs'] [data-entry='Failed']").GetAttribute("data-level").ShouldBe("Error");
        page.Find("[data-problem='jobs']").TextContent.ShouldContain("SMTP down");
        var jobs = page.Find("[data-link='jobs']");
        (jobs.GetAttribute("href"), jobs.GetAttribute("target")).ShouldBe(("/admin/jobs", "_blank"));
        page.Find("[data-link='mail']").GetAttribute("href").ShouldBe("/cw/admin/mail/log");

        await page.Find("[data-testid='refresh-status']").ClickAsync(new());
        await Api.Received(2).GetSystemStatusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task One_tool_link_shows_as_a_button_and_several_as_a_menu_with_icon_and_title()
    {
        Services.AddSingleton(new CoworkeePages(LibraryPages.All, new CoworkeeClientOptions()));
        Api.GetSystemStatusAsync(Arg.Any<CancellationToken>()).Returns(new SystemStatusDto(DateTimeOffset.UtcNow,
        [
            new SystemStatusSection("database", "Database", [], Links: [new StatusLink("WebDataStudio", "https://data.example.com", "webdatastudio")]),
            new SystemStatusSection("cache", "Cache", [], Links:
            [
                new StatusLink("WebDataStudio", "https://data.example.com", "webdatastudio"), new StatusLink("Redis Commander", "https://commander.example.com", "rediscommander"),
            ]),
            new SystemStatusSection("antivirus", "Antivirus", []),
        ]));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);
        var popovers = Render<MudBlazor.MudPopoverProvider>();

        var page = Render<SystemStatus>();

        page.WaitForAssertion(() => page.FindAll("[data-section]").Count.ShouldBe(3));
        var database = page.Find("[data-section='database'] [data-link='database']");
        (database.GetAttribute("href"), database.GetAttribute("target"), database.GetAttribute("aria-label")).ShouldBe(("https://data.example.com", "_blank", "WebDataStudio"));
        page.FindAll("[data-section='database'] [data-link-menu]").ShouldBeEmpty();
        page.FindAll("[data-section='antivirus'] [data-link], [data-section='antivirus'] [data-link-menu]").ShouldBeEmpty();

        page.FindAll("[data-section='cache'] [data-link]").ShouldBeEmpty();
        page.Find("[data-section='cache'] button").GetAttribute("aria-label").ShouldBe("Open a tool");
        var menu = page.FindComponents<MudBlazor.MudMenu>().ShouldHaveSingleItem();
        // the menu opens under the button towards its own card, not over the title of the card next to it
        (menu.Instance.AnchorOrigin, menu.Instance.TransformOrigin).ShouldBe((MudBlazor.Origin.BottomRight, MudBlazor.Origin.TopRight));
        await page.InvokeAsync(() => menu.Instance.OpenMenuAsync(EventArgs.Empty));
        popovers.WaitForAssertion(() => popovers.FindAll("[data-link='cache']").Count.ShouldBe(2));
        var items = popovers.FindAll("[data-link='cache']");
        items.Select(i => (i.GetAttribute("href"), i.GetAttribute("target"), i.TextContent.Trim()))
            .ShouldBe([("https://data.example.com", "_blank", "WebDataStudio"), ("https://commander.example.com", "_blank", "Redis Commander")]);
        // the icon of the tool by its name: the path of Redis Commander's icon (the renderer writes the svg's empty elements differently)
        items[1].QuerySelector("svg.mud-menu-item-icon path")!.GetAttribute("d").ShouldNotBeNull().ShouldBe(
            System.Text.RegularExpressions.Regex.Match(MudBlazor.Icons.Material.Outlined.Terminal, "<path d=\"([^\"]+)\"").Groups[1].Value);
    }

    [Fact]
    public async Task Dead_messages_and_failed_jobs_are_retried_or_deleted_one_or_all_after_a_question()
    {
        Services.AddSingleton(new CoworkeePages(LibraryPages.All, new CoworkeeClientOptions()));
        var id = Guid.CreateVersion7().ToString();
        Api.GetSystemStatusAsync(Arg.Any<CancellationToken>()).Returns(new SystemStatusDto(DateTimeOffset.UtcNow,
        [
            new SystemStatusSection("database", "Database", [new("Dead outbox messages", "3", SystemStatusLevel.Error)],
                [new SystemStatusProblem("EntityChanged", "timeout", Key: id), new SystemStatusProblem("Retrying", "still trying")],
                Actions: [new("outbox-retry", "Retry", "Retry all dead messages", 3), new("outbox-delete", "Delete", "Delete all dead messages", 3, Destructive: true)]),
            new SystemStatusSection("mail", "Mail", []),
        ]));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);
        var dialogs = Render<MudBlazor.MudDialogProvider>();

        var page = Render<SystemStatus>();

        page.WaitForAssertion(() => page.FindAll("[data-section]").Count.ShouldBe(2));
        // per problem only where it has a key; all-buttons with their count; nothing on a section without actions
        page.FindAll("[data-section='database'] [data-item-action]").Count.ShouldBe(2);
        page.Find("[data-section='database'] [data-action='outbox-delete']").TextContent.ShouldContain("(3)");
        page.FindAll("[data-section='mail'] [data-action], [data-section='mail'] [data-item-action]").ShouldBeEmpty();

        // cancelled: nothing runs
        var asking = page.Find("[data-action='outbox-delete']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Delete all dead messages: 3 items. Continue?"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new()));
        await asking;
        await Api.DidNotReceive().RunSystemStatusActionAsync(Arg.Any<SystemStatusActionRequest>(), Arg.Any<CancellationToken>());

        // one message, confirmed: runs with its key and reloads
        asking = page.Find("[data-item-action='outbox-retry']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Retry: EntityChanged. Continue?"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Last(b => b.TextContent.Trim() == "Retry").ClickAsync(new()));
        await asking;
        await Api.Received(1).RunSystemStatusActionAsync(new SystemStatusActionRequest("database", "outbox-retry", id), Arg.Any<CancellationToken>());
        await Api.Received(2).GetSystemStatusAsync(Arg.Any<CancellationToken>());
    }
}
