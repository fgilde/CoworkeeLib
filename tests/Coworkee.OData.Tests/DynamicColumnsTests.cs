using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.OData.Transfer;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.OData.Tests;

/// <summary>Columns of <see cref="IODataDynamicColumns"/>: one per entry of a JSON column in exports and imports.</summary>
public sealed class DynamicColumnsTests(ODataApp app) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await app.InDbAsync(_setup.TenantId, async db =>
        {
            db.Add(new Ticket { Title = "Show", Seats = 3, Extras = """{"Extra":5}""", TenantId = _setup.TenantId });
            return await db.SaveChangesAsync();
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Dynamic_columns_follow_the_entity_columns_and_replace_the_declared_one()
    {
        var lines = (await Admin.GetStringAsync("/api/v1/data/Tickets/export?format=csv", Ct)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        // CsvFile writes semicolons
        var header = lines[0].Split(';');
        header[^1].ShouldBe("Extra");
        header.ShouldContain("Seats");
        header.ShouldNotContain("Extras");
        lines[1].Split(';')[^1].ShouldBe("5");

        var chosen = (await Admin.GetStringAsync("/api/v1/data/Tickets/export?format=csv&columns=" + Uri.EscapeDataString("Extra:Shown,Title"), Ct))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        chosen.ShouldBe(["Shown;Title", "5;Show"]);
    }

    [Fact]
    public async Task An_import_fills_the_member_from_dynamic_columns()
    {
        var target = await Admin.GetFromJsonAsync<ImportTargetDto>("/api/v1/data/Tickets/import", Json, Ct);
        var extra = target!.Fields.Single(f => f.Name == "Extra");
        (extra.Label, extra.Type, extra.Required, extra.KeyOnly).ShouldBe(("Extra value", "Decimal", false, false));

        var sheet = await UploadAsync("Title;Extra value\r\nGala;5\r\nBad;abc\r\n");
        sheet.Columns.Select(c => c.SuggestedField).ShouldBe(["Title", "Extra"]);
        var job = await PostAsync<DataTransferJobDto>($"/api/v1/data/imports/{sheet.JobId}/start", new ImportSettings(["Title", "Extra"]));

        (job.Created, job.Failed).ShouldBe((1, 1));
        var gala = await app.InDbAsync(_setup.TenantId, db => db.Set<Ticket>().SingleAsync(t => t.Title == "Gala", Ct));
        JsonNode.DeepEquals(JsonNode.Parse(gala.Extras!), JsonNode.Parse("""{"Extra":5}""")).ShouldBeTrue(gala.Extras);
        var errors = Encoding.UTF8.GetString(await Admin.GetByteArrayAsync($"/api/v1/data/jobs/{job.Id}/file", Ct));
        errors.ShouldContain("Extra value: ");
    }

    [Fact]
    public async Task An_empty_cell_clears_and_a_missing_column_keeps_the_value()
    {
        var sheet = await UploadAsync("Title;Seats;Extra value\r\nShow;4;\r\n");
        var job = await PostAsync<DataTransferJobDto>($"/api/v1/data/imports/{sheet.JobId}/start", new ImportSettings(["Title", "Seats", "Extra"], ImportMode.Update, "Title"));

        (job.Updated, job.Failed).ShouldBe((1, 0));
        var show = await app.InDbAsync(_setup.TenantId, db => db.Set<Ticket>().SingleAsync(t => t.Title == "Show", Ct));
        (show.Seats, show.Extras).ShouldBe((4, null));

        await app.InDbAsync(_setup.TenantId, async db =>
        {
            (await db.Set<Ticket>().SingleAsync(t => t.Title == "Show", Ct)).Extras = """{"Extra":7}""";
            return await db.SaveChangesAsync(Ct);
        });
        sheet = await UploadAsync("Title;Seats\r\nShow;5\r\n");
        await PostAsync<DataTransferJobDto>($"/api/v1/data/imports/{sheet.JobId}/start", new ImportSettings(["Title", "Seats"], ImportMode.Update, "Title"));
        (await app.InDbAsync(_setup.TenantId, db => db.Set<Ticket>().SingleAsync(t => t.Title == "Show", Ct))).Extras.ShouldBe("""{"Extra":7}""");
    }

    [Fact]
    public async Task A_dynamic_column_named_like_a_regular_one_is_skipped()
    {
        var header = (await Admin.GetStringAsync("/api/v1/data/Tickets/export?format=csv", Ct)).Split("\r\n")[0].Split(';');
        header.Count(h => h == "Title").ShouldBe(1);

        var target = await Admin.GetFromJsonAsync<ImportTargetDto>("/api/v1/data/Tickets/import", Json, Ct);
        target!.Fields.Where(f => f.Name == "Title").ShouldHaveSingleItem().Type.ShouldBe("String");
        (await Admin.GetStringAsync("/api/v1/data/Tickets/export?format=csv&columns=Title", Ct)).ShouldStartWith("Title\r\nShow");
    }

    private async Task<ImportSheetDto> UploadAsync(string csv)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "tickets.csv" } };
        var response = await Admin.PostAsync("/api/v1/data/Tickets/import/file", form, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ImportSheetDto>(Json, Ct))!;
    }

    private async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await Admin.PostAsJsonAsync(url, body, Json, Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }
}

