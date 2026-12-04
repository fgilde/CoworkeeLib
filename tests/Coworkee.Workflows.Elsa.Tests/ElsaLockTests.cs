using Medallion.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Tests;

public sealed class ElsaLockTests(ElsaApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Elsa_locks_with_the_apps_database_lock_not_a_file_under_the_content_root()
    {
        var provider = app.App.Services.GetRequiredService<IDistributedLockProvider>();

        provider.ShouldBeOfType<ElsaLockProvider>();
        app.App.Services.GetRequiredService<Application.IDistributedLock>().GetType().Name.ShouldBe("DatabaseDistributedLock");
        // Elsa names its single node tasks (its migrations) by assembly qualified type names, longer than the 255 characters sp_getapplock keeps
        var name = typeof(global::Elsa.Persistence.EFCore.RunMigrationsStartupTask<global::Elsa.Persistence.EFCore.Modules.Management.ManagementElsaDbContext>).AssemblyQualifiedName!;
        var other = name + "!"; // the same first 255 characters
        name.Length.ShouldBeGreaterThan(255);

        await using (var held = await provider.CreateLock(name).AcquireAsync(TimeSpan.FromSeconds(5), Ct))
        {
            (await provider.CreateLock(name).TryAcquireAsync(TimeSpan.FromMilliseconds(200), Ct)).ShouldBeNull();
            await using ((await provider.CreateLock(other).TryAcquireAsync(cancellationToken: Ct)).ShouldNotBeNull())
            {
            }

            await Should.ThrowAsync<TimeoutException>(async () => await provider.CreateLock(name).AcquireAsync(TimeSpan.FromMilliseconds(200), Ct));
        }

        await using ((await provider.CreateLock(name).TryAcquireAsync(cancellationToken: Ct)).ShouldNotBeNull())
        {
        }
    }
}
