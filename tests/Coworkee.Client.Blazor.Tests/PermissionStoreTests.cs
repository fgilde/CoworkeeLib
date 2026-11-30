using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Realtime;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class PermissionStoreTests
{
    [Fact]
    public async Task Loads_once_and_answers_from_cache()
    {
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(["Identity.Users.View"]);
        var store = new PermissionStore(api, new Realtime.RealtimeClient(new FakeRealtimeConnection()));

        (await store.HasAsync("Identity.Users.View")).ShouldBeTrue();
        (await store.HasAsync("Identity.Users.Manage")).ShouldBeFalse();

        await api.Received(1).GetMyPermissionsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reset_reloads()
    {
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(["A"], ["A", "B"]);
        var store = new PermissionStore(api, new Realtime.RealtimeClient(new FakeRealtimeConnection()));
        (await store.HasAsync("B")).ShouldBeFalse();

        store.Reset();

        (await store.HasAsync("B")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_push_on_a_permission_topic_reloads_once_per_burst()
    {
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(["A"], ["A", "B"]);
        var connection = new FakeRealtimeConnection();
        var store = new PermissionStore(api, new Realtime.RealtimeClient(connection));
        var changed = 0;
        store.Changed += () => changed++;
        (await store.HasAsync("B")).ShouldBeFalse();
        connection.Invocations.ShouldBe([("Subscribe", RealtimeTopics.TenantPermissions), ("Subscribe", RealtimeTopics.GlobalPermissions)]);

        connection.Push(RealtimeTopics.TenantPermissions);
        connection.Push(RealtimeTopics.GlobalPermissions);
        await Task.Delay(600, TestContext.Current.CancellationToken);

        changed.ShouldBe(1);
        (await store.HasAsync("B")).ShouldBeTrue();
    }

    [Fact]
    public async Task Failed_load_means_no_permissions()
    {
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyCollection<string>>(_ => throw new ApiException(401, "auth.required", null));
        var store = new PermissionStore(api, new Realtime.RealtimeClient(new FakeRealtimeConnection()));

        (await store.HasAsync("A")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_server_that_does_not_answer_keeps_the_known_permissions_and_tries_again()
    {
        PermissionStore.RetryAfter = TimeSpan.FromMilliseconds(100);
        var api = Substitute.For<ICoworkeeApi>();
        var calls = 0;
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyCollection<string>>(_ => ++calls switch
        {
            1 => ["A"],
            2 => throw new ApiException(500, null, null),
            _ => ["A", "B"],
        });
        var store = new PermissionStore(api, new Realtime.RealtimeClient(new FakeRealtimeConnection()));
        var changed = 0;
        store.Changed += () => changed++;
        (await store.HasAsync("A")).ShouldBeTrue();

        // a change on the server while the database is down: the navigation must not empty
        store.Reset();
        (await store.HasAsync("A")).ShouldBeTrue("the last known permissions stay");
        store.Unavailable.ShouldBeTrue();

        await Task.Delay(400, TestContext.Current.CancellationToken);
        (await store.HasAsync("B")).ShouldBeTrue("asked again by itself");
        store.Unavailable.ShouldBeFalse();
        changed.ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Without_an_answer_yet_the_store_says_it_is_unavailable_instead_of_no_permissions()
    {
        PermissionStore.RetryAfter = TimeSpan.FromSeconds(30);
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyCollection<string>>(_ => throw new HttpRequestException("down"));
        var store = new PermissionStore(api, new Realtime.RealtimeClient(new FakeRealtimeConnection()));

        (await store.HasAsync("A")).ShouldBeFalse();

        store.Unavailable.ShouldBeTrue();
    }

    private static PermissionStore Create(ICoworkeeApi api, out FakeRealtimeConnection connection)
    {
        connection = new FakeRealtimeConnection();
        return new PermissionStore(api, new Realtime.RealtimeClient(connection));
    }

    [Fact]
    public async Task A_signal_with_an_unchanged_set_does_not_raise_Changed()
    {
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(["A", "B"], ["B", "A"]);
        var store = Create(api, out var connection);
        var changed = 0;
        store.Changed += () => changed++;
        (await store.HasAsync("A")).ShouldBeTrue();

        connection.Push(RealtimeTopics.TenantPermissions);
        await Task.Delay(600, TestContext.Current.CancellationToken);

        await api.Received(2).GetMyPermissionsAsync(Arg.Any<CancellationToken>());
        changed.ShouldBe(0);
    }

    [Fact]
    public async Task A_signal_with_a_changed_set_raises_Changed_once()
    {
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(["A"], ["A", "B"]);
        var store = Create(api, out var connection);
        var changed = 0;
        store.Changed += () => changed++;
        await store.HasAsync("A");

        connection.Push(RealtimeTopics.TenantPermissions);
        await Task.Delay(600, TestContext.Current.CancellationToken);

        changed.ShouldBe(1);
        (await store.HasAsync("B")).ShouldBeTrue();
    }

    [Fact]
    public async Task During_a_pending_reload_the_last_known_set_answers_without_waiting()
    {
        var gate = new TaskCompletionSource<IReadOnlyCollection<string>>();
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyCollection<string>>(["A"]), gate.Task);
        var store = Create(api, out var connection);
        await store.HasAsync("A");

        connection.Push(RealtimeTopics.TenantPermissions);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await api.Received(2).GetMyPermissionsAsync(Arg.Any<CancellationToken>());

        var answer = store.HasAsync("A");
        answer.IsCompleted.ShouldBeTrue("answers from the last known set while the HTTP call is pending");
        (await answer).ShouldBeTrue();
        gate.SetResult(["A"]);
    }

    [Fact]
    public async Task The_first_load_waits_for_the_answer()
    {
        var gate = new TaskCompletionSource<IReadOnlyCollection<string>>();
        var api = Substitute.For<ICoworkeeApi>();
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(gate.Task);
        var store = Create(api, out _);

        var answer = store.HasAsync("A");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        answer.IsCompleted.ShouldBeFalse();

        gate.SetResult(["A"]);
        (await answer).ShouldBeTrue();
    }

    [Fact]
    public async Task A_signal_while_the_server_is_down_keeps_the_set_and_Unavailable_flipping_raises_Changed()
    {
        PermissionStore.RetryAfter = TimeSpan.FromMilliseconds(100);
        var api = Substitute.For<ICoworkeeApi>();
        var calls = 0;
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyCollection<string>>(_ => ++calls switch
        {
            1 => ["A"],
            2 => throw new ApiException(500, null, null),
            _ => ["A"],
        });
        var store = Create(api, out var connection);
        var changed = 0;
        store.Changed += () => changed++;
        await store.HasAsync("A");

        connection.Push(RealtimeTopics.TenantPermissions);
        await Task.Delay(450, TestContext.Current.CancellationToken);

        // down -> Changed (Unavailable true), retry succeeds -> Changed (Unavailable false)
        changed.ShouldBe(2);
        store.Unavailable.ShouldBeFalse();
        (await store.HasAsync("A")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_refusal_on_a_signal_empties_the_set_and_raises_Changed()
    {
        var api = Substitute.For<ICoworkeeApi>();
        var calls = 0;
        api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyCollection<string>>(_ => ++calls == 1 ? ["A"] : throw new ApiException(403, null, null));
        var store = Create(api, out var connection);
        var changed = 0;
        store.Changed += () => changed++;
        await store.HasAsync("A");

        connection.Push(RealtimeTopics.TenantPermissions);
        await Task.Delay(600, TestContext.Current.CancellationToken);

        changed.ShouldBe(1);
        (await store.HasAsync("A")).ShouldBeFalse();
    }
}
