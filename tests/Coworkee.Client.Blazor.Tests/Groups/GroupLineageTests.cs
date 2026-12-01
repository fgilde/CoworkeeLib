using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class GroupLineageTests : ClientTestBase
{
    private static readonly Guid Root = Guid.CreateVersion7();
    private static readonly Guid Leaf = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();
    private Guid[] _lineage = [Leaf, Root];
    private FakeRealtimeConnection Realtime => Services.GetRequiredService<FakeRealtimeConnection>();

    public GroupLineageTests()
    {
        Api.GetMyGroupLineageAsync(Arg.Any<CancellationToken>()).Returns(_ => _lineage);
        Services.AddScoped<GroupLineage>();
    }

    [Fact]
    public async Task Contains_is_true_for_an_ancestor()
    {
        var lineage = Services.GetRequiredService<GroupLineage>();
        lineage.Contains([Root]).ShouldBeFalse("not loaded yet");

        (await lineage.GetAsync()).ShouldBe([Leaf, Root], ignoreOrder: true);

        lineage.Contains([Other, Root]).ShouldBeTrue();
        lineage.Contains([Other]).ShouldBeFalse();
    }

    [Fact]
    public async Task Changed_fires_only_when_the_lineage_differs()
    {
        var lineage = Services.GetRequiredService<GroupLineage>();
        var changes = 0;
        lineage.Changed += () => changes++;
        await lineage.GetAsync();
        await UntilAsync(() => Realtime.Invocations.Count(i => i.Topic == RealtimeTopics.TenantPermissions) > 0);

        // same set (other order): no change
        _lineage = [Root, Leaf];
        Realtime.Push(RealtimeTopics.TenantPermissions);
        await UntilAsync(() => Api.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(Api.GetMyGroupLineageAsync)) == 2);
        changes.ShouldBe(0);

        // an administrator moves the user out of Leaf
        _lineage = [Root];
        Realtime.Push(RealtimeTopics.TenantPermissions);
        await UntilAsync(() => changes == 1);
        lineage.Contains([Leaf]).ShouldBeFalse();
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var waited = 0; !condition(); waited += 50)
        {
            waited.ShouldBeLessThan(5000, "the condition never came true");
            await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
        }
    }
}
