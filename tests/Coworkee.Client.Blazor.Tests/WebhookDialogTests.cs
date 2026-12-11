using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Webhooks;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Coworkee.Contracts.Webhooks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The create/edit dialog of a webhook: events per entity, filters with the query builder, secret, test delivery and how to verify.</summary>
public sealed class WebhookDialogTests : ClientTestBase
{
    private static readonly Guid WebhookId = Guid.CreateVersion7();
    private readonly IWebhooksApi _webhooks = Substitute.For<IWebhooksApi>();
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;

    private static readonly WebhookEventTypeDto[] Types =
    [
        Entity("products", "Products", "created"), Entity("products", "Products", "updated"), Entity("products", "Products", "deleted"),
        Entity("shipments", "Shipments", "created", watched: true), Entity("shipments", "Shipments", "updated", watched: true),
        new("order.shipped", "An order left the warehouse") { Kind = WebhookEventKind.App },
        new("workflow.transitioned", null) { Kind = WebhookEventKind.Domain },
    ];

    public WebhookDialogTests()
    {
        Services.AddSingleton(_webhooks);
        _webhooks.CreateAsync(default!, default).ReturnsForAnyArgs(new WebhookSecretDto(WebhookId, "whsec_new"));
        _webhooks.GetFilterFieldsAsync(default!, default, default).ReturnsForAnyArgs([new DataFilterFieldDto("Name", QueryFieldType.Text, false, false, null, false, null)]);
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private static WebhookEventTypeDto Entity(string prefix, string set, string action, bool watched = false) =>
        new($"{prefix}.{action}", null) { Kind = WebhookEventKind.Entity, EntitySet = set, Action = action, Watched = watched };

    private static WebhookEventTypeDto System(string prefix, string set, string action, string description) =>
        new($"{prefix}.{action}", description) { Kind = WebhookEventKind.Entity, EntitySet = set, Action = action, System = true };

    private async Task<Task<DialogResult?>> OpenAsync(WebhookSubscriptionDto? webhook = null, WebhookInfoDto? info = null, WebhookEventTypeDto[]? types = null)
    {
        var service = Services.GetRequiredService<IDialogService>();
        var reference = await _dialogs.InvokeAsync(() => service.ShowAsync<WebhookDialog>("Webhook", new DialogParameters<WebhookDialog>
        {
            { d => d.Webhook, webhook },
            { d => d.EventTypes, types ?? Types },
            { d => d.Info, info ?? new WebhookInfoDto(true, false) },
        }));
        _dialogs.WaitForElement("[data-testid='webhook-dialog']");
        return reference.Result;
    }

    private Task ClickAsync(string selector) => _dialogs.InvokeAsync(() => _dialogs.Find(selector).ClickAsync(new MouseEventArgs()));

    private Task TabAsync(string text) => _dialogs.InvokeAsync(() => _dialogs.FindAll(".mud-tab").First(t => t.TextContent.Contains(text, StringComparison.Ordinal)).ClickAsync(new MouseEventArgs()));

    [Fact]
    public async Task Events_are_grouped_by_entity_with_a_choice_for_all_and_saved_as_patterns()
    {
        var result = await OpenAsync();
        await _dialogs.Find("input[data-testid='webhook-url']").ChangeAsync(new ChangeEventArgs { Value = "https://erp.example.com/in" });
        await TabAsync("Events");

        _dialogs.FindAll("[data-entity]").Select(e => e.GetAttribute("data-entity")).ShouldBe(["Products", "Shipments"]);
        _dialogs.Find("[data-entity='Shipments']").TextContent.ShouldContain("watched");
        _dialogs.Find("[data-testid='webhook-domain-events']").TextContent.ShouldContain("workflow.transitioned");
        _dialogs.Find("[data-testid='webhook-app-events']").TextContent.ShouldContain("order.shipped");

        await _dialogs.Find("input[data-testid='all-Products']").ChangeAsync(new ChangeEventArgs { Value = true });
        await ClickAsync("[data-event='shipments.updated']");
        await ClickAsync("[data-event='workflow.transitioned']");
        await ClickAsync("[data-testid='webhook-save']");

        await _webhooks.Received(1).CreateAsync(Arg.Is<WebhookRequest>(r => r.Events.SequenceEqual(new[] { "products.*", "shipments.updated", "workflow.transitioned" })),
            Arg.Any<CancellationToken>());
        ((await result)!.Data as WebhookSecretDto)!.Secret.ShouldBe("whsec_new");
    }

    [Fact]
    public async Task Sets_show_their_titles_in_the_event_picker_and_the_filters()
    {
        WebhookEventTypeDto[] types =
        [
            Entity("document_types", "DocumentTypes", "created") with { SetTitle = "Document types" },
            Entity("cms_pages", "CmsPages", "created") with { SetTitle = "CMS pages" },
            Entity("order_lines", "OrderLines", "created"),
        ];
        await OpenAsync(types: types);
        await TabAsync("Events");

        _dialogs.Find("[data-entity='DocumentTypes']").TextContent.ShouldContain("Document types");
        _dialogs.Find("[data-entity='CmsPages']").TextContent.ShouldContain("CMS pages");
        // without a title from the server: the set's name in words
        _dialogs.Find("[data-entity='OrderLines']").TextContent.ShouldContain("Order lines");
        _dialogs.FindAll("[data-entity]").Select(e => e.TextContent).ShouldAllBe(text => !text.Contains("DocumentTypes") && !text.Contains("CmsPages"));
        await _dialogs.Find("input[data-testid='webhook-event-search']").InputAsync(new ChangeEventArgs { Value = "cms p" });
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-entity]").Select(e => e.GetAttribute("data-entity")).ShouldBe(["CmsPages"]));
        await _dialogs.Find("input[data-testid='webhook-event-search']").InputAsync(new ChangeEventArgs { Value = "" });
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-entity]").Count.ShouldBe(3));

