using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Backup;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Backup.Tests;

public sealed class BackupTests(BackupApp app) : BackupTestsBase(app);

/// <summary>The backups of a SQL Server database; a backup of the other engine is refused at the restore.</summary>
public sealed class SqlServerBackupTests(SqlServerBackupApp app, BackupApp postgres) : BackupTestsBase(app), IClassFixture<SqlServerBackupApp>
{
    [Fact]
    public async Task A_backup_of_postgres_is_refused_on_sql_server()
    {
        var other = await postgres.SetupAsync();
        var postgresAdmin = postgres.As(other.AdminUserId, other.TenantId);
        var made = await (await postgresAdmin.PostAsync("/api/v1/backups", null, Ct)).Content.ReadFromJsonAsync<BackupDto>(Ct);
        var zip = await postgresAdmin.GetByteArrayAsync($"/api/v1/backups/{made!.Id}/download", Ct);

        var uploaded = await (await Admin.PostAsync("/api/v1/backups/upload?name=postgres", new ByteArrayContent(zip), Ct)).Content.ReadFromJsonAsync<BackupDto>(Ct);
        var restore = await Admin.PostAsync($"/api/v1/backups/{uploaded!.Id}/restore", null, Ct);

        restore.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await restore.Content.ReadAsStringAsync(Ct)).ShouldContain("The backup was made of a PostgreSQL database, this one is SQL Server.");
    }

    [Fact]
    public async Task A_restore_onto_an_emptied_database_moves_the_identities_past_the_restored_rows()
    {
        var role = await app.InDbAsync(db => db.Set<Coworkee.Identity.Domain.Role>().IgnoreQueryFilters().Select(r => r.Id).FirstAsync(Ct));
        await app.InDbAsync(db =>
        {
            db.AddRange(Enumerable.Range(0, 3).Select(i => new IdentityRoleClaim<Guid> { RoleId = role, ClaimType = "backup", ClaimValue = $"v{i}" }));
            return db.SaveChangesAsync(Ct);
        });
        var backup = await (await Admin.PostAsync("/api/v1/backups", null, Ct)).Content.ReadFromJsonAsync<BackupDto>(Ct);

        // as on a new database: no claims, and their identity starts over
        await app.InDbAsync(async db =>
        {
            var claims = db.Model.FindEntityType(typeof(IdentityRoleClaim<Guid>))!;
            var table = $"[{claims.GetSchema()}].[{claims.GetTableName()}]";
            var sql = $"DELETE FROM {table}; DBCC CHECKIDENT ('{table}', RESEED, 0)";
            return await db.Database.ExecuteSqlRawAsync(sql, Ct);
        });
        (await Admin.PostAsync($"/api/v1/backups/{backup!.Id}/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // a new row takes an identity after the restored ones
        await app.InDbAsync(db =>
        {
            db.Add(new IdentityRoleClaim<Guid> { RoleId = role, ClaimType = "backup", ClaimValue = "new" });
            return db.SaveChangesAsync(Ct);
        });
        (await app.InDbAsync(db => db.Set<IdentityRoleClaim<Guid>>().CountAsync(c => c.ClaimType == "backup", Ct))).ShouldBe(4);
    }
}

public abstract class BackupTestsBase(BackupApp app) : IAsyncLifetime
{
    private static readonly byte[] Data = [0, 1, 2, 254, 255];

    private static readonly DateTimeOffset At = new(2026, 12, 4, 10, 30, 15, TimeSpan.Zero);

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await app.InDbAsync(db =>
        {
            db.AddRange(new Note { Text = "first", Amount = 12.34m, At = At, Done = true, Count = 7, Data = Data }, new Note { Text = "second" });
            return db.SaveChangesAsync();
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_restore_brings_back_every_table_as_it_was()
    {
        var backup = await (await Admin.PostAsync("/api/v1/backups", null, Ct)).Content.ReadFromJsonAsync<BackupDto>(Ct);
        backup!.Tables.ShouldBeGreaterThan(1);
        await app.InDbAsync(async db =>
        {
            db.RemoveRange(await db.Set<Note>().Where(n => n.Text == "first").ToListAsync(Ct));
            (await db.Set<Note>().SingleAsync(n => n.Text == "second", Ct)).Text = "changed";
            db.Add(new Note { Text = "later" });
            return await db.SaveChangesAsync(Ct);
        });

        (await Admin.PostAsync($"/api/v1/backups/{backup.Id}/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var texts = await app.InDbAsync(db => db.Set<Note>().OrderBy(n => n.Text).Select(n => n.Text).ToListAsync(Ct));
        texts.ShouldBe(["first", "second"]);
        var first = await app.InDbAsync(db => db.Set<Note>().SingleAsync(n => n.Text == "first", Ct));
        (first.Amount, first.At, first.Done, first.Count).ShouldBe((12.34m, At, true, 7));
        first.Data.ShouldBe(Data);
        (await app.InDbAsync(db => db.Set<Note>().SingleAsync(n => n.Text == "second", Ct))).ShouldSatisfyAllConditions(n => n.Count.ShouldBeNull(), n => n.Data.ShouldBeNull());
        (await Admin.GetFromJsonAsync<List<BackupDto>>("/api/v1/backups", Ct))!.Single().Id.ShouldBe(backup.Id);
    }

    [Fact]
    public async Task Backups_download_as_zip_and_can_be_deleted()
    {
        var backup = await (await Admin.PostAsync("/api/v1/backups", null, Ct)).Content.ReadFromJsonAsync<BackupDto>(Ct);

        var zip = await Admin.GetByteArrayAsync($"/api/v1/backups/{backup!.Id}/download", Ct);
        zip.Take(2).ShouldBe("PK"u8.ToArray());
        zip.Length.ShouldBe((int)backup.Size);

        (await Admin.DeleteAsync($"/api/v1/backups/{backup.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Admin.GetFromJsonAsync<List<BackupDto>>("/api/v1/backups", Ct))!.ShouldBeEmpty();
        (await Admin.GetAsync($"/api/v1/backups/{backup.Id}/download", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_downloaded_backup_uploads_again_and_restores()
    {
        var made = await (await Admin.PostAsync("/api/v1/backups", null, Ct)).Content.ReadFromJsonAsync<BackupDto>(Ct);
        var zip = await Admin.GetByteArrayAsync($"/api/v1/backups/{made!.Id}/download", Ct);
        await Admin.DeleteAsync($"/api/v1/backups/{made.Id}", Ct);
        await app.InDbAsync(async db =>
        {
            db.Add(new Note { Text = "later" });
            return await db.SaveChangesAsync(Ct);
        });

        var response = await Admin.PostAsync("/api/v1/backups/upload?name=from-elsewhere", new ByteArrayContent(zip), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var uploaded = await response.Content.ReadFromJsonAsync<BackupDto>(Ct);
        uploaded!.Name.ShouldBe("from-elsewhere.zip");
        uploaded.Tables.ShouldBe(made.Tables);
        uploaded.Migration.ShouldBe(made.Migration);

        (await Admin.PostAsync($"/api/v1/backups/{uploaded.Id}/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await app.InDbAsync(db => db.Set<Note>().Select(n => n.Text).ToListAsync(Ct))).ShouldNotContain("later");
    }

    [Fact]
    public async Task An_upload_that_is_no_backup_is_refused()
    {
        (await Admin.PostAsync("/api/v1/backups/upload?name=notes.zip", new ByteArrayContent("hello"u8.ToArray()), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.GetFromJsonAsync<List<BackupDto>>("/api/v1/backups", Ct))!.ShouldBeEmpty();
    }
}
