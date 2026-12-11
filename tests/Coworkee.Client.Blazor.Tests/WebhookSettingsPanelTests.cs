using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Webhooks;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The webhook settings of WithAdminUI: overrides with reset to the code value, the warning on weakened network protection, live reloads.</summary>
public sealed class WebhookSettingsPanelTests : ClientTestBase
{
    private static readonly SettingScope[] Global = [SettingScope.Global];

    private static readonly SettingGroupDto Group = new(WebhookSettingNames.Group, "Webhooks",
    [
        new(WebhookSettingNames.RequireHttps, "Require https", "Endpoints must use https.", SettingType.Bool, "true", Global, null),
        new(WebhookSettingNames.AllowPrivateNetworks, "Allow private networks", null, SettingType.Bool, "false", Global, null),
        new(WebhookSettingNames.AllowedPorts, "Allowed ports", null, SettingType.String, string.Empty, Global, null),
        new(WebhookSettingNames.MaxAttempts, "Attempts", null, SettingType.Int, "6", Global, null),
        new(WebhookSettingNames.Filters, "Filters", null, SettingType.Bool, "true", Global, null),
    ], "/admin/webhooks");

    public WebhookSettingsPanelTests()
    {
        Api.GetSettingDefinitionsAsync(false, Arg.Any<CancellationToken>()).Returns([Group]);
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns([new SettingValueDto(WebhookSettingNames.MaxAttempts, "2", true)]);
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void Overridden_values_show_with_a_reset_and_safe_values_show_no_warning()
    {
        var panel = Render<WebhookSettingsPanel>();

        panel.WaitForAssertion(() => panel.Find("[data-testid='webhook-settings']"));
        panel.FindAll($"[data-testid='reset-{WebhookSettingNames.MaxAttempts}']").Count.ShouldBe(1);
        panel.FindAll($"[data-testid='reset-{WebhookSettingNames.RequireHttps}']").ShouldBeEmpty();
        panel.FindAll("[data-testid='webhook-settings-weakened']").ShouldBeEmpty();
        panel.Find("[data-section='Network protection']").TextContent.ShouldContain("cloud metadata service");
    }

    [Fact]
    public void Discard_reset_and_save_stay_in_view_at_the_bottom()
    {
        var page = Render<WebhookSettingsPanel>();

        page.WaitForAssertion(() => page.Find(".cw-sticky-actions[role='toolbar']").QuerySelectorAll("[data-testid]")
            .Select(b => b.GetAttribute("data-testid")).ShouldBe(["webhook-settings-discard", "webhook-settings-reset", "webhook-settings-save"]));
    }

    [Fact]
    public void Weakened_network_protection_is_warned_about()
    {
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns(
            [new SettingValueDto(WebhookSettingNames.AllowPrivateNetworks, "true", true), new SettingValueDto(WebhookSettingNames.AllowedPorts, "8443", true)]);

        var panel = Render<WebhookSettingsPanel>();

        panel.WaitForAssertion(() => panel.Find("[data-testid='webhook-settings-weakened']").TextContent.ShouldContain("Allow private networks"));
        panel.Find("[data-testid='webhook-settings-weakened']").TextContent.ShouldContain("Allowed ports");
    }

    [Fact]
    public async Task A_reset_goes_back_to_the_code_value()
    {
        var panel = Render<WebhookSettingsPanel>();
        panel.WaitForAssertion(() => panel.Find($"[data-testid='reset-{WebhookSettingNames.MaxAttempts}']"));

        await panel.Find($"[data-testid='reset-{WebhookSettingNames.MaxAttempts}']").ClickAsync(new MouseEventArgs());
        await panel.Find("[data-testid='webhook-settings-save']").ClickAsync(new MouseEventArgs());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global,
            Arg.Is<IReadOnlyDictionary<string, string?>>(c => c.Count == 1 && c[WebhookSettingNames.MaxAttempts] == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_save_elsewhere_shows_the_new_values_at_once()
    {
        var panel = Render<WebhookSettingsPanel>();
        panel.WaitForAssertion(() => panel.FindAll("[data-testid='webhook-settings-weakened']").ShouldBeEmpty());
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns([new SettingValueDto(WebhookSettingNames.RequireHttps, "false", true)]);

        Services.GetRequiredService<FakeRealtimeConnection>().Push(SettingTopics.Global);

        panel.WaitForAssertion(() => panel.Find("[data-testid='webhook-settings-weakened']").TextContent.ShouldContain("Require https"));
    }

    [Fact]
    public void Ports_that_the_server_cannot_read_block_saving()
    {
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns([new SettingValueDto(WebhookSettingNames.AllowedPorts, "8443, x", true)]);

        var panel = Render<WebhookSettingsPanel>();

        panel.WaitForAssertion(() => panel.Find("[data-testid='webhook-ports-problem']"));
        panel.Find("[data-testid='webhook-settings-save']").HasAttribute("disabled").ShouldBeTrue();
    }
}