        await _dialogs.InvokeAsync(() => ClickAsync("[data-event='cms_pages.created']"));
        await TabAsync("Filters");
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-filter-set='CmsPages']").TextContent.ShouldContain("CMS pages"));
    }

    [Fact]
    public async Task System_events_follow_the_entities_under_System_by_their_readable_names()
    {
        WebhookEventTypeDto[] system =
        [
            System("users", "Users", "created", "User created"), System("users", "Users", "role_added", "Role given to user"),
            System("groups", "Groups", "deleted", "Group deleted"), System("groups", "Groups", "member_added", "Member added to group"),
        ];
        var result = await OpenAsync(types: [.. Types, .. system]);
        await _dialogs.Find("input[data-testid='webhook-url']").ChangeAsync(new ChangeEventArgs { Value = "https://erp.example.com/in" });
        await TabAsync("Events");

        _dialogs.Find("[data-testid='webhook-entities']").TextContent.ShouldBe("Entities");
        _dialogs.Find("[data-testid='webhook-system-events']").TextContent.ShouldBe("System");
        _dialogs.FindAll("[data-entity]").Select(e => e.GetAttribute("data-entity")).ShouldBe(["Products", "Shipments", "Groups", "Users"]);
        _dialogs.FindAll("[data-entity='Users'] [data-event]").Select(e => e.TextContent.Trim()).ShouldBe(["User created", "Role given to user"]);
        _dialogs.Find("[data-event='groups.member_added']").TextContent.ShouldContain("Member added to group");
        _dialogs.Find("[data-event='products.created']").TextContent.ShouldContain("created");

        // the readable names are searched too
        await _dialogs.Find("input[data-testid='webhook-event-search']").InputAsync(new ChangeEventArgs { Value = "given to" });
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-entity]").Select(e => e.GetAttribute("data-entity")).ShouldBe(["Users"]));
        _dialogs.FindAll("[data-testid='webhook-entities']").ShouldBeEmpty();
        await _dialogs.Find("input[data-testid='webhook-event-search']").InputAsync(new ChangeEventArgs { Value = "" });

        _dialogs.WaitForAssertion(() => _dialogs.FindAll("input[data-testid='all-Groups']").ShouldNotBeEmpty());
        await _dialogs.Find("input[data-testid='all-Groups']").ChangeAsync(new ChangeEventArgs { Value = true });
        await ClickAsync("[data-event='users.role_added']");
        await ClickAsync("[data-testid='webhook-save']");

        await _webhooks.Received(1).CreateAsync(Arg.Is<WebhookRequest>(r => r.Events.SequenceEqual(new[] { "groups.*", "users.role_added" })), Arg.Any<CancellationToken>());
        (await result).ShouldNotBeNull();
    }

    [Fact]
    public async Task The_search_narrows_the_events()
    {
        await OpenAsync();
        await TabAsync("Events");

        await _dialogs.Find("input[data-testid='webhook-event-search']").InputAsync(new ChangeEventArgs { Value = "ship" });

        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-entity]").Select(e => e.GetAttribute("data-entity")).ShouldBe(["Shipments"]));
        _dialogs.FindAll("[data-testid='webhook-domain-events']").ShouldBeEmpty();
        _dialogs.Find("[data-testid='webhook-app-events']").TextContent.ShouldContain("order.shipped");
    }

    [Fact]
    public async Task A_filter_per_entity_and_the_match_mode_are_saved_with_the_endpoint()
    {
        var filter = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Name", Operator = QueryOperator.Equal, Value = "Lamp" }] });
        var webhook = new WebhookSubscriptionDto(WebhookId, "https://erp.example.com/in", null, ["products.updated"], true, 0, null, DateTimeOffset.UtcNow)
        {
            Filters = new Dictionary<string, string> { ["Products"] = filter },
        };
        await OpenAsync(webhook);
        await TabAsync("Filters");

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-filter-set='Products']").ShouldNotBeNull());
        _dialogs.FindAll("[data-filter-set='Shipments']").ShouldBeEmpty();
        await _webhooks.Received().GetFilterFieldsAsync("Products", Arg.Any<IReadOnlyCollection<string>?>(), Arg.Any<CancellationToken>());
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-mode='StartsToMatch']").ClickAsync(new MouseEventArgs()));
        await ClickAsync("[data-testid='webhook-save']");

        await _webhooks.Received(1).UpdateAsync(WebhookId, Arg.Is<WebhookRequest>(r =>
            r.FilterMode == WebhookFilterMode.StartsToMatch && r.Filters!.Count == 1 && QueryJson.Deserialize(r.Filters["Products"])!.Rules().Single().Value == "Lamp"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    // the match mode as two cards that say what each sends and what it is for; a radio group for the keyboard and screen readers
    public async Task The_match_modes_are_cards_chosen_by_click_or_keyboard()
    {
        await OpenAsync(new WebhookSubscriptionDto(WebhookId, "https://erp.example.com/in", null, ["products.updated"], true, 0, null, DateTimeOffset.UtcNow));
        await TabAsync("Filters");

        _dialogs.Find("[data-testid='webhook-filter-mode']").GetAttribute("role").ShouldBe("radiogroup");
        var sync = _dialogs.Find("[data-mode='NewStateMatches']");
        sync.GetAttribute("role").ShouldBe("radio");
        sync.GetAttribute("aria-checked").ShouldBe("true");
        sync.TextContent.ShouldContain("Every change of matching rows");
        sync.TextContent.ShouldContain("To keep another system in sync");
        var trigger = _dialogs.Find("[data-mode='StartsToMatch']");
        trigger.GetAttribute("aria-checked").ShouldBe("false");
        trigger.TextContent.ShouldContain("As a trigger");
        _dialogs.FindAll("[data-testid='webhook-starts-hint']").ShouldBeEmpty();

        await _dialogs.Find("[data-mode='StartsToMatch']").KeyDownAsync(new KeyboardEventArgs { Key = " " });

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-mode='StartsToMatch']").GetAttribute("aria-checked").ShouldBe("true"));
        _dialogs.Find("[data-mode='NewStateMatches']").GetAttribute("aria-checked").ShouldBe("false");
        _dialogs.Find("[data-testid='webhook-starts-hint']").ShouldNotBeNull();
        // other keys do not choose
        await _dialogs.Find("[data-mode='NewStateMatches']").KeyDownAsync(new KeyboardEventArgs { Key = "a" });
        _dialogs.Find("[data-mode='StartsToMatch']").GetAttribute("aria-checked").ShouldBe("true");
    }

    [Fact]
    public async Task Without_filters_allowed_there_is_no_filter_tab()
    {
        await OpenAsync(info: new WebhookInfoDto(false, false));
        // without Midway in the app host no capture target is offered
        _dialogs.FindAll("[data-testid='webhook-midway']").ShouldBeEmpty();

        _dialogs.FindAll(".mud-tab").Select(t => t.TextContent.Trim()).ShouldNotContain("Filters");
        _dialogs.FindAll(".mud-tab").Select(t => t.TextContent.Trim()).ShouldContain(t => t.Contains("How to verify"));
    }

    [Fact]
    public async Task With_midway_the_dialog_offers_its_capture_listener_as_address()
    {
        await OpenAsync(info: new WebhookInfoDto(true, false, "http://midway:9001/webhooks"));
        _dialogs.Find("[data-testid='webhook-midway']").TextContent.ShouldContain("capture listener");

        await ClickAsync("[data-testid='webhook-midway-use']");

        _dialogs.WaitForAssertion(() => _dialogs.Find("input[data-testid='webhook-url']").GetAttribute("value").ShouldBe("http://midway:9001/webhooks"));
        _dialogs.FindAll("[data-testid='webhook-midway']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_test_delivery_shows_the_request_and_the_response()
    {
        var delivery = Guid.CreateVersion7();
        _webhooks.SendTestAsync(WebhookId, Arg.Any<CancellationToken>()).Returns(delivery);
        _webhooks.GetDeliveryAsync(delivery, Arg.Any<CancellationToken>()).Returns(new WebhookDeliveryDto(delivery, WebhookId, Guid.CreateVersion7(),
            WebhookEventTypes.Test, WebhookDeliveryStatus.Succeeded, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, 200, 42, null,
            "POST https://erp.example.com/in\nwebhook-signature: v1,***", "HTTP 200\n\nthanks"));
        await OpenAsync(new WebhookSubscriptionDto(WebhookId, "https://erp.example.com/in", null, ["*"], true, 0, null, DateTimeOffset.UtcNow));
        await TabAsync("Test");

        await ClickAsync("[data-testid='webhook-send-test']");

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='webhook-test-result']").TextContent.ShouldContain("HTTP 200"));
        _dialogs.Find("[data-testid='webhook-test-request']").TextContent.ShouldContain("webhook-signature: v1,***");
        _dialogs.Find("[data-testid='webhook-test-response']").TextContent.ShouldContain("thanks");
    }

    [Fact]
    public async Task Closing_the_dialog_stops_following_the_test_delivery()
    {
        var delivery = Guid.CreateVersion7();
        _webhooks.SendTestAsync(WebhookId, Arg.Any<CancellationToken>()).Returns(delivery);
        _webhooks.GetDeliveryAsync(delivery, Arg.Any<CancellationToken>()).Returns(new WebhookDeliveryDto(delivery, WebhookId, Guid.CreateVersion7(),
            WebhookEventTypes.Test, WebhookDeliveryStatus.Pending, 0, DateTimeOffset.UtcNow, null, null, null, null, null, null, null));
        await OpenAsync(new WebhookSubscriptionDto(WebhookId, "https://erp.example.com/in", null, ["*"], true, 0, null, DateTimeOffset.UtcNow));
        await TabAsync("Test");
        var testing = ClickAsync("[data-testid='webhook-send-test']");
        _dialogs.WaitForAssertion(() => Polls().ShouldBeGreaterThan(0));

        await _dialogs.InvokeAsync(() => _dialogs.FindComponent<WebhookDialog>().Instance.Dispose());
        await testing;
        var polls = Polls();
        await Task.Delay(1500, Xunit.TestContext.Current.CancellationToken);

        Polls().ShouldBe(polls);
    }

    private int Polls() => _webhooks.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IWebhooksApi.GetDeliveryAsync));

    [Fact]
    public async Task Starts_to_match_tells_that_related_rows_are_not_taken()
    {
        await OpenAsync(new WebhookSubscriptionDto(WebhookId, "https://erp.example.com/in", null, ["products.updated"], true, 0, null, DateTimeOffset.UtcNow)
        {
            FilterMode = WebhookFilterMode.StartsToMatch,
        });
        await TabAsync("Filters");

        _dialogs.Find("[data-testid='webhook-starts-hint']").TextContent.ShouldContain("related rows");
    }

    [Fact]
    public async Task The_secret_is_revealed_on_request_and_rotated_after_asking()
    {
        _webhooks.GetSecretAsync(WebhookId, Arg.Any<CancellationToken>()).Returns(new WebhookSecretDto(WebhookId, "whsec_current"));
        _webhooks.RotateSecretAsync(WebhookId, Arg.Any<CancellationToken>()).Returns(new WebhookSecretDto(WebhookId, "whsec_rotated"));
        await OpenAsync(new WebhookSubscriptionDto(WebhookId, "https://erp.example.com/in", null, ["*"], true, 0, null, DateTimeOffset.UtcNow));
        await TabAsync("Secret");
        _dialogs.FindAll("[data-testid='webhook-secret-value']").ShouldBeEmpty();

        await ClickAsync("[data-testid='webhook-reveal']");
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='webhook-secret-value']").TextContent.ShouldContain("whsec_current"));

        var rotating = ClickAsync("[data-testid='webhook-rotate']");
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").Count(b => b.TextContent.Trim() == "Rotate secret").ShouldBeGreaterThan(1));
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button").Last(b => b.TextContent.Trim() == "Rotate secret").ClickAsync(new MouseEventArgs()));
        await rotating;

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='webhook-secret-value']").TextContent.ShouldContain("whsec_rotated"));
    }

    [Fact]
    public async Task How_to_verify_explains_the_headers_and_shows_samples()
    {
        await OpenAsync();
        await TabAsync("How to verify");

        var help = _dialogs.Find("[data-testid='webhook-verify-help']");
        help.TextContent.ShouldContain("webhook-signature");
        help.TextContent.ShouldContain("Every delivery has a different signature");
        help.TextContent.ShouldContain("WebhookSignature.Verify");
    }
}
