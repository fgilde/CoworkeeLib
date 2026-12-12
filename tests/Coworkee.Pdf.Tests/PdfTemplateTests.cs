using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Pdf.Tests;

/// <summary>The templates over the API: code templates, the tenant's overrides and own templates, permissions, tenants, previews and the realtime signal.</summary>
public sealed class PdfTemplateTests(PdfApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static SavePdfTemplateRequest Request(string body = "<h1>{{ number }}</h1>", PdfTemplateKind kind = PdfTemplateKind.Document) =>
        new("Invoice", kind, body, "<b>{{ number }}</b>", "<span class=\"pageNumber\"></span>", new PdfPageSettings(Landscape: true), """{ "number": "INV-7" }""");

    [Fact]
    public async Task Administrators_see_the_code_templates_and_every_signed_in_user_the_status()
    {
        var all = await Admin.GetFromJsonAsync<List<PdfTemplateSummaryDto>>("/api/v1/pdf/templates", Ct);
        all!.Select(t => (t.Key, t.Kind, t.IsCode, t.IsOverridden, t.EntitySet)).ShouldBe(
        [
            (InvoiceTemplates.Key, PdfTemplateKind.Document, true, false, null), (CorePdfTemplates.List, PdfTemplateKind.List, true, false, null),
            (CorePdfTemplates.Record, PdfTemplateKind.Document, true, false, DocumentSets.Any), (ParcelTemplates.Key, PdfTemplateKind.Document, true, false, "Parcels"),
        ], ignoreOrder: true);

        var user = app.As(await app.CreateUserAsync(_setup.TenantId), _setup.TenantId);
        (await user.GetAsync("/api/v1/pdf/templates", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await user.GetAsync($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await user.PutAsJsonAsync($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Request(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await user.DeleteAsync($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await user.PostAsJsonAsync("/api/v1/pdf/templates/preview", Request(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var status = await user.GetFromJsonAsync<PdfStatusDto>("/api/v1/pdf/status", Ct);
        status!.Available.ShouldBeTrue();
        status.ListTemplates.ShouldBe([new PdfTemplateOptionDto(CorePdfTemplates.List, "List")]);
        status.Formats.ShouldBe([Contracts.Data.ExportFileFormat.Pdf, Contracts.Data.ExportFileFormat.Docx, Contracts.Data.ExportFileFormat.Html]);
        (await app.App.GetTestClient().GetAsync("/api/v1/pdf/status", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_override_changes_the_code_template_for_its_tenant_only_and_a_reset_brings_the_default_back()
    {
        var other = await app.CreateTenantAdminAsync();
        var original = await Admin.GetFromJsonAsync<PdfTemplateDto>($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct);
        original!.IsOverridden.ShouldBeFalse();
        original.SampleData.ShouldContain("\"Ada & Co\"");
        original.Variables.Select(v => v.Name).ShouldBe(["number", "customer.name"]);

        // the kind of a code template stays: the app's code renders it with its own model
        (await Admin.PutAsJsonAsync($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Request("<h1>Rechnung {{ number }}</h1>", PdfTemplateKind.List), Ct)).EnsureSuccessStatusCode();

        var changed = await Admin.GetFromJsonAsync<PdfTemplateDto>($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct);
        (changed!.IsOverridden, changed.Kind, changed.Body, changed.Page.Landscape).ShouldBe((true, PdfTemplateKind.Document, "<h1>Rechnung {{ number }}</h1>", true));
        changed.SampleData.ShouldBe("""{ "number": "INV-7" }""");
        var theirs = await app.As(other.UserId, other.TenantId).GetFromJsonAsync<PdfTemplateDto>($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct);
        (theirs!.IsOverridden, theirs.Body).ShouldBe((false, original.Body));
        var html = await app.InScopeAsync(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId), async services =>
        {
            var templates = services.GetRequiredService<IPdfTemplateService>();
            return await templates.RenderHtmlAsync((await templates.ResolveAsync(InvoiceTemplates.Key, Ct))!.Content, new { number = "<7>" }, Ct);
        });
        html.Html.ShouldBe("<h1>Rechnung &lt;7&gt;</h1>");

        (await Admin.DeleteAsync($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct)).EnsureSuccessStatusCode();
        (await Admin.GetFromJsonAsync<PdfTemplateDto>($"/api/v1/pdf/templates/{InvoiceTemplates.Key}", Ct))!.Body.ShouldBe(original.Body);
    }

    [Fact]
    public async Task Created_list_templates_are_offered_to_exports_of_their_tenant_until_they_are_deleted()
    {
        var other = await app.CreateTenantAdminAsync();
        (await Admin.PutAsJsonAsync("/api/v1/pdf/templates/Sales.List", Request("<table>{{ for row in rows }}<tr></tr>{{ end }}</table>", PdfTemplateKind.List) with { DisplayName = "Sales list" }, Ct))
            .EnsureSuccessStatusCode();

        (await Admin.GetFromJsonAsync<PdfStatusDto>("/api/v1/pdf/status", Ct))!.ListTemplates.Select(t => t.Key).ShouldBe([CorePdfTemplates.List, "Sales.List"]);
        (await app.As(other.UserId, other.TenantId).GetFromJsonAsync<PdfStatusDto>("/api/v1/pdf/status", Ct))!.ListTemplates.Select(t => t.Key).ShouldBe([CorePdfTemplates.List]);
        (await app.As(other.UserId, other.TenantId).GetAsync("/api/v1/pdf/templates/Sales.List", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var summary = (await Admin.GetFromJsonAsync<List<PdfTemplateSummaryDto>>("/api/v1/pdf/templates", Ct))!.Single(t => t.Key == "Sales.List");
        (summary.IsCode, summary.IsOverridden, summary.Kind, summary.DisplayName).ShouldBe((false, false, PdfTemplateKind.List, "Sales list"));
        summary.ModifiedAt.ShouldNotBeNull();

        (await Admin.DeleteAsync("/api/v1/pdf/templates/Sales.List", Ct)).EnsureSuccessStatusCode();
        (await Admin.GetAsync("/api/v1/pdf/templates/Sales.List", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.DeleteAsync("/api/v1/pdf/templates/Sales.List", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("Sales List", "<p>ok</p>", null, 10)]
    [InlineData("Sales.List", "<p>{{ for x in rows }}</p>", null, 10)]
    [InlineData("Sales.List", "<p>ok</p>", "[1, 2]", 10)]
    [InlineData("Sales.List", "<p>ok</p>", "{ broken", 10)]
    [InlineData("Sales.List", "<p>ok</p>", null, 101)]
    [InlineData("Sales.List", "", null, 10)]
    public async Task Invalid_templates_are_refused(string key, string body, string? sample, double margin)
    {
        var request = new SavePdfTemplateRequest("Sales", PdfTemplateKind.List, body, Page: new PdfPageSettings(MarginTop: margin), SampleData: sample);

        (await Admin.PutAsJsonAsync($"/api/v1/pdf/templates/{Uri.EscapeDataString(key)}", request, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_preview_renders_the_test_data_with_gotenberg()
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/pdf/templates/preview", Request("<h1>Größe {{ number }}</h1>"), Ct);

        response.EnsureSuccessStatusCode();
        var file = (await response.Content.ReadFromJsonAsync<byte[]>(Ct))!;
        file.ShouldBePdf();
        var (width, height) = PdfFiles.Size(file);
        width.ShouldBeGreaterThan(height);
        (await Admin.PostAsJsonAsync("/api/v1/pdf/templates/preview", Request("{{ string.nope \"x\" }}"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_save_tells_every_signed_in_user_of_the_tenant_that_templates_changed()
    {
        var user = await app.CreateUserAsync(_setup.TenantId);
        var (connection, events) = await app.ConnectAsync(user, _setup.TenantId, PdfTopics.Changed);
        await using (connection)
        {
            (await Admin.PutAsJsonAsync("/api/v1/pdf/templates/Sales.List", Request(kind: PdfTemplateKind.List), Ct)).EnsureSuccessStatusCode();

            await Until(() => !events.IsEmpty);
            events.ShouldAllBe(e => e.Topic == PdfTopics.Changed);
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50, Ct);
        }

        condition().ShouldBeTrue();
    }

    // the assistant gets the template's page with the result of a save ([EntityPage]) and opens it
    [Fact]
    public void Saving_a_template_links_to_its_page() =>
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<Coworkee.Contracts.EntityPageAttribute>(typeof(SavePdfTemplateCommand))!.Template.ShouldBe("/admin/pdf/templates/{Key}");
}
