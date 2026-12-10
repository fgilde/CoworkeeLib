using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Coworkee.Widgets.Tests;

/// <summary>The loader's realtime against a real SignalR hub on a test server: one connection per user, none without a token.</summary>
public sealed class LoaderWidgetRealtimeTests
{
    private const string Topic = "type:Product";

    [Fact]
    public async Task Sign_out_ends_the_connection_and_another_user_subscribes_again()
    {
        await using var hub = await HubHost.StartAsync();
        var session = new Session();
        await using var realtime = hub.Realtime(session);
        var changes = 0;
        Func<Task> changed = () =>
        {
            Interlocked.Increment(ref changes);
            return Task.CompletedTask;
        };

        session.SignIn("A");
        (await realtime.SubscribeAsync(Topic, changed)).ShouldNotBeNull();
        hub.Log.ShouldBe(["connect A", $"subscribe A {Topic}"]);
        await hub.SendAsync(Topic);
        await Eventually.AssertAsync(() => changes.ShouldBe(1));

        session.SignOut();
        await Eventually.AssertAsync(() => hub.Log.ShouldContain("disconnect A"));
        await Eventually.AssertAsync(() => realtime.Connection.ShouldBeNull());
        realtime.Topics.ShouldBeEmpty();
        (await realtime.SubscribeAsync(Topic, changed)).ShouldBeNull(); // signed out: no realtime

        session.SignIn("B");
        (await realtime.SubscribeAsync(Topic, changed)).ShouldNotBeNull();
        session.SignIn("C"); // another user without signing out in between: a new connection with C's token, the same topics
        await Eventually.AssertAsync(() => hub.Log.ShouldContain($"subscribe C {Topic}"));
        await Eventually.AssertAsync(() => hub.Log.ShouldContain("disconnect B"));
        hub.Log.ShouldBe(["connect A", $"subscribe A {Topic}", "disconnect A", "connect B", $"subscribe B {Topic}", "connect C", $"subscribe C {Topic}", "disconnect B"],
            ignoreOrder: true);
    }

    [Fact]
    public async Task A_dropped_connection_reconnects_only_with_a_token()
    {
        await using var hub = await HubHost.StartAsync();
        var session = new Session();
        await using var realtime = hub.Realtime(session);
        session.SignIn("A");
        await realtime.SubscribeAsync(Topic, () => Task.CompletedTask);

        hub.CloseAll(); // the server closes and allows a reconnect, as on a token's expiry
        await Eventually.AssertAsync(() => hub.Log.Count(l => l == $"subscribe A {Topic}").ShouldBe(2));

        session.Expire(); // the token ran out and the loader has not told the widgets yet
        hub.CloseAll();
        await Eventually.AssertAsync(() => realtime.Connection!.State.ShouldBe(Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Disconnected));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        hub.Log.Count(l => l == "connect A").ShouldBe(2);
        hub.Log.ShouldNotContain(l => l.StartsWith("connect ", StringComparison.Ordinal) && l != "connect A");
    }

    [Fact]
    public async Task Messages_for_the_last_user_reach_no_widget_of_the_next()
    {
        await using var hub = await HubHost.StartAsync();
        var session = new Session();
        await using var realtime = hub.Realtime(session);
        var changes = 0;
        session.SignIn("A");
        await realtime.SubscribeAsync(Topic, () =>
        {
            Interlocked.Increment(ref changes);
            return Task.CompletedTask;
        });

        session.Switch("B"); // B's token is there, the connection is still A's until the change is handled
        await hub.SendAsync(Topic);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        changes.ShouldBe(0);
    }

    [Fact]
    public void The_user_of_a_token_is_its_subject()
    {
        WidgetUser.Of(Session.Token("A")).ShouldBe("A");
        WidgetUser.Of("opaque").ShouldBe("opaque");
        WidgetUser.Of("a.!!!.c").ShouldBe("a.!!!.c");
        WidgetUser.Of(null).ShouldBeNull();
    }

