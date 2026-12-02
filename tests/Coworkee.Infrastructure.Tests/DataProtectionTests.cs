using Coworkee.Testing;
using Coworkee.Infrastructure.DataProtection;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Coworkee.Infrastructure.Tests;

public sealed class DataProtectionTests(DatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Hosts_sharing_the_database_share_the_key_ring()
    {
        await using var api = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        var protectedValue = api.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("secret");

        await using var auth = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());

        auth.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(protectedValue).ShouldBe("secret");
    }

    [Fact]
    public async Task The_migrations_create_the_first_key_once()
    {
        await using var migrations = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());

        DataProtectionKeyRing.EnsureCurrentKey(migrations).ShouldBeTrue();
        DataProtectionKeyRing.EnsureCurrentKey(migrations).ShouldBeFalse();
        await using var again = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        DataProtectionKeyRing.EnsureCurrentKey(again).ShouldBeFalse();

        await using var scope = again.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<DataProtectionKey>().CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task Services_started_after_the_migrations_use_their_key_and_make_none_of_their_own()
    {
        await using (var migrations = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider()))
        {
            DataProtectionKeyRing.EnsureCurrentKey(migrations);
        }

        // started at the same moment on an empty store, each would make its own key and know only that one until its ring reloads (24 hours)
        await using var api = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        await using var auth = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        auth.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("warm-up");
        var fromApi = api.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("secret");

        auth.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(fromApi).ShouldBe("secret");
        await using var scope = api.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<DataProtectionKey>().CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
    }
}
