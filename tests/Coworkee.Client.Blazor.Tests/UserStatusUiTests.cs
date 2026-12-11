using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.People;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The status of people: the dot on every avatar, its tooltip, the end of a chosen status, the own status in the user menu, quiet while busy.</summary>
public sealed class UserStatusUiTests : ClientTestBase
{
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();

    public UserStatusUiTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString())).SetPolicies(Security.PermissionPolicy.For(ChatPermissions.Use));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ChatPermissions.Use]);
        Api.GetUserCardsAsync(default!, default).ReturnsForAnyArgs([new UserCardDto(Bob, "Bob Builder", null)]);
        Render<MudPopoverProvider>();
    }

    private FakeRealtimeConnection Realtime => Services.GetRequiredService<FakeRealtimeConnection>();

    private Presence Presence => Services.GetRequiredService<Presence>();

    [Fact]
    public void The_avatar_shows_the_chosen_status_with_its_text_and_end_and_follows_it_live()
    {
        var until = DateTimeOffset.UtcNow.AddHours(3);
        Api.GetPresenceAsync(default).ReturnsForAnyArgs([new PresenceDto(Bob, true, "busy", "Weekly planning", until)]);

        var avatar = Render<UserAvatar>(p => p.Add(c => c.UserId, Bob));

        avatar.WaitForAssertion(() => avatar.Find("[data-status]").GetAttribute("data-status").ShouldBe("busy"));
        avatar.Find("[data-testid='presence-dot']").GetAttribute("style").ShouldContain("background:var(--mud-palette-error)");
        avatar.Find(".mud-tooltip-root").ShouldNotBeNull();

        Realtime.Push(PresenceEvents.Topic, PresenceEvents.Changed, new PresenceDto(Bob, true, Away: true));
        avatar.WaitForAssertion(() => avatar.Find("[data-status]").GetAttribute("data-status").ShouldBe("away"));
        avatar.Find("[data-testid='presence-dot']").GetAttribute("style").ShouldContain("var(--mud-palette-warning)");

        // offline wins, shown as an empty circle
        Realtime.Push(PresenceEvents.Topic, PresenceEvents.Changed, new PresenceDto(Bob, false));
        avatar.WaitForAssertion(() => avatar.Find("[data-status]").GetAttribute("data-status").ShouldBe("offline"));
        avatar.Find("[data-testid='presence-dot']").GetAttribute("style").ShouldContain("inset 0 0 0 2px");
    }

    [Fact]
    public async Task The_status_text_names_the_status_the_text_and_until_when_and_an_ended_status_falls_back()
    {
        Api.GetPresenceAsync(default).ReturnsForAnyArgs(
        [
            new PresenceDto(Bob, true, "busy", "Weekly planning", DateTimeOffset.UtcNow.AddMinutes(30)),
            new PresenceDto(Me, true, "busy", "Old", DateTimeOffset.UtcNow.AddMinutes(-1), Away: true),
        ]);

        var bob = await Presence.StatusAsync(Bob);
        (bob.Key, bob.Label, bob.Text).ShouldBe(("busy", "Busy", "Weekly planning"));
        bob.Until.ShouldNotBeNull();

        var ended = await Presence.StatusAsync(Me);
        (ended.Key, ended.Text, ended.Until).ShouldBe(("away", null, null), "its end passed: the automatic state");
        (await Presence.StatusAsync(Guid.CreateVersion7())).ShouldBe(UserStatusView.Offline);
        UserStatusView.CssColor("#ff8800").ShouldBe("#ff8800");
        UserStatusView.CssColor("info").ShouldBe("var(--mud-palette-info)");
    }

    [Fact]
    public async Task A_chosen_status_that_ends_while_shown_falls_back_without_an_event()
    {
        Api.GetPresenceAsync(default).ReturnsForAnyArgs([new PresenceDto(Bob, true, "busy", null, DateTimeOffset.UtcNow.AddMilliseconds(400))]);
        var avatar = Render<UserAvatar>(p => p.Add(c => c.UserId, Bob));
        avatar.WaitForAssertion(() => avatar.Find("[data-status]").GetAttribute("data-status").ShouldBe("busy"));

        avatar.WaitForAssertion(() => avatar.Find("[data-status]").GetAttribute("data-status").ShouldBe("online"), TimeSpan.FromSeconds(5));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task The_user_menu_lists_the_statuses_and_a_click_sets_one()
    {
        Api.SetUserStatusAsync(default!, default).ReturnsForAnyArgs(call => StatusSetup(new PresenceDto(Me, true, call.Arg<SetUserStatusRequest>().Status)));
        await Presence.StartAsync(Me);
        var menu = Render<UserStatusMenuItems>();

        menu.WaitForAssertion(() => menu.Find("[data-testid='status-current']").GetAttribute("data-status").ShouldBe("online"));
        menu.FindAll("[data-testid^='status-']").Select(e => e.GetAttribute("data-testid"))
            .ShouldBe(["status-current", "status-online", "status-busy", "status-away", "status-offline", "status-edit"]);
        menu.Find("[data-testid='status-offline']").TextContent.ShouldContain("Appear offline");

        await menu.Find("[data-testid='status-busy']").ClickAsync(new());

        await Api.Received(1).SetUserStatusAsync(new SetUserStatusRequest("busy"), Arg.Any<CancellationToken>());
        menu.WaitForAssertion(() => menu.Find("[data-testid='status-current']").GetAttribute("data-status").ShouldBe("busy"));
        menu.Find("[data-testid='status-current']").TextContent.ShouldContain("Calls do not ring, notifications are silent");
        Presence.DoNotDisturb.ShouldBeTrue();
    }

    [Fact]
    public async Task The_dialog_sets_a_status_with_text_and_end()
    {
        Api.SetUserStatusAsync(default!, default).ReturnsForAnyArgs(call =>
            StatusSetup(new PresenceDto(Me, true, call.Arg<SetUserStatusRequest>().Status, call.Arg<SetUserStatusRequest>().Text, call.Arg<SetUserStatusRequest>().Until)));
        await Presence.StartAsync(Me);
        var dialogs = Render<MudDialogProvider>();
        var menu = Render<UserStatusMenuItems>();
        menu.WaitForAssertion(() => menu.Find("[data-testid='status-edit']"));

        _ = menu.Find("[data-testid='status-edit']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("input[data-testid='status-dialog-text']"));
        dialogs.Find("input[data-testid='status-dialog-text']").Change("Back at 2 pm");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='status-dialog-save']").ClickAsync(new()));

        await Api.Received(1).SetUserStatusAsync(Arg.Is<SetUserStatusRequest>(r => r.Status == "busy" && r.Text == "Back at 2 pm" && r.Until == null), Arg.Any<CancellationToken>());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-testid='status-dialog']").ShouldBeEmpty());
        menu.WaitForAssertion(() => menu.Find("[data-testid='status-current']").TextContent.ShouldContain("Back at 2 pm"));
    }

    [Fact]
    public void The_end_of_a_status_is_counted_from_now_and_a_time_already_past_means_tomorrow()
    {
        var now = new DateTimeOffset(2026, 12, 8, 15, 10, 0, TimeSpan.FromHours(1));

        UserStatusDialog.Until(UserStatusDialog.Clear.Never, null, now).ShouldBeNull();
        UserStatusDialog.Until(UserStatusDialog.Clear.HalfHour, null, now).ShouldBe(now.AddMinutes(30));
        UserStatusDialog.Until(UserStatusDialog.Clear.Today, null, now).ShouldBe(new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.FromHours(1)));
        UserStatusDialog.Until(UserStatusDialog.Clear.At, new TimeSpan(17, 0, 0), now).ShouldBe(new DateTimeOffset(2026, 12, 8, 17, 0, 0, TimeSpan.FromHours(1)));
        UserStatusDialog.Until(UserStatusDialog.Clear.At, new TimeSpan(9, 0, 0), now).ShouldBe(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task While_the_user_does_not_want_to_be_disturbed_notifications_and_chat_messages_pop_up_no_snackbar()
    {
        Api.GetUserStatusAsync(default).ReturnsForAnyArgs(StatusSetup(new PresenceDto(Me, true, "busy")));
        ChatApi.GetUnreadCountAsync(default).ReturnsForAnyArgs(0);
        await Presence.StartAsync(Me);
        var snackbar = Render<MudSnackbarProvider>();
        var notifier = Render<ChatNotifier>();
        var badges = Services.GetRequiredService<Navigation.NavigationBadges>();
        notifier.WaitForAssertion(() => Realtime.Invocations.ShouldContain(("Subscribe", $"user:{Me}")));

        Realtime.Push($"user:{Me}", ChatEvents.Message,
            new ChatMessageDto(Guid.CreateVersion7(), Bob, Me, "Lunch?", DateTimeOffset.UtcNow, null) { ConversationId = Guid.CreateVersion7(), Html = "<p>Lunch?</p>" });

        notifier.WaitForAssertion(() => badges["/chat"].ShouldBe(1), TimeSpan.FromSeconds(5));
        await Task.Delay(200, Xunit.TestContext.Current.CancellationToken);
        snackbar.Markup.ShouldNotContain("Lunch?");
    }

    [Fact]
    public async Task An_idle_window_elsewhere_does_not_turn_away_someone_who_works_in_this_one()
    {
        await Presence.StartAsync(Me);
        await Presence.IdleChanged(false);
        Api.ClearReceivedCalls();
        Api.GetUserStatusAsync(default).ReturnsForAnyArgs(StatusSetup(new PresenceDto(Me, true, Away: true)));

        // another device went idle: this active window takes it back
        Realtime.Push(PresenceEvents.Topic, PresenceEvents.Changed, new PresenceDto(Me, true, Away: true));
        await WaitForAway(false, 1);

        // idle here too: it does not argue with the server
        await Presence.IdleChanged(true);
        Api.ClearReceivedCalls();
        Realtime.Push(PresenceEvents.Topic, PresenceEvents.Changed, new PresenceDto(Me, true, Text: "x", Away: true));
        await Task.Delay(200, Xunit.TestContext.Current.CancellationToken);
        await Api.DidNotReceive().SetUserAwayAsync(false, Arg.Any<CancellationToken>());
    }

    private async Task WaitForAway(bool away, int times)
    {
        for (var i = 0; i < 50 && Api.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(Api.SetUserAwayAsync) && Equals(c.GetArguments()[0], away)) < times; i++)
        {
            await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
        }

        await Api.Received(times).SetUserAwayAsync(away, Arg.Any<CancellationToken>());
    }
}
