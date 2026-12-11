using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Workflows;
using Coworkee.Contracts.Workflows;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class ElsaWorkflowsPageTests : ClientTestBase
{
    private readonly IElsaWorkflowsApi _api = Substitute.For<IElsaWorkflowsApi>();

    private static readonly ElsaWorkflowDto Booking = new("BookingDispatchWorkflow", "BookingDispatchWorkflow", null, true, 1, 1, true, 3, 1, null, null);
    private static readonly ElsaWorkflowDto Review = new("review", "Document review", "Asks a reviewer", false, 4, 3, true, 0, 0, null, null);

    public ElsaWorkflowsPageTests()
    {
        Services.AddSingleton(_api);
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Security.PermissionPolicy.For(WorkflowPermissions.Elsa));
        _api.GetAsync(default).ReturnsForAnyArgs(new ElsaWorkflowListDto([Booking, Review], "https://studio.example"));
    }

    [Fact]
    public void Lists_the_workflows_with_source_version_instances_and_designer_links()
    {
        Render<MudPopoverProvider>();
        var page = Render<ElsaWorkflows>();

        page.WaitForAssertion(() => page.FindAll("[data-definition]").Count.ShouldBe(2));
        page.FindAll("[data-testid='source-code']").Count.ShouldBe(1);
        page.FindAll("[data-testid='source-designer']").Count.ShouldBe(1);
        page.Markup.ShouldContain("v3 runs");
        page.Find("[data-testid='faulted']").TextContent.Trim().ShouldBe("1");
        page.Find("[data-testid='open-designer']").GetAttribute("href").ShouldBe("https://studio.example");
        page.FindAll("[data-testid='open-in-designer']").Select(a => a.GetAttribute("href"))
            .ShouldContain("https://studio.example/workflows/definitions/review/edit");
    }

    [Fact]
    public async Task Switching_off_asks_first_then_the_row_shows_the_new_state()
    {
        _api.SwitchAsync(Booking.DefinitionId, false, Arg.Any<CancellationToken>()).Returns(Booking with { Enabled = false, PublishedVersion = null });
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var page = Render<ElsaWorkflows>();
        page.WaitForAssertion(() => Switches(page).Count.ShouldBe(2));

        var switching = page.InvokeAsync(() => Switches(page)[0].Instance.ValueChanged.InvokeAsync(false));
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Switch off").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Switch off").ClickAsync(new()));
        await switching;

        await _api.Received(1).SwitchAsync(Booking.DefinitionId, false, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-testid='workflows-on']").TextContent.ShouldContain("1"));
    }

    [Fact]
    public void Switching_on_needs_no_confirmation()
    {
        _api.GetAsync(default).ReturnsForAnyArgs(new ElsaWorkflowListDto([Review with { Enabled = false, PublishedVersion = null }], null));
        _api.SwitchAsync(Review.DefinitionId, true, Arg.Any<CancellationToken>()).Returns(Review);
        Render<MudPopoverProvider>();
        var page = Render<ElsaWorkflows>();
        page.WaitForAssertion(() => Switches(page).Count.ShouldBe(1));

        _ = page.InvokeAsync(() => Switches(page)[0].Instance.ValueChanged.InvokeAsync(true));

        page.WaitForAssertion(() => _api.Received(1).SwitchAsync(Review.DefinitionId, true, Arg.Any<CancellationToken>()));
        page.FindAll("[data-testid='open-designer']").ShouldBeEmpty();
    }

    [Fact]
    public void Warns_while_the_switches_cannot_be_stored()
    {
        _api.GetAsync(default).ReturnsForAnyArgs(new ElsaWorkflowListDto([Booking], null, SwitchesStored: false));
        Render<MudPopoverProvider>();
        var page = Render<ElsaWorkflows>();

        page.WaitForAssertion(() => page.Find("[data-testid='switches-not-stored']").TextContent.ShouldContain("cw.WorkflowSwitches"));
    }

    private static IReadOnlyList<IRenderedComponent<MudSwitch<bool>>> Switches(IRenderedComponent<ElsaWorkflows> page) => page.FindComponents<MudSwitch<bool>>();
}