/// <summary>A row with values in a JSON column, exported and imported one column per value (<see cref="TicketExtras"/>).</summary>
public sealed class Ticket : AuditedEntity, IMultiTenant
{
    public required string Title { get; set; }

    public int Seats { get; set; }

    public string? Extras { get; set; }

    public Guid TenantId { get; set; }
}

public sealed record TicketRow(string Title, int Seats = 0, JsonObject? Extras = null);

public sealed record SaveTicketCommand(Guid? Id, TicketRow Row) : ICommand<Result<Guid>>;

internal sealed class SaveTicketHandler(GadgetDbContext db, ICurrentUser user) : IHandler<SaveTicketCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(SaveTicketCommand request, CancellationToken cancellationToken)
    {
        var ticket = request.Id is { } id
            ? await db.Set<Ticket>().SingleAsync(t => t.Id == id, cancellationToken)
            : db.Add(new Ticket { Title = request.Row.Title, TenantId = user.TenantId!.Value }).Entity;
        (ticket.Title, ticket.Seats) = (request.Row.Title, request.Row.Seats);
        var extras = ticket.Extras is null ? new JsonObject() : JsonNode.Parse(ticket.Extras)!.AsObject();
        foreach (var (key, value) in request.Row.Extras ?? [])
        {
            if (value is null)
            {
                extras.Remove(key);
            }
            else
            {
                extras[key] = value.DeepClone();
            }
        }

        ticket.Extras = extras.Count == 0 ? null : extras.ToJsonString();
        return ticket.Id;
    }
}

/// <summary>"Extra" from the JSON column; "Title" is named like a property and left out.</summary>
internal sealed class TicketExtras : IODataDynamicColumns
{
    public Type EntityType => typeof(Ticket);

    public IReadOnlyList<string> Replaces { get; } = [nameof(Ticket.Extras)];

    public Task<IReadOnlyList<ODataDynamicColumn>> ColumnsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ODataDynamicColumn>>(
    [
        new("Extra", "Extra value", typeof(decimal?), ticket => Value((Ticket)ticket, "Extra")?.GetValue<decimal>(), nameof(TicketRow.Extras),
            value => value is decimal number ? (JsonValue.Create(number), null) : (null, null)),
        new("Title", "Title", typeof(string), ticket => "dynamic", nameof(TicketRow.Extras), value => (JsonValue.Create(value?.ToString()), null)),
    ]);

    private static JsonNode? Value(Ticket ticket, string key) => ticket.Extras is null ? null : JsonNode.Parse(ticket.Extras)?[key];
}
