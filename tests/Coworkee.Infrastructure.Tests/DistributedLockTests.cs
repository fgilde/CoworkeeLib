using Coworkee.Application;
using Coworkee.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Infrastructure.Tests;

public sealed class DistributedLockTests(DatabaseFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lock_is_exclusive_per_name_until_released()
    {
        await using var provider = database.CreateServices(new TestCurrentUser(), TimeProvider.System);
        var locks = provider.GetRequiredService<IDistributedLock>();

        var first = await locks.AcquireAsync("digest", TimeSpan.Zero, Ct);
        first.ShouldNotBeNull();
        (await locks.AcquireAsync("digest", TimeSpan.FromMilliseconds(300), Ct)).ShouldBeNull();
        await using ((await locks.AcquireAsync("other", TimeSpan.Zero, Ct)).ShouldNotBeNull())
        {
        }

        var waiting = locks.AcquireAsync("digest", TimeSpan.FromSeconds(10), Ct);
        await Task.Delay(300, Ct);
        waiting.IsCompleted.ShouldBeFalse();
        await first.DisposeAsync();

        await using var second = await waiting;
        second.ShouldNotBeNull();
    }

    [Fact]
    public async Task Before_the_database_exists_the_lock_is_given_and_guards_nothing()
    {
        string? missing = database.Provider switch
        {
            Coworkee.Contracts.Configuration.DatabaseProviders.SqlServer => new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(database.ConnectionString) { InitialCatalog = "not_created" }.ConnectionString,
            Coworkee.Contracts.Configuration.DatabaseProviders.Postgres => new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString) { Database = "not_created" }.ConnectionString,
            _ => null,
        };
        Assert.SkipWhen(missing is null, "SQLite creates its file on open");
        await using var provider = database.CreateServices(new TestCurrentUser(), TimeProvider.System, connectionString: missing);
        var locks = provider.GetRequiredService<IDistributedLock>();

        await using var held = await locks.AcquireAsync("elsa:migrations", TimeSpan.Zero, Ct);

        held.ShouldNotBeNull();
    }
}
