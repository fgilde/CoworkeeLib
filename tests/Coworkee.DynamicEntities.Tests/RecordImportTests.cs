using System.Net;
using System.Net.Http.Json;
using System.Text;
using ClosedXML.Excel;
using Coworkee.Application.Messaging;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Records;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The import of the library on a set of records: its rows become the commands of the records.</summary>
public sealed class RecordImportTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        // the import job runs where it is queued, as the user who queued it
        _host = await DynamicHost.StartAsync(app, _setup, configure: builder =>
        {
            builder.Services.AddSingleton<InlineJobs.Root>();
            builder.Services.AddScoped<IBackgroundJobs, InlineJobs>();
        });
        await _host.PublishedAsync("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text) with { Required = RequiredMode.Block, Unique = true },
            Property(2, "Volume", DynamicPropertyType.Number) with { Min = 0 },
            Property(3, "Total", DynamicPropertyType.Number) with { Formula = "{Volume} * 2" },
            Property(4, "Note", DynamicPropertyType.Text)));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task The_import_wizard_creates_and_updates_records_through_the_commands()
    {
        var existing = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", 1), ("Note", "kept"));
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Moves");
        object?[][] rows = [["Id", "Number", "Volume"], [existing.Id.ToString(), "M-1", 7], [null, "M-2", 3], [null, "M-3", 4.5], [null, "M-4", -1], [null, "M-2", 9]];
        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                sheet.Cell(r + 1, c + 1).Value = rows[r][c] switch { null => Blank.Value, string text => text, var number => Convert.ToDouble(number, System.Globalization.CultureInfo.InvariantCulture) };
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        using var form = new MultipartFormDataContent { { new ByteArrayContent(stream.ToArray()), "file", "moves.xlsx" } };
        var uploaded = await OkAsync<ImportSheetDto>(await _host.Admin.PostAsync("/api/v1/data/Moves/import/file", form, Ct));
        uploaded.Columns.Select(c => c.SuggestedField).ShouldBe(["Id", "Number", "Volume"]);

        var job = await OkAsync<DataTransferJobDto>(await _host.Admin.PostAsJsonAsync(
            $"/api/v1/data/imports/{uploaded.JobId}/start", new ImportSettings(["Id", "Number", "Volume"], ImportMode.Upsert, "Id"), Json, Ct));

        job.Status.ShouldBe(DataTransferStatus.Completed);
        (job.Created, job.Updated, job.Failed).ShouldBe((2, 1, 2));
        // each row went through its command: an audit entry per record that was written (the first one is the record made above)
        (await app.AuditAsync("Move")).Count.ShouldBe(1 + 3);
        var updated = (await _host.RowAsync("Move", existing.Id))!;
        (updated.GetValue("Volume"), updated.GetValue("Note"), updated.SchemaVersion).ShouldBe((7m, "kept", 1));
        (await _host.CountAsync("Moves")).ShouldBe(3);
        var created = (await _host.JsonAsync("/odata/Moves?$filter=Number eq 'M-3'")).GetProperty("value")[0];
        (created.GetProperty("Volume").GetDecimal(), created.GetProperty("SchemaVersion").GetInt32(), created.GetProperty("TenantId").GetGuid()).ShouldBe((4.5m, 1, _setup.TenantId));
        // an imported row is computed like a save: Total = {Volume} * 2, for the created and the updated record
        (created.GetProperty("Total").GetDecimal(), updated.GetValue("Total")).ShouldBe((9m, (object?)14m));

        // the rows that were refused are reported each with its reason, and stop no other row
        var errors = Encoding.UTF8.GetString(await _host.Admin.GetByteArrayAsync($"/api/v1/data/jobs/{job.Id}/file", Ct));
        var lines = errors.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines.Length.ShouldBe(3);
        lines[1].ShouldContain("M-4");
        lines[1].ShouldContain("Volume: The value is outside the allowed range.");
        lines[2].ShouldContain("Number: Another record has this value already.");
    }

    [Fact]
    public async Task An_import_needs_the_import_permission_beside_the_one_of_the_command()
    {
        var creator = await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"));
        var importer = await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Import("Move"));
        var import = _host.Services.GetRequiredService<Coworkee.OData.ODataEntityRegistry>().FindImport("Moves")!;
        var row = _host.Runtime.Current.Find("Move")!.New();
        row.SetValue("Number", "M-1");

        async Task<Result> SendAsync(Guid user)
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user, _setup.TenantId));
            await using var scope = _host.Services.CreateAsyncScope();
            return await Coworkee.OData.Transfer.ODataImportRegistration.SendAsync(scope.ServiceProvider.GetRequiredService<IDispatcher>(), import.Create(row), Ct);
        }

        (await SendAsync(creator)).Error!.Kind.ShouldBe(ErrorKind.Forbidden);
        (await SendAsync(importer)).IsSuccess.ShouldBeTrue();
        // what the import made it can take back
        import.Delete.ShouldNotBeNull();
        (await _host.CountAsync("Moves")).ShouldBe(1);
    }

    /// <summary>Runs a job right away, as the job server would: in its own scope, as the user who queued it.</summary>
    private sealed class InlineJobs(ICurrentUser user, InlineJobs.Root root) : IBackgroundJobs
    {
        public string Enqueue<TJob, TArgs>(TArgs args, string queue = "default")
            where TJob : IBackgroundJob<TArgs>
        {
            new JobRunner<TJob, TArgs>(root.Services).RunAsync(new JobEnvelope<TArgs>(args, user.UserId, user.TenantId), CancellationToken.None).GetAwaiter().GetResult();
            return Guid.NewGuid().ToString();
        }

        public string Schedule<TJob, TArgs>(TArgs args, TimeSpan delay, string queue = "default")
            where TJob : IBackgroundJob<TArgs> => Enqueue<TJob, TArgs>(args, queue);

        public sealed record Root(IServiceProvider Services);
    }
}
