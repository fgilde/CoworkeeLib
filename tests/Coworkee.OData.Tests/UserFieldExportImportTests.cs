using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ClosedXML.Excel;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.OData.Tests;

/// <summary>One export and import column per user field: readable cells that read back to the stored values, checked like an admin's input.</summary>
public sealed class UserFieldExportImportTests(ODataApp app) : IAsyncLifetime
{
    private const string Original =
        """{"company":"Acme","seats":12.5,"since":"2024-02-01","vip":true,"plan":"Gold","homeCountry":"DE","terms":{"accepted":true,"at":"2026-12-13T10:15:30Z","version":2}}""";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly string[] FieldKeys = ["company", "seats", "since", "vip", "plan", "homeCountry", "terms"];

    private SetupResultDto _setup = null!;
    private Guid _eve;

    public async ValueTask InitializeAsync()
    {
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        new UserFieldsBuilder(Code)
            .Text("company", "Company")
            .Number("seats", "Seats")
            .Date("since", "Since")
            .Boolean("vip", "VIP")
            .Choice("plan", "Plan", "Gold", "Silver")
            .Country("homeCountry", "Home country")
            .Consent("terms", "Terms", version: 2)
            .BuiltIn(BuiltInUserFields.Country).Type(UserFieldType.Country);
        await ClearCacheAsync();
        _setup = await app.SetupAsync();
        _eve = await app.InDbAsync(_setup.TenantId, async db =>
        {
            var user = new User
            {
                TenantId = _setup.TenantId, UserName = "eve@acme.test", NormalizedUserName = "EVE@ACME.TEST", Email = "eve@acme.test",
                NormalizedEmail = "EVE@ACME.TEST", FirstName = "Eve", Properties = Original,
            };
            db.Add(user);
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
    }

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        await ClearCacheAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private Task ClearCacheAsync() => app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct).AsTask();

    private const string Eve = "&$filter=" + "Email eq 'eve@acme.test'";

    [Fact]
    public async Task An_export_has_one_readable_column_per_field_and_reads_back()
    {
        var header = (await Admin.GetStringAsync("/api/v1/data/Users/export?format=csv" + Eve, Ct)).Split("\r\n")[0].Split(',');
        header.ShouldNotContain("Properties");
        header[^FieldKeys.Length..].Order(StringComparer.Ordinal).ShouldBe(FieldKeys.Order(StringComparer.Ordinal));
        header.Count(h => h.Equals(BuiltInUserFields.Country, StringComparison.OrdinalIgnoreCase)).ShouldBe(1);

        var xlsx = await Admin.GetByteArrayAsync("/api/v1/data/Users/export?format=xlsx" + Eve, Ct);
        using (var workbook = new XLWorkbook(new MemoryStream(xlsx)))
        {
            var sheet = workbook.Worksheets.First();
            IXLCell Cell(string key) => sheet.Row(2).Cell(sheet.Row(1).CellsUsed().Single(c => c.GetString() == key).Address.ColumnNumber);
            Cell("company").GetString().ShouldBe("Acme");
            (Cell("seats").DataType, Cell("seats").GetDouble()).ShouldBe((XLDataType.Number, 12.5));
            (Cell("since").DataType, Cell("since").GetDateTime()).ShouldBe((XLDataType.DateTime, new DateTime(2024, 2, 1)));
            (Cell("vip").DataType, Cell("vip").GetBoolean()).ShouldBe((XLDataType.Boolean, true));
            Cell("plan").GetString().ShouldBe("Gold");
            Cell("homeCountry").GetString().ShouldBe("DE");
            Cell("terms").GetString().ShouldBe("Accepted on 2026-12-13 10:15:30 UTC, version 2");
        }

        var csv = await Admin.GetStringAsync("/api/v1/data/Users/export?format=csv" + Eve, Ct);
        csv.ShouldContain("2024-02-01");
        csv.ShouldContain("\"Accepted on 2026-12-13 10:15:30 UTC, version 2\"");

        foreach (var (file, name) in new[] { (xlsx, "users.xlsx"), (Encoding.UTF8.GetBytes(csv), "users.csv") })
        {
            await SetStoredAsync(null);
            var job = await ImportAsync(file, name);
            (job.Updated, job.Failed).ShouldBe((1, 0), name);
            JsonNode.DeepEquals(JsonNode.Parse((await StoredAsync())!), JsonNode.Parse(Original)).ShouldBeTrue($"{name}: {await StoredAsync()}");
        }
    }

    [Fact]
    public async Task The_table_export_heads_fields_with_their_labels()
    {
        var csv = await Admin.GetStringAsync("/api/v1/data/Users/export?format=csv&columns=" + Uri.EscapeDataString("Email:Email,company:Company") + Eve, Ct);

        csv.Split("\r\n")[0].ShouldBe("Email,Company");
        var sheet = await UploadAsync(Encoding.UTF8.GetBytes(csv.Replace("Acme", "Initech", StringComparison.Ordinal)), "users.csv");
        sheet.Columns.Select(c => c.SuggestedField).ShouldBe(["Email", "company"]);
        (await StartAsync(sheet, ["Email", "company"])).Updated.ShouldBe(1);
        UserFieldValues.Parse(await StoredAsync())["company"]!.GetValue<string>().ShouldBe("Initech");
    }

    [Fact]
    public async Task Imported_cells_are_checked_like_admin_input()
    {
        var sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;seats;plan;homeCountry\r\neve@acme.test;abc;;\r\neve@acme.test;;Iron;\r\neve@acme.test;;;Atlantis\r\n"), "users.csv");
        var preview = await PostAsync<ImportPreviewDto>($"/api/v1/data/imports/{sheet.JobId}/preview", Settings(["Email", "seats", "plan", "homeCountry"]));

        preview.Invalid.Select(r => r.Row).ShouldBe([2, 3, 4]);
        preview.Invalid[0].Errors.ShouldContain(e => e.StartsWith("Seats: ", StringComparison.Ordinal));
        preview.Invalid[1].Errors.ShouldContain(e => e.Contains("Choose one of the offered values for Plan.", StringComparison.Ordinal));
        preview.Invalid[2].Errors.ShouldContain(e => e.Contains("Choose a country for Home country.", StringComparison.Ordinal));

        sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;homeCountry\r\neve@acme.test;Germany\r\n"), "users.csv");
        (await StartAsync(sheet, ["Email", "homeCountry"])).Updated.ShouldBe(1);
        UserFieldValues.Parse(await StoredAsync())["homeCountry"]!.GetValue<string>().ShouldBe("DE");

        await SetStoredAsync(null);
        sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;homeCountry\r\neve@acme.test;Deutschland\r\n"), "users.csv");
        (await StartAsync(sheet, ["Email", "homeCountry"], "de-DE")).Updated.ShouldBe(1);
        UserFieldValues.Parse(await StoredAsync())["homeCountry"]!.GetValue<string>().ShouldBe("DE");
    }

    [Fact]
    public async Task An_import_restores_recorded_consents_and_refuses_invented_ones()
    {
        await SetStoredAsync(null);
        var tomorrow = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var sheet = await UploadAsync(Encoding.UTF8.GetBytes(
            $"Email;terms\r\neve@acme.test;yes\r\neve@acme.test;Accepted on {tomorrow} UTC, version 1\r\neve@acme.test;Accepted on 2026-12-01 08:00 UTC, version 3\r\n"), "users.csv");
        var preview = await PostAsync<ImportPreviewDto>($"/api/v1/data/imports/{sheet.JobId}/preview", Settings(["Email", "terms"]));
        preview.Invalid.Select(r => r.Row).ShouldBe([2, 3, 4]);
        preview.Invalid.ShouldAllBe(r => r.Errors.Any(e => e.Contains(UserFieldRules.ConsentImportMessage)));

        sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;terms\r\neve@acme.test;Accepted on 2026-12-01 08:00 UTC, version 1\r\n"), "users.csv");
        (await StartAsync(sheet, ["Email", "terms"])).Updated.ShouldBe(1);
        JsonNode.DeepEquals(UserFieldValues.Parse(await StoredAsync())["terms"], JsonNode.Parse("""{"accepted":true,"at":"2026-12-01T08:00:00Z","version":1}""")).ShouldBeTrue();
        (await app.InDbAsync(null, db => db.Set<AuditEntry>().AnyAsync(a => a.EntityId == _eve.ToString() && a.ActorId == _setup.AdminUserId, Ct))).ShouldBeTrue();

        // an empty cell keeps the consent
        sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;terms;company\r\neve@acme.test;;Acme\r\n"), "users.csv");
        (await StartAsync(sheet, ["Email", "terms", "company"])).Updated.ShouldBe(1);
        UserFieldValues.Parse(await StoredAsync())["terms"]!["version"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task Empty_cells_clear_and_missing_columns_keep_values()
    {
        var sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;company\r\neve@acme.test;\r\n"), "users.csv");

        (await StartAsync(sheet, ["Email", "company"])).Updated.ShouldBe(1);

        var stored = UserFieldValues.Parse(await StoredAsync());
        stored.ContainsKey("company").ShouldBeFalse();
        stored["vip"]!.GetValue<bool>().ShouldBeTrue();
        stored["terms"].ShouldNotBeNull();
    }

    [Fact]
    public async Task Archived_fields_are_not_exported_and_keep_their_values()
    {
        var created = await Admin.PostAsJsonAsync("/api/v1/identity/user-fields", new UserFieldRequest(
            "badge", "Badge", UserFieldType.Text, null, null, false, null, null, null, null, UserFieldRegistration.Hidden, UserFieldStep.Profile,
            UserFieldProfile.Editable, false, null, null), Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.OK, await created.Content.ReadAsStringAsync(Ct));
        await SetStoredAsync("""{"badge":"B-1","company":"Acme"}""");
        (await Admin.GetStringAsync("/api/v1/data/Users/export?format=csv" + Eve, Ct)).Split("\r\n")[0].Split(',').ShouldContain("badge");

        (await Admin.PostAsync("/api/v1/identity/user-fields/badge/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Admin.GetStringAsync("/api/v1/data/Users/export?format=csv" + Eve, Ct)).Split("\r\n")[0].Split(',').ShouldNotContain("badge");
        var sheet = await UploadAsync(Encoding.UTF8.GetBytes("Email;company\r\neve@acme.test;Initech\r\n"), "users.csv");
        (await StartAsync(sheet, ["Email", "company"])).Updated.ShouldBe(1);
        (await StoredAsync()).ShouldBe("""{"badge":"B-1","company":"Initech"}""");
    }

    private static ImportSettings Settings(IReadOnlyList<string?> columns, string? culture = null) => new(columns, ImportMode.Update, "Email", Culture: culture);

    // the culture of the CSV export: invariant numbers
    private async Task<DataTransferJobDto> ImportAsync(byte[] file, string name)
    {
        var sheet = await UploadAsync(file, name);
        return await PostAsync<DataTransferJobDto>($"/api/v1/data/imports/{sheet.JobId}/start", Settings([.. sheet.Columns.Select(c => c.SuggestedField)], "en-US"));
    }

    private Task<DataTransferJobDto> StartAsync(ImportSheetDto sheet, IReadOnlyList<string?> columns, string? culture = null) =>
        PostAsync<DataTransferJobDto>($"/api/v1/data/imports/{sheet.JobId}/start", Settings(columns, culture));

    private async Task<ImportSheetDto> UploadAsync(byte[] content, string name)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        var response = await Admin.PostAsync("/api/v1/data/Users/import/file", form, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportSheetDto>(Json, Ct))!;
    }

    private async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await Admin.PostAsJsonAsync(url, body, Json, Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private Task<string?> StoredAsync() =>
        app.InDbAsync(null, db => db.Set<User>().IgnoreQueryFilters().Where(u => u.Id == _eve).Select(u => u.Properties).SingleAsync(Ct));

    private Task SetStoredAsync(string? json) => app.InDbAsync(null, async db =>
    {
        var user = await db.Set<User>().IgnoreQueryFilters().SingleAsync(u => u.Id == _eve, Ct);
        user.Properties = json;
        return await db.SaveChangesAsync(Ct);
    });
}
