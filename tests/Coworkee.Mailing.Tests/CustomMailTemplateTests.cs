using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Mailing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Mailing.Tests;

public sealed class CustomMailTemplateTests(MailApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private Task<HttpResponseMessage> CreateAsync(HttpClient client, CreateMailTemplateRequest request) =>
        client.PostAsJsonAsync("/api/v1/mail/templates", request, Ct);

    private Task<HttpResponseMessage> SaveAsync(string name, string culture, string subject, string body) =>
        Admin.PutAsJsonAsync($"/api/v1/mail/templates/{name}/{culture}", new SaveMailTemplateRequest(subject, body), Ct);

    [Fact]
    public async Task Created_template_is_listed_as_custom_and_renders_with_the_recipient_model()
    {
        (await CreateAsync(Admin, new("News.1", "News", "Monthly news"))).EnsureSuccessStatusCode();
        (await SaveAsync("News.1", "de", "Hallo {{ user.first_name }}", "<p>{{ user.display_name }}</p>")).EnsureSuccessStatusCode();

        var listed = (await Admin.GetFromJsonAsync<MailTemplateSummaryDto[]>("/api/v1/mail/templates", Ct))!.Single(t => t.Name == "News.1");
        listed.ShouldSatisfyAllConditions(
            t => t.IsCustom.ShouldBeTrue(), t => t.Description.ShouldBe("Monthly news"), t => t.DisplayName.ShouldBe("News"), t => t.OverriddenCultures.ShouldBe(["de"]));
        var model = MailRecipientModel.For(new MailRecipient(Guid.NewGuid(), "ada@x.test", "Ada", "Lovelace", "en"), "App", "https://app.test", "Org", "https://app.test/u", null);

        var mail = await app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, sp => sp.GetRequiredService<IMailTemplateRenderer>().RenderAsync("News.1", model, "en", Ct));

        mail.Subject.ShouldBe("Hallo Ada");
        mail.HtmlBody.ShouldContain("Ada Lovelace");
        (await Admin.GetFromJsonAsync<MailTemplateDto>("/api/v1/mail/templates/News.1/de", Ct))!.ShouldSatisfyAllConditions(
            t => t.Variables.ShouldContain(v => v.Name == "user.first_name"), t => t.IsCustom.ShouldBeTrue());
    }

    [Fact]
    public async Task Names_are_validated()
    {
        (await CreateAsync(Admin, new("Dup.1", "Dup", null))).EnsureSuccessStatusCode();

        foreach (var name in new[] { "bad name", "Identity.ResetPassword", "identity.resetpassword", "Dup.1", "DUP.1", "..", ".", "", new string('a', 129) })
        {
            (await CreateAsync(Admin, new(name, "X", null))).StatusCode.ShouldBe(HttpStatusCode.BadRequest, name);
        }
    }

    [Fact]
    public async Task Creating_the_same_name_concurrently_gives_one_template_and_validation_errors()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => CreateAsync(Admin, new("Race.1", "Race", null))));

        responses.Count(r => r.IsSuccessStatusCode).ShouldBe(1);
        responses.Where(r => !r.IsSuccessStatusCode).ShouldAllBe(r => r.StatusCode == HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_copy_falls_back_to_the_same_culture_every_time()
    {
        (await CreateAsync(Admin, new("Src.1", "Src", null))).EnsureSuccessStatusCode();
        (await SaveAsync("Src.1", "fr", "Bonjour", "<p>fr</p>")).EnsureSuccessStatusCode();
        (await SaveAsync("Src.1", "de", "Hallo", "<p>de</p>")).EnsureSuccessStatusCode();
        (await CreateAsync(Admin, new("Copy.1", "Copy", null, CopyFrom: "Src.1"))).EnsureSuccessStatusCode();

        var fallback = await app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, sp => sp.GetRequiredService<IMailTemplateRenderer>().ResolveAsync("Copy.1", "es", Ct));

        fallback.Subject.ShouldBe("Hallo");
    }

    [Fact]
    public async Task A_description_over_1000_characters_is_a_validation_error() =>
        (await CreateAsync(Admin, new("Long.1", "Long", new string('d', 1001)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task A_draft_campaign_of_another_tenant_does_not_block_the_delete()
    {
        var other = await app.CreateTenantAdminAsync();
        var tenantB = app.As(other.UserId, other.TenantId);
        (await CreateAsync(Admin, new("Same.1", "Same", null))).EnsureSuccessStatusCode();
        (await CreateAsync(tenantB, new("Same.1", "Same", null))).EnsureSuccessStatusCode();
        (await tenantB.PutAsJsonAsync("/api/v1/mail/templates/Same.1/en", new SaveMailTemplateRequest("Hi", "<p>b</p>"), Ct)).EnsureSuccessStatusCode();
        (await tenantB.PostAsJsonAsync("/api/v1/mail/campaigns", new SaveMailCampaignRequest("B", "Same.1", new(RecipientSourceKind.Manual, UserIds: [other.UserId])), Ct)).EnsureSuccessStatusCode();

        (await Admin.DeleteAsync("/api/v1/mail/templates/Same.1", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await tenantB.DeleteAsync("/api/v1/mail/templates/Same.1", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Other_tenants_do_not_see_the_template()
    {
        (await CreateAsync(Admin, new("Mine.1", "Mine", null))).EnsureSuccessStatusCode();
        var other = await app.CreateTenantAdminAsync();
        var tenantB = app.As(other.UserId, other.TenantId);
        (await CreateAsync(tenantB, new("Theirs.1", "Theirs", null))).EnsureSuccessStatusCode();

        (await tenantB.GetFromJsonAsync<MailTemplateSummaryDto[]>("/api/v1/mail/templates", Ct))!.Select(t => t.Name).ShouldSatisfyAllConditions(
            names => names.ShouldContain("Theirs.1"), names => names.ShouldNotContain("Mine.1"));
        (await tenantB.GetAsync("/api/v1/mail/templates/Mine.1/en", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await tenantB.DeleteAsync("/api/v1/mail/templates/Mine.1", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.GetAsync("/api/v1/mail/templates/Mine.1/en", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Another_tenant_can_neither_render_preview_nor_test_send_the_template()
    {
        (await CreateAsync(Admin, new("Secret.1", "Secret", null))).EnsureSuccessStatusCode();
        (await SaveAsync("Secret.1", "en", "Top secret", "<p>classified</p>")).EnsureSuccessStatusCode();
        var other = await app.CreateTenantAdminAsync();
        var tenantB = app.As(other.UserId, other.TenantId);

        (await tenantB.PostAsJsonAsync("/api/v1/mail/templates/Secret.1/en/preview", new SaveMailTemplateRequest("S", "B"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await tenantB.PostAsync("/api/v1/mail/templates/Secret.1/en/test", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await Should.ThrowAsync<ArgumentException>(() => app.AsActorAsync(other.UserId, other.TenantId, sp =>
            sp.GetRequiredService<IMailTemplateRenderer>().RenderAsync("Secret.1", MailRecipientModel.Sample, "en", Ct)));
    }

    [Fact]
    public async Task The_test_mail_of_a_custom_template_links_the_real_unsubscribe_page()
    {
        (await CreateAsync(Admin, new("Tested.1", "Tested", null))).EnsureSuccessStatusCode();
        (await SaveAsync("Tested.1", "en", "Subject", "<p>body</p>")).EnsureSuccessStatusCode();

        (await Admin.PostAsync("/api/v1/mail/templates/Tested.1/en/test", null, Ct)).EnsureSuccessStatusCode();

        var html = (await app.InDbAsync(db => db.Set<OutgoingMail>().Where(m => m.TemplateName == "Tested.1").Select(m => m.HtmlBody).SingleAsync(Ct)));
        html.ShouldContain("https://app.test/api/v1/mail/unsubscribe?token=");
        html.ShouldNotContain("app.example.com/unsubscribe");
    }

    [Fact]
    public async Task Global_needs_the_system_organisation()
    {
        var other = await app.CreateTenantAdminAsync();

        (await CreateAsync(app.As(other.UserId, other.TenantId), new("Everyone.1", "Everyone", null, Global: true))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await CreateAsync(Admin, new("Everyone.1", "Everyone", null, Global: true))).EnsureSuccessStatusCode();
        (await SaveAsync("Everyone.1", "en", "Hi", "<p>all</p>")).EnsureSuccessStatusCode();
        var tenantB = app.As(other.UserId, other.TenantId);
        (await tenantB.GetFromJsonAsync<MailTemplateDto>("/api/v1/mail/templates/Everyone.1/en", Ct))!.Subject.ShouldBe("Hi");
        (await tenantB.PutAsJsonAsync("/api/v1/mail/templates/Everyone.1/en", new SaveMailTemplateRequest("Mine", "x"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await tenantB.DeleteAsync("/api/v1/mail/templates/Everyone.1", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_removes_the_content()
    {
        (await CreateAsync(Admin, new("Gone.1", "Gone", null))).EnsureSuccessStatusCode();
        (await SaveAsync("Gone.1", "en", "Subject", "<p>body</p>")).EnsureSuccessStatusCode();

        (await Admin.DeleteAsync("/api/v1/mail/templates/Gone.1", Ct)).EnsureSuccessStatusCode();
        (await CreateAsync(Admin, new("Gone.1", "Gone", null))).EnsureSuccessStatusCode();

        (await Admin.GetFromJsonAsync<MailTemplateDto>("/api/v1/mail/templates/Gone.1/en", Ct))!.ShouldSatisfyAllConditions(
            t => t.Subject.ShouldBeEmpty(), t => t.Body.ShouldBeEmpty(), t => t.IsOverridden.ShouldBeFalse());
        (await app.InDbAsync(db => db.Set<MailTemplateOverride>().CountAsync(o => o.Name == "Gone.1", Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Registered_templates_cannot_be_deleted() =>
        (await Admin.DeleteAsync("/api/v1/mail/templates/Identity.Welcome", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Copy_from_copies_all_cultures()
    {
        (await CreateAsync(Admin, new("Copy.1", "Copy", null, CopyFrom: "Identity.Welcome"))).EnsureSuccessStatusCode();

        var expected = app.App.Services.GetRequiredService<IMailTemplateDefinitionManager>().Find("Identity.Welcome")!.Defaults.Keys;
        var copied = await app.InDbAsync(db => db.Set<MailTemplateOverride>().Where(o => o.Name == "Copy.1").Select(o => o.Culture).ToListAsync(Ct));
        copied.ShouldBe(expected, ignoreOrder: true);
        (await Admin.GetFromJsonAsync<MailTemplateDto>("/api/v1/mail/templates/Copy.1/de", Ct))!.Body.ShouldContain("{{");
    }

    // the assistant gets the template's page with the result of a save ([EntityPage]) and opens it
    [Fact]
    public void Saving_a_template_links_to_its_page() =>
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<Coworkee.Contracts.EntityPageAttribute>(typeof(SaveMailTemplate))!.Template.ShouldBe("/admin/mail/templates/{Name}/{Culture}");
}
