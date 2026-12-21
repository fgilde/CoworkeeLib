using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Contracts;
using Coworkee.Contracts.Notifications;
using System.Security.Claims;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NotificationTests : ClientTestBase
{
    private static readonly NotificationDto Unread = new(Guid.CreateVersion7(), "share", "A share for you", "Open it", "/shares/1", DateTimeOffset.UtcNow, null);
    private static readonly NotificationDto Read = new(Guid.CreateVersion7(), "info", "Old news", null, null, DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(-1));

    private static readonly Guid Me = Guid.CreateVersion7();

    public NotificationTests()
    {
        Api.GetUnreadNotificationCountAsync(Arg.Any<CancellationToken>()).Returns(new UnreadCountDto(1));
        Api.GetNotificationsAsync(Arg.Any<bool>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<bool>() ? new PagedResult<NotificationDto>([Unread], 1, 1, 25) : new PagedResult<NotificationDto>([Unread, Read], 2, 1, 25));
        Api.GetNotificationsAsync(Arg.Any<NotificationFilter>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<NotificationFilter>().UnreadOnly ? new PagedResult<NotificationDto>([Unread], 1, 1, 25) : new PagedResult<NotificationDto>([Unread, Read], 2, 1, 25));
        Api.GetNotificationCountsAsync(Arg.Any<CancellationToken>()).Returns(new NotificationCountsDto(2, 1, new Dictionary<string, int> { ["Shipment"] = 1 }));
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString()));
    }

    [Fact]
    public void Localized_notifications_are_translated_and_filled()
    {
        var localized = new NotificationDto(Guid.CreateVersion7(), "account.registration", "New registration", "{0} ({1}) waits for activation.", null,
            DateTimeOffset.UtcNow, null, ["Nia New", "nia@acme.test"]);
        Api.GetNotificationsAsync(Arg.Any<NotificationFilter>(), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>()).Returns(new PagedResult<NotificationDto>([localized], 1, 1, 25));

        var page = Render<Notifications>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("Nia New (nia@acme.test) waits for activation."));
    }

    [Fact]
    public async Task The_bell_opens_with_the_latest_and_a_link_to_all()
    {
        var popovers = Render<MudBlazor.MudPopoverProvider>();
        var bell = Render<NotificationBell>();

        await bell.Find("button[aria-label='Notifications']").ClickAsync(new());

        popovers.WaitForAssertion(() => popovers.Markup.ShouldContain("A share for you"));
        popovers.Markup.ShouldContain("/notifications");
    }

    // MudBlazor's overlapping badge sat 12px past the icon: the count stuck out of the app bar and was cut off at the top
    [Fact]
    public void The_unread_count_sits_inside_the_app_bar()
    {
        var bell = Render<NotificationBell>();

        bell.WaitForAssertion(() => bell.Find(".cw-notification-badge .mud-badge").TextContent.ShouldBe("1"));
        Layout.HeaderStyles.Css.ShouldContain(".cw-notification-badge .mud-badge.mud-badge-top.right { inset: auto auto calc(100% - 18px) calc(100% - 18px); }");
    }

    [Fact]
    public async Task The_page_lists_all_filters_unread_and_marks_them_read()
    {
        var page = Render<Notifications>();

        page.WaitForAssertion(() => page.FindAll("[data-notification]").Count.ShouldBe(2));
        await page.Find("[data-testid='unread-only'] input, input[data-testid='unread-only']").ChangeAsync(new() { Value = true });
        page.WaitForAssertion(() => page.FindAll("[data-notification]").Count.ShouldBe(1));
        await page.Find($"[data-notification='{Unread.Id}'] [data-testid='mark-read']").ClickAsync(new());
        await page.Find("[data-testid='mark-all']").ClickAsync(new());

        await Api.Received(1).MarkNotificationReadAsync(Unread.Id, Arg.Any<CancellationToken>());
        await Api.Received(1).MarkAllNotificationsReadAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_page_marks_unread_deletes_one_and_deletes_all_after_confirming()
    {
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var page = Render<Notifications>();
        page.WaitForAssertion(() => page.FindAll("[data-notification]").Count.ShouldBe(2));

        await page.Find($"[data-notification='{Read.Id}'] [data-testid='mark-unread']").ClickAsync(new());
        await page.Find($"[data-notification='{Read.Id}'] [data-testid='delete']").ClickAsync(new());
        var deleting = page.Find("[data-testid='delete-all']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Delete").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;

        await Api.Received(1).MarkNotificationUnreadAsync(Read.Id, Arg.Any<CancellationToken>());
        await Api.Received(1).DeleteNotificationAsync(Read.Id, Arg.Any<CancellationToken>());
        await Api.Received(1).DeleteAllNotificationsAsync(Arg.Any<CancellationToken>());
        await Api.DidNotReceive().MarkNotificationReadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_new_notification_updates_the_badge_live_and_shows_a_snackbar()
    {
        var snackbars = Render<MudSnackbarProvider>();
        var bell = Render<NotificationBell>();
        bell.WaitForAssertion(() => bell.Find("[data-testid='unread']").TextContent.ShouldBe("1"));

        Api.GetUnreadNotificationCountAsync(Arg.Any<CancellationToken>()).Returns(new UnreadCountDto(2));
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        realtime.Push($"user:{Me}", RealtimeEventTypes.EntityChanged, new EntityChangedPayload("Comment", "1", "Created", []));
        realtime.Push($"user:{Me}", RealtimeEventTypes.EntityChanged, new EntityChangedPayload("Notification", Unread.Id.ToString(), "Created", []));

        bell.WaitForAssertion(() => bell.Find("[data-testid='unread']").TextContent.ShouldBe("2"));
        snackbars.WaitForAssertion(() => snackbars.Markup.ShouldContain("A share for you"));
    }

    [Fact]
    public void A_burst_of_changes_reloads_once()
    {
        var bell = Render<NotificationBell>();
        bell.WaitForAssertion(() => bell.Find("[data-testid='unread']").TextContent.ShouldBe("1"));
        Api.ClearReceivedCalls();

        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        for (var i = 0; i < 5; i++)
        {
            realtime.Push($"user:{Me}", RealtimeEventTypes.EntityChanged, new EntityChangedPayload("Notification", i.ToString(), "Updated", ["ReadAt"]));
        }

        bell.WaitForAssertion(() => Api.Received(1).GetUnreadNotificationCountAsync(Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task The_inbox_shows_open_ones_by_default_filters_done_and_category_and_marks_done()
    {
        var page = Render<Notifications>();
        page.WaitForAssertion(() => page.FindAll("[data-notification]").Count.ShouldBe(2));
        await Api.Received().GetNotificationsAsync(new NotificationFilter(Done: false), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>());
        page.Find("[data-testid='state-open']").TextContent.ShouldContain("(2)");

        await page.Find("[data-testid='state-done']").ClickAsync(new());
        await Api.Received().GetNotificationsAsync(new NotificationFilter(Done: true), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>());
        await page.Find("[data-category='Shipment']").ClickAsync(new());
        await Api.Received().GetNotificationsAsync(new NotificationFilter(Category: "Shipment", Done: true), Arg.Any<PageRequest>(), Arg.Any<CancellationToken>());

        await page.Find($"[data-notification='{Unread.Id}'] [data-testid='mark-done']").ClickAsync(new());
        await Api.Received(1).MarkNotificationDoneAsync(Unread.Id, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preferences_save_each_change_and_the_follow_button_toggles()
    {
        Render<MudPopoverProvider>();
        var eta = new NotificationPreferenceDto("shipment.eta", "Shipment", "Estimated arrival changed", NotificationScope.Followed, true, false, NotificationScope.Followed, true, false);
        Api.GetNotificationPreferencesAsync(Arg.Any<CancellationToken>()).Returns([eta]);
        Api.SaveNotificationPreferenceAsync("shipment.eta", Arg.Any<SaveNotificationPreferenceRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => eta with { Email = c.Arg<SaveNotificationPreferenceRequest>().Email });
        var editor = Render<NotificationPreferencesEditor>();
        editor.WaitForAssertion(() => editor.Markup.ShouldContain("Estimated arrival changed"));

        await editor.Find("[data-testid='preference-email'] input, input[data-testid='preference-email']").ChangeAsync(new() { Value = true });
        await Api.Received(1).SaveNotificationPreferenceAsync("shipment.eta", new SaveNotificationPreferenceRequest(NotificationScope.Followed, true, true), Arg.Any<CancellationToken>());

        var shipment = Guid.CreateVersion7();
        Api.GetFollowStateAsync("Shipments", shipment, Arg.Any<CancellationToken>()).Returns(new FollowStateDto(false, true));
        Api.FollowAsync("Shipments", shipment, "S-1", Arg.Any<CancellationToken>()).Returns(new FollowStateDto(true, true));
        var button = Render<CoworkeeFollowButton>(p => p.Add(b => b.EntityType, "Shipments").Add(b => b.EntityId, shipment).Add(b => b.Title, "S-1"));
        button.WaitForAssertion(() => button.Find("[data-testid='follow']").TextContent.ShouldContain("Follow"));

        await button.Find("[data-testid='follow']").ClickAsync(new());
        button.WaitForAssertion(() => button.Find("[data-testid='follow']").TextContent.ShouldContain("Following"));
    }

    [Fact]
    public void The_follow_button_stays_hidden_where_following_is_not_allowed()
    {
        Api.GetFollowStateAsync("Shipments", Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns<FollowStateDto>(_ => throw new Api.ApiException(403, "forbidden", null));

        var button = Render<CoworkeeFollowButton>(p => p.Add(b => b.EntityType, "Shipments").Add(b => b.EntityId, Guid.CreateVersion7()));

        button.FindAll("[data-testid='follow']").ShouldBeEmpty();
    }
}
