using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Extraction;
using Coworkee.Contracts.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Extraction.Tests;

/// <summary>The import wizard takes a PDF: the AI reads its rows with the schema of the import, the column matcher, preview and import stay as they are.</summary>
public sealed class ImportTests(ExtractionApp app) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 a delivery list");
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await app.WithServicesAsync(null, _setup.TenantId, async services =>
        {
            var db = services.GetRequiredService<ExtractionTestDbContext>();
            db.AddRange(new Brand { Name = "Acme", TenantId = _setup.TenantId }, new Brand { Name = "Zebra", TenantId = _setup.TenantId });
            return await db.SaveChangesAsync();
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static object Rows(params object[] records) => new { values = new { records }, evidence = Array.Empty<object>(), continuesPrevious = false };

    [Fact]
    public async Task A_pdf_becomes_rows_headed_by_the_labels_that_the_wizard_maps_previews_and_imports()
    {
        var target = (await Admin.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Json, Ct))!.Single(t => t.EntitySet == "Parcels");
        target.DocumentExtensions!.ShouldContain(".pdf");
        target.DocumentExtensions!.ShouldContain(".png");

        app.Ai.Answer(Rows(
            new { Name = "Bolt", Weight = 2.5, DueOn = "2026-01-15", BrandId = "Acme" },
            new { Name = "Clamp", Weight = 1, DueOn = (string?)null, BrandId = "Zebra" },
            new { Name = "Crate", Weight = 4, DueOn = (string?)null, BrandId = "Nobody" }));

        var sheet = await UploadAsync("delivery.pdf", Pdf);

        sheet.RowCount.ShouldBe(3);
        sheet.Columns.Select(c => c.Header).ShouldBe(["Name", "Weight", "Due on", "Brand"]);
        sheet.Columns.Select(c => c.SuggestedField).ShouldBe(["Name", "Weight", "DueOn", "BrandId"]);
        var request = app.Ai.Requests.ShouldHaveSingleItem();
        request.Files.ShouldNotBeNull().ShouldHaveSingleItem().ContentType.ShouldBe("application/pdf"); // no text reader here: the AI reads the file
        request.Instructions.ShouldContain("Acme");

        var settings = new ImportSettings(["Name", "Weight", "DueOn", "BrandId"]);
        var preview = await PostAsync<ImportPreviewDto>($"/api/v1/data/imports/{sheet.JobId}/preview", settings);
        (preview.Total, preview.Valid, preview.Creates).ShouldBe((3, 2, 2));
        preview.Invalid.ShouldHaveSingleItem().Row.ShouldBe(4); // counted as in a sheet, the header is row 1

        var started = await PostAsync<DataTransferJobDto>($"/api/v1/data/imports/{sheet.JobId}/start", settings);
        await app.SettleAsync();
        var job = (await Admin.GetFromJsonAsync<DataTransferJobDto>($"/api/v1/data/jobs/{started.Id}", Json, Ct))!;
        (job.Status, job.Created, job.Failed).ShouldBe((DataTransferStatus.Completed, 2, 1));
        var parcels = await app.WithServicesAsync(null, _setup.TenantId, services =>
            services.GetRequiredService<ExtractionTestDbContext>().Set<Parcel>().Include(p => p.Brand).OrderBy(p => p.Name).ToListAsync(Ct));
        parcels.Select(p => (p.Name, p.Weight, p.DueOn, p.Brand!.Name)).ShouldBe([("Bolt", 2.5m, new DateOnly(2026, 1, 15), "Acme"), ("Clamp", 1m, null, "Zebra")]);
    }

    [Fact]
    public async Task A_pdf_needs_the_permission_to_extract_and_a_failed_extraction_is_a_validation_problem()
    {
        app.Ai.Fail("quota exceeded");
        var failed = await UploadResponseAsync(Admin, "delivery.pdf", Pdf);
        failed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await failed.Content.ReadAsStringAsync(Ct)).ShouldContain("quota exceeded");

        app.Ai.Available = false;
        var target = (await Admin.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Json, Ct))!.Single(t => t.EntitySet == "Parcels");
        target.DocumentExtensions.ShouldBeNull();
        (await UploadResponseAsync(Admin, "delivery.pdf", Pdf)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        app.Ai.Available = true;

        var importer = app.As(await CreateUserAsync("importer@acme.test", "Parcels.View"), _setup.TenantId);
        (await importer.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Json, Ct))!.Single(t => t.EntitySet == "Parcels").DocumentExtensions.ShouldBeNull();
        (await UploadResponseAsync(importer, "delivery.pdf", Pdf)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        app.Ai.Requests.Count.ShouldBe(1); // only the admin's first try reached the AI

        var extractor = app.As(await CreateUserAsync("extractor@acme.test", "Parcels.View", ExtractionPermissions.Run), _setup.TenantId);
        app.Ai.Answer(Rows(new { Name = "Bolt", Weight = 1, DueOn = (string?)null, BrandId = (string?)null }));
        (await UploadResponseAsync(extractor, "delivery.pdf", Pdf)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<ImportSheetDto> UploadAsync(string name, byte[] content)
    {
        var response = await UploadResponseAsync(Admin, name, content);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportSheetDto>(Json, Ct))!;
    }

    private static async Task<HttpResponseMessage> UploadResponseAsync(HttpClient client, string name, byte[] content)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        return await client.PostAsync("/api/v1/data/Parcels/import/file", form, Ct);
    }

    private async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await Admin.PostAsJsonAsync(url, body, Json, Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private async Task<Guid> CreateUserAsync(string email, params string[] permissions)
    {
        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Role {email}", null), Ct));
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return user.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }
}