    // the display name is no identity: two users may share it
    [Fact]
    public void Widgets_tell_users_apart_by_id_not_by_name()
    {
        var session = new Session();
        session.Switch("A");
        var first = WidgetUser.SignedIn(session);
        ((IWidgetSession)session).UserId.ShouldBe("A");

        session.SwitchKeepingName("B");

        session.UserName.ShouldBe("A");
        WidgetUser.SignedIn(session).ShouldNotBe(first);
        ((IWidgetSession)session).UserId.ShouldBe("B");
    }

    [Fact]
    public async Task The_signalr_assemblies_load_with_the_first_subscription_of_a_signed_in_user()
    {
        var session = new Session();
        var (loads, creates) = (0, 0);
        var inner = Substitute.For<IWidgetRealtime>();
        var subscription = Substitute.For<IAsyncDisposable>();
        inner.SubscribeAsync(Topic, Arg.Any<Func<Task>>()).Returns(subscription);
        // the first load fails (not marked lazy, or offline) and the first creation too (the assemblies are missing): no realtime, the next
        // subscription tries both again
        await using var realtime = new LazyWidgetRealtime(session,
            () => ++loads == 1 ? throw new InvalidOperationException("not marked lazy") : Task.CompletedTask,
            () => ++creates == 1 ? throw new FileNotFoundException("Microsoft.AspNetCore.SignalR.Client") : inner);

        (await realtime.SubscribeAsync(Topic, () => Task.CompletedTask)).ShouldBeNull(); // signed out: nothing is downloaded
        (loads, creates).ShouldBe((0, 0));

        session.SignIn("A");
        (await realtime.SubscribeAsync(Topic, () => Task.CompletedTask)).ShouldBeNull();
        (await realtime.SubscribeAsync(Topic, () => Task.CompletedTask)).ShouldBe(subscription);
        (await realtime.SubscribeAsync(Topic, () => Task.CompletedTask)).ShouldBe(subscription);
        (loads, creates).ShouldBe((2, 2));
    }

    [Fact]
    public void The_widgets_app_marks_the_assemblies_lazy_that_the_realtime_loads()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx"))) root = root.Parent!;
        var targets = File.ReadAllText(Path.Combine(root.FullName, "src", "Coworkee.Widgets", "build", "Coworkee.Widgets.targets"));

        var lazy = System.Text.RegularExpressions.Regex.Matches(targets, "<BlazorWebAssemblyLazyLoad Include=\"([^\"]+)\"").Select(m => m.Groups[1].Value);

