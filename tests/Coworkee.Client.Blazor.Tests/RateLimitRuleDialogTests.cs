using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class RateLimitRuleDialogTests : ClientTestBase
{
    private readonly IRateLimitsApi _api = Substitute.For<IRateLimitsApi>();

    public RateLimitRuleDialogTests() => Services.AddSingleton(_api);

    [Fact]
    public async Task The_partition_offers_per_origin()
    {
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var prefill = new RateLimitRuleRequest(RateLimitTarget.Policy, "widgetsOrigin", null, null, 600, TimeSpan.FromMinutes(1));

        var showing = Services.GetRequiredService<IDialogService>().ShowAsync<RateLimitRuleDialog>("Rule", new DialogParameters<RateLimitRuleDialog> { { x => x.Prefill, prefill } });
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-partition']").TextContent.ShouldContain("per origin"));

        await dialogs.InvokeAsync(() => dialogs.FindAll("[data-testid='rate-limit-partition'] .mud-toggle-item").First(i => i.TextContent.Contains("per origin", StringComparison.Ordinal)).ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-summary']").TextContent.ShouldContain("per origin"));
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='rate-limit-save']").ClickAsync(new()));
        await showing;

        await _api.Received(1).CreateAsync(Arg.Is<RateLimitRuleRequest>(r => r.Policy == "widgetsOrigin" && r.Partition == RateLimitPartition.Origin), Arg.Any<CancellationToken>());
    }
}
