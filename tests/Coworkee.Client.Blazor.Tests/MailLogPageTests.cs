using Bunit;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Mailing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class MailLogPageTests : ClientTestBase
{
    private static readonly OutgoingMailDto Sent = Mail("sent@acme.test", OutgoingMailStatus.Sent, 1);
    private static readonly OutgoingMailDto Failed = Mail("failed@acme.test", OutgoingMailStatus.Failed, 3, "Connection refused");
    private static readonly OutgoingMailDto AlsoFailed = Mail("other@acme.test", OutgoingMailStatus.Failed, 3, "Timeout");

    private readonly IRenderedComponent<MudDialogProvider> _dialogs;

    public MailLogPageTests()
    {
        Services.AddSingleton<IODataClient>(new FakeODataClient().With("Mails", Sent, Failed, AlsoFailed));
        AddAuthorization().SetAuthorized("Ada");
        Api.RetryOutgoingMailsAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<RetryOutgoingMailsRequest>().Ids?.Count ?? 2);
        Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private static OutgoingMailDto Mail(string to, OutgoingMailStatus status, int attempts, string? error = null) =>
        new(Guid.CreateVersion7(), to, "Hello " + to, "Test.Hello", status, attempts, error, DateTimeOffset.UtcNow, null);

    private void CanManage() => Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([MailPermissions.Log.View, MailPermissions.Log.Manage]);

    private IRenderedComponent<MailLog> RenderPage()
    {
        var page = Render<MailLog>();
        page.WaitForAssertion(() => page.FindAll("tbody tr").Count.ShouldBe(3));
        return page;
    }

    [Fact]
    public void Viewers_without_manage_see_the_log_but_no_content_retry_or_selection()
    {
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([MailPermissions.Log.View]);

        var page = RenderPage();

        page.FindAll("[data-testid^='mail-show-'], [data-testid^='mail-retry']").ShouldBeEmpty();
        page.FindAll("tbody tr input[type='checkbox']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Show_opens_the_mail_as_sent_in_a_sandboxed_frame()
    {
        CanManage();
        Api.GetOutgoingMailAsync(Failed.Id, Arg.Any<CancellationToken>()).Returns(new RenderedMailDto("Hello there", "<html><body><p>as sent</p><script>alert(1)</script></body></html>"));
        var page = RenderPage();

        page.WaitForElement($"[data-testid='mail-show-{Failed.Id}']");
        await page.InvokeAsync(() => page.Find($"[data-testid='mail-show-{Failed.Id}']").ClickAsync(new()));

        var frame = _dialogs.WaitForElement("iframe[data-testid='preview-frame']");
        frame.GetAttribute("sandbox").ShouldBe(string.Empty);
        frame.GetAttribute("srcdoc")!.ShouldContain("<p>as sent</p>");
        _dialogs.Find("[data-testid='preview-subject']").TextContent.ShouldBe("Hello there");
        _dialogs.Markup.ShouldContain("Mail to failed@acme.test");
    }

    [Fact]
    public async Task Only_failed_rows_offer_retry_and_a_retry_sends_that_row()
    {
        CanManage();
        var page = RenderPage();

        page.WaitForElement($"[data-testid='mail-show-{Sent.Id}']");
        page.FindAll($"[data-testid='mail-retry-{Sent.Id}']").ShouldBeEmpty();
        await page.InvokeAsync(() => page.Find($"[data-testid='mail-retry-{Failed.Id}']").ClickAsync(new()));

        await Api.Received(1).RetryOutgoingMailsAsync(Arg.Is<RetryOutgoingMailsRequest>(r => r.Ids!.SequenceEqual(new[] { Failed.Id }) && r.CampaignId == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_selected_sends_the_failed_rows_of_the_selection()
    {
        CanManage();
        var page = RenderPage();
        page.FindAll("[data-testid='mail-retry-selected']").ShouldBeEmpty();

        // the rows come newest first as the fake gives them: sent, failed, also failed
        await page.InvokeAsync(() => page.FindAll("tbody tr input[type='checkbox']")[0].Change(true));
        page.FindAll("[data-testid='mail-retry-selected']").ShouldBeEmpty();
        await page.InvokeAsync(() => page.FindAll("tbody tr input[type='checkbox']")[1].Change(true));
        await page.InvokeAsync(() => page.FindAll("tbody tr input[type='checkbox']")[2].Change(true));
        page.WaitForAssertion(() => page.Find("[data-testid='mail-retry-selected']").TextContent.ShouldContain("Retry 2 selected"));

        await page.InvokeAsync(() => page.Find("[data-testid='mail-retry-selected']").ClickAsync(new()));

        await Api.Received(1).RetryOutgoingMailsAsync(Arg.Is<RetryOutgoingMailsRequest>(r => r.Ids!.Order().SequenceEqual(new[] { Failed.Id, AlsoFailed.Id }.Order())),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_all_failed_asks_first_and_sends_without_ids()
    {
        CanManage();
        var page = RenderPage();

        var cancelled = page.InvokeAsync(() => page.Find("[data-testid='mail-retry-failed']").ClickAsync(new()));
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("Send every failed mail of this list again?"));
        await ClickAsync("Cancel");
        await cancelled;
        await Api.DidNotReceiveWithAnyArgs().RetryOutgoingMailsAsync(default!, default);

        var retrying = page.InvokeAsync(() => page.Find("[data-testid='mail-retry-failed']").ClickAsync(new()));
        await ClickAsync("Retry");
        await retrying;

        await Api.Received(1).RetryOutgoingMailsAsync(Arg.Is<RetryOutgoingMailsRequest>(r => r.Ids == null && r.CampaignId == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_all_failed_of_one_campaign_stays_in_that_campaign()
    {
        CanManage();
        var campaign = Guid.CreateVersion7();
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"/admin/mail/log?campaign={campaign}");
        var page = RenderPage();

        var retrying = page.InvokeAsync(() => page.Find("[data-testid='mail-retry-failed']").ClickAsync(new()));
        await ClickAsync("Retry");
        await retrying;

        await Api.Received(1).RetryOutgoingMailsAsync(Arg.Is<RetryOutgoingMailsRequest>(r => r.Ids == null && r.CampaignId == campaign), Arg.Any<CancellationToken>());
    }

    // waits outside the renderer (a wait inside InvokeAsync would block the render it waits for), finds and clicks in one turn
    private async Task ClickAsync(string button)
    {
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").ShouldContain(b => b.TextContent.Trim() == button));
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button").First(b => b.TextContent.Trim() == button).ClickAsync(new()));
    }
}