        lazy.ShouldBe(LazyWidgetRealtime.Assemblies, ignoreOrder: true);
        LazyWidgetRealtime.Assemblies.ShouldContain("Microsoft.AspNetCore.SignalR.Client.Core.wasm");
    }

    [Fact]
    public async Task A_widgets_app_can_turn_off_lazy_signalr_and_trimming_the_contracts()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx"))) root = root.Parent!;
        var sample = Path.Combine(root.FullName, "tests", "Coworkee.Widgets.Sample", "Coworkee.Widgets.Sample.csproj");

        // what MSBuild evaluates for the sample widgets app, with and without the two properties
        async Task<(string[] Lazy, string[] Trimmable)> ItemsAsync(params string[] properties)
        {
            var start = new System.Diagnostics.ProcessStartInfo("dotnet", ["msbuild", sample, "-getItem:BlazorWebAssemblyLazyLoad", "-getItem:TrimmableAssembly", .. properties])
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            using var msbuild = System.Diagnostics.Process.Start(start)!;
            var output = await msbuild.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await msbuild.WaitForExitAsync(TestContext.Current.CancellationToken);
            msbuild.ExitCode.ShouldBe(0, output);
            var items = System.Text.Json.JsonDocument.Parse(output).RootElement.GetProperty("Items");
            string[] Of(string name) => items.TryGetProperty(name, out var list) ? [.. list.EnumerateArray().Select(i => i.GetProperty("Identity").GetString()!)] : [];
            return (Of("BlazorWebAssemblyLazyLoad"), Of("TrimmableAssembly"));
        }

        var on = await ItemsAsync();
        on.Lazy.ShouldBe(LazyWidgetRealtime.Assemblies, ignoreOrder: true);
        on.Trimmable.ShouldContain("Coworkee.Contracts");

        var off = await ItemsAsync("-p:CoworkeeWidgetsLazySignalR=false", "-p:CoworkeeWidgetsTrimContracts=false");
        off.Lazy.ShouldBeEmpty();
        off.Trimmable.ShouldNotContain("Coworkee.Contracts");
    }

    internal sealed class Session : IWidgetSession
    {
        public string? AccessToken { get; private set; }

        public bool IsSignedIn => AccessToken is not null;

        public string? UserName { get; private set; }

        public bool KeyRefused => false;

        public event Action? Changed;

        public static string Token(string user) =>
            "e30." + Convert.ToBase64String(Encoding.UTF8.GetBytes($$"""{"sub":"{{user}}"}""")).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".sig";

        public void SignIn(string user)
        {
            (AccessToken, UserName) = (Token(user), user);
            Changed?.Invoke();
        }

        public void SignOut()
        {
            (AccessToken, UserName) = (null, null);
            Changed?.Invoke();
        }

        public void Expire() => AccessToken = null;

        /// <summary>Another user's token without telling anyone yet.</summary>
        public void Switch(string user) => (AccessToken, UserName) = (Token(user), user);

        public void SwitchKeepingName(string user) => AccessToken = Token(user);

        public void RefuseKey()
        {
        }

        public Task<bool> LoginAsync(bool silent = false) => Task.FromResult(false);

        public Task LogoutAsync() => Task.CompletedTask;
    }

    public sealed class Recorder
    {
        private readonly ConcurrentQueue<string> _log = new();

        public ConcurrentDictionary<string, HubCallerContext> Connections { get; } = new();

        public IReadOnlyList<string> Log => [.. _log];

        public void Add(string entry) => _log.Enqueue(entry);
    }

    public sealed class RecordingHub(Recorder recorder) : Hub
    {
        private string User => WidgetUser.Of(Context.GetHttpContext()!.Request.Headers.Authorization.ToString().Replace("Bearer ", "", StringComparison.Ordinal)) ?? "none";

        public override Task OnConnectedAsync()
        {
            recorder.Connections[Context.ConnectionId] = Context;
            recorder.Add("connect " + User);
            return Task.CompletedTask;
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            recorder.Connections.TryRemove(Context.ConnectionId, out _);
            recorder.Add("disconnect " + User);
            return Task.CompletedTask;
        }

        public async Task Subscribe(string topic)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, topic);
            recorder.Add($"subscribe {User} {topic}");
        }

        public Task Unsubscribe(string topic) => Groups.RemoveFromGroupAsync(Context.ConnectionId, topic);
    }

    private sealed class HubHost(WebApplication app) : IAsyncDisposable
    {
        private Recorder Recorder => app.Services.GetRequiredService<Recorder>();

        public IReadOnlyList<string> Log => Recorder.Log;

        public static async Task<HubHost> StartAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            builder.Services.AddSignalR();
            builder.Services.AddSingleton<Recorder>();
            var app = builder.Build();
            app.UseWebSockets();
            app.MapHub<RecordingHub>(RealtimeHubMethods.Path);
            await app.StartAsync(TestContext.Current.CancellationToken);
            return new HubHost(app);
        }

        public LoaderWidgetRealtime Realtime(Session session) =>
            new(session, new WidgetConfig("http://localhost/", null, "en", "light")) { WebSocketFactory = ConnectAsync };

        // what the browser does: the token from the connection's provider on every (re)connect
        private async ValueTask<WebSocket> ConnectAsync(WebSocketConnectionContext context, CancellationToken cancellationToken)
        {
            var token = await context.Options.AccessTokenProvider!();
            var client = app.GetTestServer().CreateWebSocketClient();
            client.ConfigureRequest = request => request.Headers.Authorization = "Bearer " + token;
            return await client.ConnectAsync(context.Uri, cancellationToken);
        }

        public Task SendAsync(string topic) =>
            app.Services.GetRequiredService<IHubContext<RecordingHub>>().Clients.Group(topic).SendAsync(RealtimeHubMethods.OnEvent, new { topic, type = "EntityChanged" });

        public void CloseAll()
        {
            foreach (var connection in Recorder.Connections.Values)
                connection.Features.Get<IConnectionLifetimeNotificationFeature>()!.RequestClose();
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
