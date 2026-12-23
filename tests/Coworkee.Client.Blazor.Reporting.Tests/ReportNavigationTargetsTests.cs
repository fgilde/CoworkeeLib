using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Reporting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Coworkee.Client.Blazor.Reporting.Tests;

public sealed class ReportNavigationTargetsTests : ReportingTestBase
{
    private static ReportSummaryDto Report(string name, ReportVisibility visibility = ReportVisibility.Private) =>
        new(Guid.CreateVersion7(), name, null, null, visibility, "Ada", true, false, 1, [], null);

    private INavigationTargetProvider Provider()
    {
        if (!Services.Any(d => d.ServiceType == typeof(INavigationTargetProvider)))
        {
            Services.AddScoped<INavigationTargetProvider, ReportNavigationTargets>();
        }

        return Services.GetRequiredService<INavigationTargetProvider>();
    }

    [Fact]
    public void Href_opens_the_report()
    {
        var id = Guid.CreateVersion7().ToString();

        Provider().Href(id).ShouldBe($"/reports/{id}");
    }

    [Fact]
    public async Task Openable_are_the_reports_the_user_sees()
    {
        var mine = Report("Mine");
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([mine]);

        var openable = await Provider().OpenableAsync([mine.Id.ToString(), Guid.CreateVersion7().ToString()]);

        openable.ShouldBe([mine.Id.ToString()]);
    }

    [Fact]
    public async Task Pickable_names_the_sharing()
    {
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([Report("A"), Report("B", ReportVisibility.Organisation)]);

        var targets = await Provider().PickableAsync();

        targets.Select(t => (t.Title, t.Access)).ShouldBe([("A", "Only the owner"), ("B", "Everyone")]);
    }

    [Fact]
    public async Task A_failed_realtime_subscription_is_tried_again_by_the_next_use()
    {
        var log = Substitute.For<ILogger<ReportNavigationTargets>>();
        Services.AddSingleton(log);
        Services.AddScoped<INavigationTargetProvider, ReportNavigationTargets>();
        Services.GetRequiredService<Realtime.IRealtimeConnection>().When(c => c.OnEvent(Arg.Any<Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>>())).Throw(new InvalidOperationException("down"));
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([]);
        var provider = Provider();

        await provider.PickableAsync();
        await LoggedAsync(log, 1); // the subscription fails in the background; a fixed delay was too short on a busy CI runner
        await provider.PickableAsync();

        await LoggedAsync(log, 2);
    }

    private static async Task LoggedAsync(ILogger log, int count)
    {
        int Logged() => log.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "Log");
        for (var i = 0; i < 100 && Logged() < count; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Logged().ShouldBe(count);
    }

    [Theory]
    [InlineData(Coworkee.Contracts.Realtime.RealtimeTopics.TenantPermissions)]
    [InlineData(Coworkee.Contracts.Realtime.RealtimeTopics.GlobalPermissions)]
    public async Task Role_and_group_changes_raise_Changed(string topic)
    {
        Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>? push = null;
        Services.AddScoped<INavigationTargetProvider, ReportNavigationTargets>();
        var connection = Services.GetRequiredService<Realtime.IRealtimeConnection>();
        connection.When(c => c.OnEvent(Arg.Any<Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>>())).Do(call => push = call.Arg<Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>>());
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([]);
        var provider = Provider();
        var changes = 0;
        provider.Changed += () => changes++;

        await provider.PickableAsync(TestContext.Current.CancellationToken);
        for (var waited = 0; !connection.ReceivedCalls().Any(c => c.GetArguments().Contains(topic)); waited += 50)
        {
            waited.ShouldBeLessThan(5000, $"{topic} is never subscribed");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        push!(new Coworkee.Contracts.Realtime.RealtimeEnvelope(topic, Coworkee.Contracts.Realtime.RealtimeEventTypes.EntityChanged, System.Text.Json.JsonSerializer.SerializeToElement(new { })));

        changes.ShouldBe(1);
    }

    [Fact]
    public async Task Disposed_while_it_subscribes_it_follows_no_signals_afterwards()
    {
        Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>? push = null;
        var started = new TaskCompletionSource();
        Services.AddScoped<INavigationTargetProvider, ReportNavigationTargets>();
        var connection = Services.GetRequiredService<Realtime.IRealtimeConnection>();
        connection.When(c => c.OnEvent(Arg.Any<Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>>())).Do(call => push = call.Arg<Action<Coworkee.Contracts.Realtime.RealtimeEnvelope>>());
        connection.StartAsync().Returns(started.Task);
        Reports.GetReportsAsync(default).ReturnsForAnyArgs([]);
        var provider = Provider();
        var changes = 0;
        provider.Changed += () => changes++;
        var topic = Coworkee.Contracts.Realtime.RealtimeTopics.Type("Report");

        await provider.PickableAsync(TestContext.Current.CancellationToken);
        await ((IAsyncDisposable)provider).DisposeAsync();
        started.SetResult();

        // the subscription made after the disposal is ended right away
        for (var waited = 0; !connection.ReceivedCalls().Any(c => c.GetArguments().SequenceEqual([Coworkee.Contracts.Realtime.RealtimeHubMethods.Unsubscribe, topic])); waited += 50)
        {
            waited.ShouldBeLessThan(5000, "the subscription made after the disposal stays");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        push!(new Coworkee.Contracts.Realtime.RealtimeEnvelope(topic, Coworkee.Contracts.Realtime.RealtimeEventTypes.EntityChanged, System.Text.Json.JsonSerializer.SerializeToElement(new { })));
        changes.ShouldBe(0);
    }
}
