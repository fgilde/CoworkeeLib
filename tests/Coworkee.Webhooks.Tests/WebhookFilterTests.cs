using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Query;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Webhooks;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Realtime.Watch;
using Coworkee.Contracts.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Webhooks.Tests;

/// <summary>
/// Webhooks v2: filters per endpoint (new state matches or starts to match, read as the owner), every app set with exclusions, watched sets as event
/// sources and the settings that override the options live.
/// </summary>
public sealed class WebhookFilterTests(WebhooksApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static string NameIs(string name, QueryOperator op = QueryOperator.Equal) =>
        QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Name", Operator = op, Value = name }] });

    [Fact]
    public async Task The_filter_mode_column_defaults_to_new_state_matches_so_a_migration_fills_existing_rows()
    {
        var script = await app.WithDbAsync(null, _setup.TenantId, db => Task.FromResult(db.Database.GenerateCreateScript()));

        script.Split('\n').Single(l => l.Contains("FilterMode", StringComparison.Ordinal)).ShouldContain("'NewStateMatches'");
    }

    [Fact]
    public async Task New_state_matches_sends_created_and_updated_rows_that_pass()
    {
        await SubscribeAsync(Admin, ["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") });

        var lamp = await AddGadgetAsync("Lamp");
        var desk = await AddGadgetAsync("Desk");
        await app.SettleAsync();
        Types().ShouldBe(["gadgets.created"]);

        await ChangeGadgetAsync(lamp, g => g.Price = 20);
        await ChangeGadgetAsync(desk, g => g.Price = 30);
        await ChangeGadgetAsync(desk, g => g.Name = "Lamp");
        await app.SettleAsync();
        Types().ShouldBe(["gadgets.created", "gadgets.updated", "gadgets.updated"]);
    }

    [Fact]
    public async Task Starts_to_match_sends_only_the_update_that_makes_a_row_pass()
    {
        await SubscribeAsync(Admin, ["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") }, WebhookFilterMode.StartsToMatch);

        var gadget = await AddGadgetAsync("Desk");
        await app.SettleAsync();
        app.Received.ShouldBeEmpty();

        await ChangeGadgetAsync(gadget, g => g.Name = "Lamp");
        await app.SettleAsync();
        await ChangeGadgetAsync(gadget, g => g.Price = 99);
        await app.SettleAsync();

        var received = app.Received.ShouldHaveSingleItem();
        var data = JsonDocument.Parse(received.Body).RootElement.GetProperty("data");
        (data.GetProperty("name").GetString(), data.GetProperty("price").GetDecimal()).ShouldBe(("Lamp", 10m));

        // a created row that passes counts as starting to match
        await AddGadgetAsync("Lamp");
        await app.SettleAsync();
        Types().ShouldBe(["gadgets.updated", "gadgets.created"]);
    }

    [Fact]
    public async Task A_filter_never_shows_rows_or_properties_the_owner_may_not_read()
    {
        // the row filter of the set hides "secret": a filter naming it lets nothing through
        await SubscribeAsync(Admin, ["gadgets.created"], new Dictionary<string, string> { ["Gadgets"] = NameIs("secret") });
        await AddGadgetAsync("secret");
        await app.SettleAsync();
        app.Received.ShouldBeEmpty();

        // a filter on a property the owner may not see is refused, and the fields offered leave it out
        var viewer = app.As(await CreateUserAsync("viewer@acme.test", WebhookPermissions.Manage, GadgetPermissions.View), _setup.TenantId);
        var byPrice = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Price", Operator = QueryOperator.GreaterThan, Value = "5" }] });
        (await viewer.PostAsJsonAsync("/api/v1/webhooks", Request(["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = byPrice }), Ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        var fields = await viewer.GetFromJsonAsync<DataFilterFieldDto[]>("/api/v1/webhooks/fields/Gadgets", Ct);
        fields!.Select(f => f.Name).ShouldContain("Name");
        fields.Select(f => f.Name).ShouldNotContain("Price");
        fields.Select(f => f.Name).ShouldNotContain("Cost");
        (await Admin.GetFromJsonAsync<DataFilterFieldDto[]>("/api/v1/webhooks/fields/Gadgets", Ct))!.Select(f => f.Name).ShouldContain("Price");

        // rules that do not fit the set are refused
        var unknown = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Colour", Operator = QueryOperator.Equal, Value = "red" }] });
        (await Admin.PostAsJsonAsync("/api/v1/webhooks", Request(["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = unknown }), Ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync("/api/v1/webhooks", Request(["gadgets.*"], new Dictionary<string, string> { ["Widgets"] = NameIs("x") }), Ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_filter_fields_and_settings_need_their_permissions()
    {
        var nobody = app.As(await CreateUserAsync("nobody@acme.test"), _setup.TenantId);
        var blind = app.As(await CreateUserAsync("blind@acme.test", WebhookPermissions.Manage), _setup.TenantId);

        (await nobody.GetAsync("/api/v1/webhooks/fields/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await nobody.GetAsync("/api/v1/webhooks/info", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await blind.GetAsync("/api/v1/webhooks/fields/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await blind.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [WebhookSettingNames.RequireHttps] = "false" }), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Endpoints_and_events_of_another_tenant_stay_apart()
    {
        var other = Guid.CreateVersion7();
        await app.WithDbAsync<int>(null, other, db =>
        {
            db.Add(new WebhookSubscription { TenantId = other, Url = app.ReceiverUrl + "?other", ProtectedSecret = "x", Events = ["*"], OwnerId = Guid.CreateVersion7() });
            return db.SaveChangesAsync(Ct);
        });
        await SubscribeAsync(Admin, ["gadgets.created"]);

        await AddGadgetAsync("Lamp");
        await app.SettleAsync();

        app.Received.ShouldHaveSingleItem().Query.ShouldBe(string.Empty);
        (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.ShouldHaveSingleItem().Url.ShouldBe(app.ReceiverUrl);
    }

    [Fact]
    public async Task All_entities_offers_the_app_sets_and_watched_sets_but_not_excluded_or_library_ones()
    {
        var types = (await Admin.GetFromJsonAsync<WebhookEventTypeDto[]>("/api/v1/webhooks/event-types", Ct))!;

        types.Where(t => t is { Kind: WebhookEventKind.Entity, System: false }).Select(t => t.Name).ShouldBe(["gadgets.created", "gadgets.deleted", "gadgets.updated", "parcels.created", "parcels.updated"]);
        // the library's other sets stay out; its users, groups, roles and tenants come as system events
        types.Where(t => t.System).Select(t => t.EntitySet).Distinct().Order(StringComparer.Ordinal).ShouldBe(["Groups", "Roles", "Tenants", "Users"]);
        types.Where(t => t.EntitySet == "Parcels").ShouldAllBe(t => t.Watched);
        types.Single(t => t.Name == "gadgets.updated").ShouldSatisfyAllConditions(t => t.EntitySet.ShouldBe("Gadgets"), t => t.Action.ShouldBe("updated"), t => t.Watched.ShouldBeFalse());
        types.Single(t => t.Name == "workflow.transitioned").Kind.ShouldBe(WebhookEventKind.Domain);
        types.Single(t => t.Name == "order.shipped").Kind.ShouldBe(WebhookEventKind.App);

        // an excluded set writes no outbox row
        await SubscribeAsync(Admin, ["*"]);
        await app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            db.Add(new Widget { Name = "Cog", TenantId = _setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        (await app.WithDbAsync(null, _setup.TenantId, db => db.Set<OutboxMessage>().Where(m => m.Type.Contains(nameof(WebhookEntityChanged))).Select(m => m.Payload).ToListAsync(Ct)))
            .ShouldNotContain(p => p.Contains("\"Widgets\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rows_a_watch_finds_become_events_once_however_many_instances_find_them()
    {
        await SubscribeAsync(Admin, ["parcels.updated"], new Dictionary<string, string> { ["Parcels"] = QueryJson.Serialize(new QueryGroup
        {
            Children = [new QueryRule { Field = "Code", Operator = QueryOperator.StartsWith, Value = "P-" }],
        }) });
        var watcher = app.App.Services.GetRequiredService<RealtimeWatcher>();
        var state = app.App.Services.GetRequiredService<RealtimeWatches>().Find(nameof(Parcel))!;
        state.Watermark = null;
        await watcher.LookAsync(state, Ct); // the first look only takes the newest date
        var at = DateTimeOffset.UtcNow;
        var parcel = await AddParcelAsync("P-1", at);
        await AddParcelAsync("X-1", at);

        // the real watch reads the rows; a second instance would find the same change and write the same event
        await watcher.LookAsync(state, Ct);
        var listener = app.App.Services.GetServices<IRealtimeWatchListener>().OfType<WebhookWatchListener>().Single();
        await listener.ChangedAsync(typeof(Parcel), [new(parcel.ToString(), null, Contracts.Realtime.EntityChangedPayload.Updated, (await ParcelDateAsync(parcel)))], Ct);
        await app.SettleAsync();

        var received = app.Received.ShouldHaveSingleItem();
        var body = JsonDocument.Parse(received.Body).RootElement;
        (body.GetProperty("type").GetString(), body.GetProperty("tenant").GetGuid()).ShouldBe(("parcels.updated", _setup.TenantId));
        body.GetProperty("data").GetProperty("code").GetString().ShouldBe("P-1");
    }

    private Task<DateTimeOffset?> ParcelDateAsync(Guid id) =>
        app.WithDbAsync(null, Guid.Empty, db => db.Set<Parcel>().Where(p => p.Id == id).Select(p => p.UpdatedUtc).SingleAsync(Ct));

    [Fact]
    public async Task Settings_override_the_options_live_and_reset_to_the_code_values()
    {
        try
        {
            // http is allowed by the code values of the test app; the setting forbids it at once
            await SetAsync(WebhookSettingNames.RequireHttps, "true");
            (await Admin.PostAsJsonAsync("/api/v1/webhooks", Request(["*"]), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            await SetAsync(WebhookSettingNames.RequireHttps, null);
            await SubscribeAsync(Admin, ["order.shipped"]);

            // one attempt only: a failed delivery is not retried
            await SetAsync(WebhookSettingNames.MaxAttempts, "1");
            app.ReceiverStatus = 500;
            await PublishAsync("order.shipped", new { order = 1 });
            await app.SettleAsync();
            var delivery = (await Admin.GetFromJsonAsync<WebhookDeliveryDto[]>("/api/v1/webhooks/deliveries", Ct))!.ShouldHaveSingleItem();
            (delivery.Status, delivery.Attempts).ShouldBe((WebhookDeliveryStatus.Failed, 1));

            // switched off, filters are refused and the page hides them
            await SetAsync(WebhookSettingNames.Filters, "false");
            (await Admin.GetFromJsonAsync<WebhookInfoDto>("/api/v1/webhooks/info", Ct)).ShouldBe(new WebhookInfoDto(false, true, AllEndpoints: true));
            (await Admin.PostAsJsonAsync("/api/v1/webhooks", Request(["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") }), Ct)).StatusCode
                .ShouldBe(HttpStatusCode.BadRequest);

            var definitions = await Admin.GetFromJsonAsync<JsonElement>("/api/v1/settings/definitions", Ct);
            definitions.GetRawText().ShouldContain(WebhookSettingNames.AllowedPorts);
        }
        finally
        {
            await SetAsync(WebhookSettingNames.RequireHttps, null);
            await SetAsync(WebhookSettingNames.MaxAttempts, null);
            await SetAsync(WebhookSettingNames.Filters, null);
        }

        (await Admin.GetFromJsonAsync<WebhookInfoDto>("/api/v1/webhooks/info", Ct)).ShouldBe(new WebhookInfoDto(true, true, AllEndpoints: true));
    }

    [Fact]
    public async Task A_change_without_filters_keeps_the_stored_ones_and_an_empty_map_removes_them()
    {
        await SubscribeAsync(Admin, ["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") });
        var id = (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.Single().Id;

        (await Admin.PutAsJsonAsync($"/api/v1/webhooks/{id}", Request(["gadgets.*"]), Ct)).EnsureSuccessStatusCode();
        (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.Single().Filters.Keys.ShouldBe(["Gadgets"]);

        (await Admin.PutAsJsonAsync($"/api/v1/webhooks/{id}", Request(["gadgets.*"], new Dictionary<string, string>()), Ct)).EnsureSuccessStatusCode();
        (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.Single().Filters.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rows_saved_before_the_filters_column_read_as_endpoints_without_filters()
    {
        await SubscribeAsync(Admin, ["gadgets.created"]);
        // a migration of an existing table may fill the new column with an empty string
        await app.WithDbAsync<int>(null, _setup.TenantId, db => db.Database.ExecuteSqlRawAsync("""update cw."WebhookSubscriptions" set "Filters" = '' """, Ct));

        var listed = await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct);
        await AddGadgetAsync("Lamp");
        await app.SettleAsync();

        listed!.ShouldHaveSingleItem().Filters.ShouldBeEmpty();
        app.Received.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_change_carries_values_only_for_a_filtered_set_and_only_those_its_filters_name()
    {
        await SubscribeAsync(Admin, ["gadgets.*"]);
        await AddGadgetAsync("Desk");
        (await OutboxPayloadsAsync()).ShouldAllBe(p => !p.Contains("Before") && !p.Contains("After"));

        await SubscribeAsync(Admin, ["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") });
        var lamp = await AddGadgetAsync("Lamp");
        await ChangeGadgetAsync(lamp, g => g.Price = 99);

        var payloads = (await OutboxPayloadsAsync()).Select(p => JsonDocument.Parse(p).RootElement).Where(p => p.GetProperty("Key").GetString() == lamp.ToString()).ToList();
        payloads.Count.ShouldBe(2);
        payloads.ShouldAllBe(p => p.GetProperty("After").EnumerateObject().Select(v => v.Name).SequenceEqual(new[] { "Name" }));
        // the update is the one with a state before; both messages have the same moment, and SQL Server orders their ids its own way
        payloads.Single(p => p.TryGetProperty("Before", out _)).GetProperty("Before").EnumerateObject().Select(v => v.Name).ShouldBe(["Name"]);
    }

    [Fact]
    public async Task A_change_without_a_value_its_filter_names_reaches_no_endpoint()
    {
        await SubscribeAsync(Admin, ["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") });
        var lamp = await AddGadgetAsync("Lamp");
        await app.SettleAsync();
        app.Received.Clear();

        // the value of Name could not be written (the sink leaves such a property out): the filter cannot be read, nothing goes out
        using (Core.Security.CurrentUserScope.Begin(new Core.Security.ImpersonatedUser(_setup.AdminUserId, _setup.TenantId)))
        {
            await using var scope = app.App.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<WebhooksTestDbContext>();
            db.Add(WebhookOutbox.Message(new WebhookEntityChanged("Gadgets", lamp.ToString(), WebhookNames.Updated)
            {
                Before = new Dictionary<string, JsonElement>(), After = new Dictionary<string, JsonElement> { ["Price"] = JsonSerializer.SerializeToElement(10m) },
            }, _setup.TenantId, scope.ServiceProvider.GetRequiredService<Core.Security.ICurrentUser>(), app.Clock));
            await db.SaveChangesAsync(Ct);
        }

        await app.SettleAsync();
        app.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task Starts_to_match_takes_no_rules_on_related_rows()
    {
        var related = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Brand.Name", Operator = QueryOperator.Equal, Value = "Acme" }] });

        var response = await Admin.PostAsJsonAsync("/api/v1/webhooks", Request(["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = related }, WebhookFilterMode.StartsToMatch), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("related rows");
    }

    [Fact]
    public async Task A_filtered_hard_delete_is_not_sent_while_row_rules_narrow_the_owners_rows()
    {
        // the row filter of the set hides "secret" rows from everyone: the last values of a deleted row cannot be checked against it
        await SubscribeAsync(Admin, ["gadgets.deleted"], new Dictionary<string, string> { ["Gadgets"] = NameIs("secret", QueryOperator.NotEqual) });
        var lamp = await AddGadgetAsync("Lamp");
        var secret = await AddGadgetAsync("secret");

        await DeleteGadgetAsync(secret);
        await DeleteGadgetAsync(lamp);
        await app.SettleAsync();

        app.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_empty_filter_value_and_a_left_out_mode_change_nothing()
    {
        (await Admin.PostAsJsonAsync("/api/v1/webhooks", new WebhookRequest(app.ReceiverUrl, ["gadgets.*"], Filters: new Dictionary<string, string> { ["Gadgets"] = null! }), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        await SubscribeAsync(Admin, ["gadgets.*"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") }, WebhookFilterMode.StartsToMatch);
        var id = (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.Single(w => w.Filters.Count > 0).Id;

        (await Admin.PutAsJsonAsync($"/api/v1/webhooks/{id}", new WebhookRequest(app.ReceiverUrl, ["gadgets.*"]), Ct)).EnsureSuccessStatusCode();

        (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.Single(w => w.Id == id).FilterMode.ShouldBe(WebhookFilterMode.StartsToMatch);
    }

    [Fact]
    public async Task Allowed_ports_the_server_cannot_read_are_refused()
    {
        var response = await Admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [WebhookSettingNames.AllowedPorts] = "8443, x" }), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_public_client_never_connects_into_private_networks_and_waits_as_long_as_the_attempt_allows()
    {
        var factory = app.App.Services.GetRequiredService<IHttpClientFactory>();
        using var strict = factory.CreateClient(WebhookDeliveryJob.HttpClientName);
        using var open = factory.CreateClient(WebhookDeliveryJob.PrivateHttpClientName);

        // the test app allows private networks; the public client still refuses the loopback receiver, so a pooled connection cannot outlive the setting
        var refused = await Should.ThrowAsync<HttpRequestException>(() => strict.PostAsync(app.ReceiverUrl, new StringContent("{}"), Ct));
        refused.InnerException.ShouldBeOfType<WebhookBlockedException>();
        (await open.PostAsync(app.ReceiverUrl, new StringContent("{}"), Ct)).IsSuccessStatusCode.ShouldBeTrue();
        (strict.Timeout, open.Timeout).ShouldBe((Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
    }

    [Fact]
    public async Task One_delivery_is_read_by_its_id_within_the_tenant()
    {
        await SubscribeAsync(Admin, ["order.shipped"]);
        var id = (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!.Single().Id;
        var test = await ReadAsync<Guid>(await Admin.PostAsync($"/api/v1/webhooks/{id}/test", null, Ct));
        await app.SettleAsync();
        var otherTenant = Guid.CreateVersion7();
        var other = await app.WithDbAsync(null, otherTenant, async db =>
        {
            var delivery = WebhookDelivery.Queue(otherTenant, Guid.CreateVersion7(), Guid.CreateVersion7(), "x.y", "{}", app.Clock.GetUtcNow());
            db.Add(delivery);
            await db.SaveChangesAsync(Ct);
            return delivery.Id;
        });

        var delivery = await Admin.GetFromJsonAsync<WebhookDeliveryDto>($"/api/v1/webhooks/deliveries/{test}", Ct);

        (delivery!.Status, delivery.ResponseStatus).ShouldBe((WebhookDeliveryStatus.Succeeded, 200));
        (await Admin.GetAsync($"/api/v1/webhooks/deliveries/{other}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await app.As(await CreateUserAsync("plain@acme.test"), _setup.TenantId).GetAsync($"/api/v1/webhooks/deliveries/{test}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_watched_set_saved_by_the_app_is_left_to_the_watch()
    {
        await SubscribeAsync(Admin, ["*"]);

        await app.WithDbAsync(null, Guid.Empty, async db =>
        {
            db.Add(new Parcel { Code = "Saved here", UpdatedUtc = DateTimeOffset.UtcNow });
            return await db.SaveChangesAsync(Ct);
        });

        (await OutboxPayloadsAsync()).ShouldNotContain(p => p.Contains("Parcels"));
    }

    [Fact]
    public async Task Relative_dates_of_a_filter_are_read_as_of_the_change()
    {
        // the app's clock runs days ahead of the wall clock: "today" is the day of the change, not of the machine
        app.Clock.Advance(TimeSpan.FromDays(3));
        var today = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Due", Operator = QueryOperator.Today }] });
        await SubscribeAsync(Admin, ["gadgets.created"], new Dictionary<string, string> { ["Gadgets"] = today });

        await app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            db.Add(new Gadget { Name = "Due today", Price = 1, TenantId = _setup.TenantId, Due = app.Clock.GetUtcNow() });
            return await db.SaveChangesAsync(Ct);
        });
        await app.SettleAsync();

        app.Received.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Switching_filters_off_keeps_the_stored_ones_applying()
    {
        await SubscribeAsync(Admin, ["gadgets.created"], new Dictionary<string, string> { ["Gadgets"] = NameIs("Lamp") });
        try
        {
            await SetAsync(WebhookSettingNames.Filters, "false");

            await AddGadgetAsync("Desk");
            await AddGadgetAsync("Lamp");
            await app.SettleAsync();

            JsonDocument.Parse(app.Received.ShouldHaveSingleItem().Body).RootElement.GetProperty("data").GetProperty("name").GetString().ShouldBe("Lamp");
        }
        finally
        {
            await SetAsync(WebhookSettingNames.Filters, null);
        }
    }

    private Task<List<string>> OutboxPayloadsAsync() =>
        app.WithDbAsync(null, _setup.TenantId, db => db.Set<OutboxMessage>().Where(m => m.Type.Contains(nameof(WebhookEntityChanged))).OrderBy(m => m.OccurredAt).ThenBy(m => m.Id)
            .Select(m => m.Payload).ToListAsync(Ct));

    [Fact]
    public void Ports_read_and_write_ranges()
    {
        WebhookPorts.Parse("8443, 50000-50002,80").ShouldBe([80, 8443, 50000, 50001, 50002]);
        WebhookPorts.Format([50002, 80, 50000, 50001, 8443]).ShouldBe("80, 8443, 50000-50002");
        WebhookPorts.Problem("8443, 50000-50002").ShouldBeNull();
        WebhookPorts.Problem("8443, x, 70000").ShouldNotBeNull();
        WebhookPorts.Parse(WebhookPorts.Format(Enumerable.Range(50000, 10001))).Length.ShouldBe(10001);
    }

    private async Task SetAsync(string name, string? value) =>
        (await Admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [name] = value }), Ct)).EnsureSuccessStatusCode();

    private List<string> Types() => [.. app.Received.Select(r => JsonDocument.Parse(r.Body).RootElement.GetProperty("type").GetString()!)];

    private WebhookRequest Request(IReadOnlyList<string> events, IReadOnlyDictionary<string, string>? filters = null, WebhookFilterMode mode = WebhookFilterMode.NewStateMatches) =>
        new(app.ReceiverUrl, events, "test", Filters: filters, FilterMode: mode);

    private async Task SubscribeAsync(HttpClient client, IReadOnlyList<string> events, IReadOnlyDictionary<string, string>? filters = null, WebhookFilterMode mode = WebhookFilterMode.NewStateMatches)
    {
        var response = await client.PostAsJsonAsync("/api/v1/webhooks", Request(events, filters, mode), Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
    }

    private Task<Guid> AddGadgetAsync(string name) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            var gadget = new Gadget { Name = name, Price = 10, Cost = 3, TenantId = _setup.TenantId };
            db.Add(gadget);
            await db.SaveChangesAsync(Ct);
            return gadget.Id;
        });

    private Task<int> ChangeGadgetAsync(Guid id, Action<Gadget> change) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            change(await db.Set<Gadget>().SingleAsync(g => g.Id == id, Ct));
            return await db.SaveChangesAsync(Ct);
        });

    private Task<int> DeleteGadgetAsync(Guid id) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            db.Remove(await db.Set<Gadget>().SingleAsync(g => g.Id == id, Ct));
            return await db.SaveChangesAsync(Ct);
        });

    // written by another system: no webhook of the app's saves, only the watch finds it
    private Task<Guid> AddParcelAsync(string code, DateTimeOffset at) =>
        app.WithDbAsync(null, Guid.Empty, async db =>
        {
            var parcel = new Parcel { Code = code, UpdatedUtc = at };
            await db.Database.ExecuteSqlAsync($"""insert into "Parcels" ("Id", "Code", "UpdatedUtc") values ({parcel.Id}, {code}, {at})""", Ct);
            return parcel.Id;
        });

    private async Task PublishAsync(string type, object data)
    {
        using var actor = Core.Security.CurrentUserScope.Begin(new Core.Security.ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IWebhookPublisher>().PublishAsync(type, data, Ct);
        await scope.ServiceProvider.GetRequiredService<WebhooksTestDbContext>().SaveChangesAsync(Ct);
    }

    private async Task<Guid> CreateUserAsync(string email, params string[] permissions)
    {
        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));
        if (permissions.Length > 0)
        {
            var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Role {email}", null), Ct));
            (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
            (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        }

        return user.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }
}
