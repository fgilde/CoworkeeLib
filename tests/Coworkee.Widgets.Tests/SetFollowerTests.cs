using System.Net;
using System.Text;
using Coworkee.Contracts.Realtime;
using Coworkee.Widgets.Library;

namespace Coworkee.Widgets.Tests;

/// <summary>The table's and the record's realtime subscription while calls overlap and the user changes.</summary>
public sealed class SetFollowerTests
{
    private static readonly HttpClient Api = new(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"sets":{"Products":"Product","Orders":"Order"}}""", Encoding.UTF8, "application/json"),
    })) { BaseAddress = new Uri("http://localhost/") };

    private static Task Nothing() => Task.CompletedTask;

    [Fact]
    public async Task Two_follows_while_the_old_subscription_ends_make_one_subscription()
    {
        var session = new LoaderWidgetRealtimeTests.Session();
        session.SignIn("A");
        var ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var subscribed = new List<string>();
        var follower = new SetFollower((topic, _) =>
        {
            subscribed.Add(topic);
            return Task.FromResult<IAsyncDisposable?>(new Follow(ending.Task));
        });
        await follower.FollowAsync(Api, session, "Products", Nothing);

        var first = follower.FollowAsync(Api, session, "Orders", Nothing); // ends Products, which takes a while
        var second = follower.FollowAsync(Api, session, "Orders", Nothing);
        ending.SetResult();
        await Task.WhenAll(first, second);

        subscribed.ShouldBe([RealtimeTopics.Type("Product"), RealtimeTopics.Type("Order")]);
    }

    [Fact]
    public async Task A_subscription_made_for_the_last_user_is_dropped_and_made_again()
    {
        var session = new LoaderWidgetRealtimeTests.Session();
        session.SignIn("A");
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = new List<(string? User, Follow Follow)>();
        var follower = new SetFollower(async (_, _) =>
        {
            var user = session.UserName;
            if (made.Count == 0) await open.Task;
            var follow = new Follow(Task.CompletedTask);
            made.Add((user, follow));
            return follow;
        });

        var following = follower.FollowAsync(Api, session, "Products", Nothing);
        session.SignOut(); // the hub drops A's topics
        session.SignIn("B");
        open.SetResult();
        await following;

        made.Select(m => m.User).ShouldBe(["A", "B"]);
        made[0].Follow.Disposed.ShouldBeTrue();
        made[1].Follow.Disposed.ShouldBeFalse();
    }

    private sealed class Follow(Task ending) : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public async ValueTask DisposeAsync()
        {
            Disposed = true;
            await ending;
        }
    }
}
