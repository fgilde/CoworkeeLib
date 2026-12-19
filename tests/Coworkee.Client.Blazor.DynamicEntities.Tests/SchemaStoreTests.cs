using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class SchemaStoreTests : DynamicTestBase
{
    private int _changed;

    public SchemaStoreTests() => Store.Changed += () => _changed++;

    [Fact]
    public async Task The_schemas_are_loaded_once_and_found_by_set_or_key()
    {
        (await Store.AllAsync()).Select(s => s.Key).ShouldBe(["Move", "Customer"]);

        ((await Store.FindAsync("moves"))!.Key, (await Store.FindAsync("MOVE"))!.Key, await Store.FindAsync("Nothing")).ShouldBe(("Move", "Move", null));
        (DescriptionCalls, _changed, Store.Loaded.Count).ShouldBe((1, 0, 2));
        Realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, DynamicEntitiesTopics.Schemas));
    }

    [Fact]
    public async Task A_signal_on_global_dynamic_schemas_reloads_and_raises_changed()
    {
        await Store.AllAsync();
        Described.RemoveAt(1);
        Realtime.Invocations.Clear();

        Realtime.Push("global:dynamic-schemas");

        await EventuallyAsync(() => _changed == 1, "the store never told");
        (DescriptionCalls, _changed).ShouldBe((2, 1));
        (await Store.AllAsync()).Select(s => s.Key).ShouldBe(["Move"]);
        // the server gives no topic by itself: the records of a schema that is new to the user are followed from now on
        Realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, DynamicEntitiesTopics.Schemas));
    }

    [Fact]
    public async Task Changed_permissions_and_a_hub_that_is_back_reload_too()
    {
        await Store.AllAsync();

        Services.GetService(typeof(Security.PermissionStore)).ShouldBeOfType<Security.PermissionStore>().Reset();
        await EventuallyAsync(() => _changed == 1, "the permissions changed and the store did not follow");

        await Realtime.ReconnectAsync();
        await EventuallyAsync(() => _changed == 2, "the hub is back and the store did not follow");
        DescriptionCalls.ShouldBe(3);
    }

    [Fact]
    public async Task While_the_server_does_not_answer_the_last_schemas_stay_and_the_next_question_asks_again()
    {
        await Store.AllAsync();
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));

        await Store.ReloadAsync();
        (await Store.AllAsync()).Count.ShouldBe(2);
        var before = DescriptionCalls;
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicSchemaDescriptionDto>>([Schemas.Move()]));

        (await Store.AllAsync()).Count.ShouldBe(1);
        DescriptionCalls.ShouldBe(before + 1);
    }

    [Fact]
    public async Task A_user_the_server_refuses_has_no_schemas()
    {
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(403, "auth.forbidden", null));

        (await Store.AllAsync()).ShouldBeEmpty();
        (await Client.SetAsync("Moves")).ShouldBeNull();
    }

    [Fact]
    public async Task A_first_load_the_server_did_not_answer_tells_nothing_and_the_next_start_tries_again()
    {
        var changed = 0;
        Store.Changed += () => changed++;
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));

        await Store.StartAsync();

        // nothing new to show: the menu is not told (it would ask again at once, in a circle)
        changed.ShouldBe(0);
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicSchemaDescriptionDto>>([.. Described]));

        await Store.StartAsync();

        (changed, Store.Loaded.Count).ShouldBe((1, 2));
        var before = DescriptionCalls;
        await Store.StartAsync();
        (changed, DescriptionCalls).ShouldBe((1, before));
    }
}
