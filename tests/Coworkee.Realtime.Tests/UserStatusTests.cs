using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Realtime.Status;
using Coworkee.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Realtime.Tests;

/// <summary>The status people choose: stored per person, seen live by the tenant only, offline wins, an end brings the automatic states back.</summary>
public sealed class UserStatusTests(RealtimeApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private UserDto _bob = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        app.App.Services.GetRequiredService<RealtimePresence>().Grace = TimeSpan.FromMilliseconds(300);
        _bob = (await (await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct))!;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.App.GetTestClient().AsUser(_setup.AdminUserId, _setup.TenantId);

    private HttpClient Bob => app.App.GetTestClient().AsUser(_bob.Id, _setup.TenantId);

    [Fact]
    public async Task The_statuses_are_the_built_in_ones_and_those_of_the_app_and_the_own_status_starts_automatic()
    {
        var setup = (await Bob.GetFromJsonAsync<UserStatusSetupDto>(PresenceEvents.StatusPath, Ct))!;

        setup.Statuses.Select(s => (s.Key, s.Color, s.DoNotDisturb)).ShouldBe([("busy", "error", true), ("away", "warning", false), ("meeting", "info", true)]);
        (setup.AwayAfter, setup.AppearOffline).ShouldBe((TimeSpan.FromMinutes(5), true));
        (setup.Mine.Status, setup.Mine.Text, setup.Mine.Until).ShouldBe((null, null, null));
    }

    [Fact]
    public async Task A_chosen_status_is_stored_and_reaches_the_tenant_live_with_text_and_end()
    {
        await using var bob = await app.ConnectAsync(_bob.Id, _setup.TenantId);
        await using var admin = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await admin.SubscribeAsync(PresenceEvents.Topic);
        var until = DateTimeOffset.UtcNow.AddHours(2);

        var mine = await SetAsync(Bob, new SetUserStatusRequest("meeting", "  Weekly planning  ", until));

        (mine.Mine.Status, mine.Mine.Text, mine.Mine.Until).ShouldBe(("meeting", "Weekly planning", until));
        var live = Presence(await admin.NextAsync(e => Is(e, _bob.Id) && Presence(e).Status == "meeting"));
        (live.Online, live.Text, live.Until).ShouldBe((true, "Weekly planning", until));
        (await PeopleAsync(Admin)).Single(p => p.UserId == _bob.Id).Status.ShouldBe("meeting");
        (await Bob.GetFromJsonAsync<UserStatusSetupDto>(PresenceEvents.StatusPath, Ct))!.Mine.Status.ShouldBe("meeting", "stored");

        // back to the automatic states
        (await SetAsync(Bob, new SetUserStatusRequest(UserStatusKeys.Online, "ignored"))).Mine.Status.ShouldBeNull();
        await admin.NextAsync(e => Is(e, _bob.Id) && Presence(e) is { Online: true, Status: null, Text: null });
    }

    [Fact]
    public async Task An_end_in_local_time_is_stored_in_utc()
    {
        // Postgres takes only UTC for timestamp with time zone: a browser sends its local offset
        var until = new DateTimeOffset(DateTime.UtcNow.AddHours(3).Ticks, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(1));

        (await SetAsync(Bob, new SetUserStatusRequest("busy", null, until))).Mine.Until.ShouldBe(until);

        await using var scope = app.App.Services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>().Set<UserStatus>().IgnoreQueryFilters()
            .SingleAsync(s => s.UserId == _bob.Id, Ct);
        row.Until!.Value.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task A_status_whose_end_passed_counts_as_none_and_do_not_disturb_ends_with_it()
    {
        await SetAsync(Bob, new SetUserStatusRequest(UserStatusKeys.Busy, Until: DateTimeOffset.UtcNow.AddHours(1)));
        (await DoNotDisturbAsync(_bob.Id)).ShouldBe([_bob.Id]);
        await using var bob = await app.ConnectAsync(_bob.Id, _setup.TenantId);

        // the end passed
        await app.AsActorAsync(null, null, async db =>
            await db.Set<UserStatus>().IgnoreQueryFilters().Where(s => s.UserId == _bob.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Until, DateTimeOffset.UtcNow.AddMinutes(-1)), Ct));

        (await Bob.GetFromJsonAsync<UserStatusSetupDto>(PresenceEvents.StatusPath, Ct))!.Mine.Status.ShouldBeNull();
        await WaitForAsync(async () => (await PeopleAsync(Admin)).Any(p => p.UserId == _bob.Id));
        (await PeopleAsync(Admin)).Single(p => p.UserId == _bob.Id).Status.ShouldBeNull();
        (await DoNotDisturbAsync(_bob.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Who_appears_offline_is_offline_for_everyone_else_and_back_online_when_he_stops()
    {
        await using var admin = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await admin.SubscribeAsync(PresenceEvents.Topic);
        await SetAsync(Bob, new SetUserStatusRequest(UserStatusKeys.Offline));

        // his connection is not announced
        await using var bob = await app.ConnectAsync(_bob.Id, _setup.TenantId);
        await Task.Delay(500, Ct);
        admin.Events.ShouldNotContain(e => Is(e, _bob.Id) && Presence(e).Online);
        (await PeopleAsync(Admin)).ShouldNotContain(p => p.UserId == _bob.Id);
        (await Admin.GetFromJsonAsync<Guid[]>(PresenceEvents.Path, Ct))!.ShouldNotContain(_bob.Id);
        (await Bob.GetFromJsonAsync<UserStatusSetupDto>(PresenceEvents.StatusPath, Ct))!.Mine.Status.ShouldBe(UserStatusKeys.Offline, "he sees his choice");

        await SetAsync(Bob, new SetUserStatusRequest(null));

        await admin.NextAsync(e => Is(e, _bob.Id) && Presence(e).Online);
        (await Admin.GetFromJsonAsync<Guid[]>(PresenceEvents.Path, Ct))!.ShouldContain(_bob.Id);
    }

    [Fact]
    public async Task Away_is_sent_once_per_change_and_offline_wins_over_it()
    {
        await using var admin = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await admin.SubscribeAsync(PresenceEvents.Topic);
        var bob = await app.ConnectAsync(_bob.Id, _setup.TenantId);
        await admin.NextAsync(e => Is(e, _bob.Id) && Presence(e).Online);

        (await Bob.PutAsJsonAsync(PresenceEvents.AwayPath, new SetUserAwayRequest(true), Ct)).EnsureSuccessStatusCode();
        (await Bob.PutAsJsonAsync(PresenceEvents.AwayPath, new SetUserAwayRequest(true), Ct)).EnsureSuccessStatusCode();

        await admin.NextAsync(e => Is(e, _bob.Id) && Presence(e).Away);
        await Task.Delay(300, Ct);
        admin.Events.Count(e => Is(e, _bob.Id) && Presence(e).Away).ShouldBe(1, "his second window said the same");
        Presence(admin.Events.Last(e => Is(e, _bob.Id))).Shown(DateTimeOffset.UtcNow).ShouldBe(UserStatusKeys.Away);

        await bob.DisposeAsync();
        var gone = Presence(await admin.NextAsync(e => Is(e, _bob.Id) && !Presence(e).Online));
        gone.Shown(DateTimeOffset.UtcNow).ShouldBe(UserStatusKeys.Offline);
    }

    [Fact]
    public async Task Statuses_stay_in_their_tenant()
    {
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        await using var other = await app.ConnectAsync(otherAdmin, otherTenant);
        await other.SubscribeAsync(PresenceEvents.Topic);
        await using var admin = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await admin.SubscribeAsync(PresenceEvents.Topic);
        await using var bob = await app.ConnectAsync(_bob.Id, _setup.TenantId);

        await SetAsync(Bob, new SetUserStatusRequest(UserStatusKeys.Busy, "Do not call"));

        await admin.NextAsync(e => Is(e, _bob.Id) && Presence(e).Status == UserStatusKeys.Busy);
        await Task.Delay(300, Ct);
        other.Events.ShouldNotContain(e => Is(e, _bob.Id));
        (await PeopleAsync(app.App.GetTestClient().AsUser(otherAdmin, otherTenant))).ShouldNotContain(p => p.UserId == _bob.Id);
    }

    [Fact]
    public async Task An_unknown_status_a_long_text_or_an_end_in_the_past_is_refused()
    {
        (await Bob.PutAsJsonAsync(PresenceEvents.StatusPath, new SetUserStatusRequest("vacation"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Bob.PutAsJsonAsync(PresenceEvents.StatusPath, new SetUserStatusRequest("busy", new string('x', 101)), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Bob.PutAsJsonAsync(PresenceEvents.StatusPath, new SetUserStatusRequest("busy", Until: DateTimeOffset.UtcNow.AddMinutes(-5)), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await app.App.GetTestClient().PutAsJsonAsync(PresenceEvents.StatusPath, new SetUserStatusRequest("busy"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void The_registration_replaces_and_removes_statuses_but_never_online_or_offline()
    {
        var options = new UserStatusOptions().Add(UserStatusKeys.Busy, "Do not disturb", "#c00", doNotDisturb: true).Remove(UserStatusKeys.Away);

        options.Statuses.ShouldHaveSingleItem().ShouldBe(new UserStatusDefinitionDto("busy", "Do not disturb", "#c00", null, true));
        options.Allows(UserStatusKeys.Away).ShouldBeFalse();
        options.Allows(UserStatusKeys.Offline).ShouldBeTrue();
        Should.Throw<ArgumentException>(() => options.Add(UserStatusKeys.Online, "Online", "success"));
        Should.Throw<ArgumentException>(() => options.Add(UserStatusKeys.Offline, "Offline", "grey"));
        new UserStatusOptions { AllowAppearOffline = false }.Allows(UserStatusKeys.Offline).ShouldBeFalse();
    }

    private async Task<IReadOnlySet<Guid>> DoNotDisturbAsync(Guid userId)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserPresence>().DoNotDisturbAsync([userId], Ct);
    }

    private static async Task<UserStatusSetupDto> SetAsync(HttpClient client, SetUserStatusRequest request) =>
        (await (await client.PutAsJsonAsync(PresenceEvents.StatusPath, request, Ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<UserStatusSetupDto>(Ct))!;

    private static async Task<PresenceDto[]> PeopleAsync(HttpClient client) => (await client.GetFromJsonAsync<PresenceDto[]>(PresenceEvents.UsersPath, Ct))!;

    private static bool Is(RealtimeEnvelope envelope, Guid userId) => envelope.Type == PresenceEvents.Changed && Presence(envelope).UserId == userId;

    private static PresenceDto Presence(RealtimeEnvelope envelope) => envelope.Payload.Deserialize<PresenceDto>(JsonSerializerOptions.Web)!;

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 100 && !await condition(); i++)
        {
            await Task.Delay(50, Ct);
        }
    }
}
