using Coworkee.Testing;
using Coworkee.Infrastructure.DataProtection;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Coworkee.Infrastructure.Tests;

public sealed class DataProtectionTests(DatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Hosts_sharing_the_database_share_the_key_ring()
    {
        await using var api = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        var protectedValue = api.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("secret");

        await using var auth = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());

        auth.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(protectedValue).ShouldBe("secret");
    }

    [Fact]
    public async Task A_library_naming_the_app_too_does_not_split_the_hosts_and_its_old_payloads_still_read()
    {
        await using var migrations = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        var fromMigrations = migrations.GetRequiredService<IDataProtectionProvider>().CreateProtector("Coworkee.Webhooks").Protect("whsec_secret");

        // Elsa's SAS tokens in the API of an app with Elsa workflows name the app after the infrastructure did
        await using var api = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider(),
            services => services.AddDataProtection().SetApplicationName("Elsa Workflows"));
        var protector = api.GetRequiredService<IDataProtectionProvider>().CreateProtector("Coworkee.Webhooks");

        protector.Unprotect(fromMigrations).ShouldBe("whsec_secret");
        migrations.GetRequiredService<IDataProtectionProvider>().CreateProtector("Coworkee.Webhooks").Unprotect(protector.Protect("saved in the api")).ShouldBe("saved in the api");

        // what the API protected under Elsa's name before (same key ring)
        var ring = migrations.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository!;
        await using var before = new ServiceCollection().AddDataProtection().SetApplicationName("Elsa Workflows")
            .Services.Configure<KeyManagementOptions>(o => o.XmlRepository = ring).BuildServiceProvider();
        protector.Unprotect(before.GetRequiredService<IDataProtectionProvider>().CreateProtector("Coworkee.Webhooks").Protect("old")).ShouldBe("old");
        var otherPurpose = api.GetRequiredService<IDataProtectionProvider>().CreateProtector("other").Protect("x");
        Should.Throw<System.Security.Cryptography.CryptographicException>(() => protector.Unprotect(otherPurpose));
    }

    [Fact]
    public async Task The_migrations_create_the_first_key_once()
    {
        await using var migrations = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());

        (await DataProtectionKeyRing.EnsureCurrentKeyAsync(migrations, Ct)).ShouldBeTrue();
        (await DataProtectionKeyRing.EnsureCurrentKeyAsync(migrations, Ct)).ShouldBeFalse();
        await using var again = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider());
        (await DataProtectionKeyRing.EnsureCurrentKeyAsync(again, Ct)).ShouldBeFalse();

        await using var scope = again.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<DataProtectionKey>().CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task Migration_runs_at_the_same_time_create_one_key()
    {
        var runs = Enumerable.Range(0, 4).Select(_ => database.CreateServices(new TestCurrentUser(), new FakeTimeProvider())).ToList();
        try
        {
            // two replicas of a deployment run their migrations at once: each finds no key
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var created = Task.WhenAll(runs.Select(r => Task.Run(async () =>
            {
                await start.Task;
                return await DataProtectionKeyRing.EnsureCurrentKeyAsync(r, Ct);
            }, Ct)));
            start.SetResult();

            (await created).Count(c => c).ShouldBe(1);
            await using var scope = runs[0].CreateAsyncScope();
            (await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<DataProtectionKey>().CountAsync(Ct)).ShouldBe(1);
        }
        finally
        {
            foreach (var run in runs)
            {
                await run.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Services_started_after_the_migrations_use_their_key_and_make_none_of_their_own()
    {
        await using (var migrations = database.CreateServices(new TestCurrentUser(), new FakeTimeProvider()))
        {
            await DataProtectionKeyRing.EnsureCurrentKeyAsync(migrations, Ct);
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
