using Coworkee.Identity.ApiKeys;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Coworkee.Identity.Tests;

/// <summary>
/// Postgres refuses to add a required array column to a table with rows unless the column has a default (23502): the migration of 0.1.45
/// adding cw.ApiKeys.AllowedIpRanges and Origins failed on every database that had API keys. Every required array column has the default '{}'.
/// </summary>
public sealed class ArrayColumnDefaultTests(IdentityApp app) : IAsyncLifetime
{
    private static readonly string[] Added = [nameof(ApiKey.AllowedIpRanges), nameof(ApiKey.Origins)];

    public async ValueTask InitializeAsync() => await app.ResetAllAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_required_array_column_has_an_empty_default_on_Postgres()
    {
        Assert.SkipWhen(app.Provider != Contracts.Configuration.DatabaseProviders.Postgres, "Arrays are a Postgres column type.");
        var arrays = await app.InDbAsync(null, db => Task.FromResult(db.GetService<IDesignTimeModel>().Model.GetEntityTypes().SelectMany(t => t.GetDeclaredProperties())
            .Where(p => p.IsPrimitiveCollection && !p.IsNullable).Select(p => (Name: $"{p.DeclaringType.ClrType.Name}.{p.Name}", Default: p.GetDefaultValueSql())).ToList()));

        arrays.ShouldContain(a => a.Name == "ApiKey.AllowedIpRanges");
        arrays.Where(a => a.Default != "'{}'").Select(a => a.Name).ShouldBeEmpty();
    }

    [Fact]
    public async Task Adding_the_api_key_columns_keeps_existing_keys_on_Postgres()
    {
        Assert.SkipWhen(app.Provider != Contracts.Configuration.DatabaseProviders.Postgres, "Arrays are a Postgres column type.");
        var tenant = Guid.CreateVersion7();
        var id = await app.InDbAsync(tenant, db =>
        {
            var key = new ApiKey { TenantId = tenant, UserId = Guid.CreateVersion7(), Name = "old", Prefix = "cwk_old", SecretHash = new string('0', 64), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) };
            db.Add(key);
            return Task.FromResult(key.Id);
        });

        // the database of an app before 0.1.45: the key exists, the columns not; then the step its migration generates for them
        await app.InDbAsync(null, async db =>
        {
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE cw."ApiKeys" DROP COLUMN "AllowedIpRanges", DROP COLUMN "Origins" """, Ct);
            var model = db.GetService<IDesignTimeModel>().Model;
            var columns = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel()).OfType<CreateTableOperation>()
                .Single(t => t is { Schema: "cw", Name: "ApiKeys" }).Columns.Where(c => Added.Contains(c.Name)).ToList();
            columns.Count.ShouldBe(2);
            foreach (var command in db.GetService<IMigrationsSqlGenerator>().Generate([.. columns.Cast<MigrationOperation>()], model))
            {
                await db.Database.ExecuteSqlRawAsync(command.CommandText.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal), Ct);
            }

            return 0;
        });

        var stored = await app.InDbAsync(tenant, db => db.Set<ApiKey>().AsNoTracking().SingleAsync(k => k.Id == id, Ct));
        stored.AllowedIpRanges.ShouldBeEmpty();
        stored.Origins.ShouldBeEmpty();
    }
}
