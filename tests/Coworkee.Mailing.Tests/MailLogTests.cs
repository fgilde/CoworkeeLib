using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Mailing;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Mailing.Tests;

/// <summary>The mail log's content view and its retry of failed mails: permission, organisation and state checks on the server.</summary>
public sealed class MailLogTests(MailApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static string Recipient() => $"{Guid.NewGuid():N}@allowed.test";

    private Task<Guid> AddAsync(string to, OutgoingMailStatus status, Guid? tenantId = null, Guid? campaignId = null, string body = "<p>logged</p>") => app.InDbAsync(async db =>
    {
        var mail = OutgoingMail.Queue(to, new RenderedMail("Logged " + to, body), "Test.Hello", tenantId ?? _setup.TenantId, DateTimeOffset.UtcNow, campaignId);
        mail.ClearDomainEvents();
        (mail.Status, mail.Attempts, mail.LastError) = (status, 3, status == OutgoingMailStatus.Failed ? "Connection refused" : null);
        db.Add(mail);
        await db.SaveChangesAsync(Ct);
        return mail.Id;
    });

    private Task<OutgoingMail> MailAsync(Guid id) => app.InDbAsync(db => db.Set<OutgoingMail>().AsNoTracking().SingleAsync(m => m.Id == id, Ct));

    private async Task<int> RetryAsync(HttpClient client, RetryOutgoingMailsRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/v1/mail/outgoing/retry", request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<int>(Ct);
    }

    [Fact]
    public async Task A_retried_failed_mail_is_sent_again_with_fresh_attempts()
    {
        var to = Recipient();
        var id = await AddAsync(to, OutgoingMailStatus.Failed);

        (await RetryAsync(Admin, new RetryOutgoingMailsRequest([id]))).ShouldBe(1);

        await MailApp.Eventually(async () => (await MailAsync(id)).Status == OutgoingMailStatus.Sent && (await app.MessagesToAsync(to)).Count == 1);
        (await MailAsync(id)).ShouldSatisfyAllConditions(m => m.Attempts.ShouldBe(1), m => m.LastError.ShouldBeNull());
    }

    [Fact]
    public async Task Only_failed_mails_are_retried()
    {
        var sent = await AddAsync(Recipient(), OutgoingMailStatus.Sent);
        var skipped = await AddAsync(Recipient(), OutgoingMailStatus.Skipped);
        var sending = await AddAsync(Recipient(), OutgoingMailStatus.Sending);

        (await RetryAsync(Admin, new RetryOutgoingMailsRequest([sent, skipped, sending]))).ShouldBe(0);

        (await MailAsync(sent)).Status.ShouldBe(OutgoingMailStatus.Sent);
        (await MailAsync(skipped)).Status.ShouldBe(OutgoingMailStatus.Skipped);
        (await MailAsync(sending)).ShouldSatisfyAllConditions(m => m.Status.ShouldBe(OutgoingMailStatus.Sending), m => m.Attempts.ShouldBe(3));
    }

    [Fact]
    public async Task Retry_all_takes_the_failed_mails_of_the_own_organisation_only()
    {
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        var own = await AddAsync(Recipient(), OutgoingMailStatus.Failed);
        var foreign = await AddAsync(Recipient(), OutgoingMailStatus.Failed, otherTenant);

        // an id of another organisation is ignored like an unknown one
        (await RetryAsync(app.As(otherAdmin, otherTenant), new RetryOutgoingMailsRequest([own]))).ShouldBe(0);
        (await MailAsync(own)).Status.ShouldBe(OutgoingMailStatus.Failed);

        (await RetryAsync(Admin, new RetryOutgoingMailsRequest())).ShouldBe(1);

        (await MailAsync(own)).Status.ShouldNotBe(OutgoingMailStatus.Failed);
        (await MailAsync(foreign)).ShouldSatisfyAllConditions(m => m.Status.ShouldBe(OutgoingMailStatus.Failed), m => m.Attempts.ShouldBe(3));
    }

    [Fact]
    public async Task Retry_all_of_a_campaign_leaves_other_mails_failed()
    {
        var campaign = Guid.CreateVersion7();
        var inCampaign = await AddAsync(Recipient(), OutgoingMailStatus.Failed, campaignId: campaign);
        var outside = await AddAsync(Recipient(), OutgoingMailStatus.Failed);

        (await RetryAsync(Admin, new RetryOutgoingMailsRequest(CampaignId: campaign))).ShouldBe(1);

        (await MailAsync(inCampaign)).Status.ShouldNotBe(OutgoingMailStatus.Failed);
        (await MailAsync(outside)).Status.ShouldBe(OutgoingMailStatus.Failed);
    }

    [Fact]
    public async Task Show_returns_subject_and_body_as_sent_within_the_organisation()
    {
        var id = await AddAsync("ada@allowed.test", OutgoingMailStatus.Sent, body: "<p>Hi <b>Ada</b></p>");

        var mail = await Admin.GetFromJsonAsync<RenderedMailDto>($"/api/v1/mail/outgoing/{id}", Ct);

        mail.ShouldBe(new RenderedMailDto("Logged ada@allowed.test", "<p>Hi <b>Ada</b></p>"));
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        (await app.As(otherAdmin, otherTenant).GetAsync($"/api/v1/mail/outgoing/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Show_and_retry_need_the_manage_permission()
    {
        var id = await AddAsync(Recipient(), OutgoingMailStatus.Failed);
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null), Ct);
        var bob = app.As((await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id, _setup.TenantId);

        (await bob.GetAsync($"/api/v1/mail/outgoing/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await bob.PostAsJsonAsync("/api/v1/mail/outgoing/retry", new RetryOutgoingMailsRequest([id]), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await MailAsync(id)).Status.ShouldBe(OutgoingMailStatus.Failed);
    }

    [Fact]
    public async Task Retry_refuses_more_ids_than_one_call_takes()
    {
        var ids = Enumerable.Range(0, RetryOutgoingMailsValidator.MaxIds + 1).Select(_ => Guid.CreateVersion7()).ToList();

        (await Admin.PostAsJsonAsync("/api/v1/mail/outgoing/retry", new RetryOutgoingMailsRequest(ids), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
