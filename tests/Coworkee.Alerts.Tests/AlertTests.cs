using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Query;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Alerts.Tests;

/// <summary>Rule alerts end to end: the conditions, one alert per occurrence, recipients who read the rows, permissions, tenants and the change signals.</summary>
public sealed class AlertTests(AlertsApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private DateTimeOffset Now => app.Clock.GetUtcNow();

    private static string NameIs(string name) =>
        QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Name", Operator = QueryOperator.Equal, Value = name }] });

    [Fact]
    public async Task An_overdue_row_alerts_once_and_again_only_after_it_cleared()
    {
        var late = await AddParcelAsync("Late", eta: Now.AddDays(-2));
        await AddParcelAsync("Arrived", eta: Now.AddDays(-2), ata: Now.AddDays(-1));
        await AddParcelAsync("On time", eta: Now.AddHours(-6));
        await CreateRuleAsync(Overdue() with { RecipientUserIds = [_setup.AdminUserId] });

        await app.RunJobAsync();
        await app.RunJobAsync();
        (await OpenAsync()).Select(o => o.Label).ShouldBe(["Late"]);
        (await NotificationsAsync(_setup.AdminUserId)).ShouldHaveSingleItem().Arguments.ShouldBe(["Arrival overdue", "Late", "Eta", Now.AddDays(-2).ToString("yyyy-MM-dd HH:mm 'UTC'")]);

        // arrived: the alert ends; due again later: a new alert, once more one notification
        await ChangeParcelAsync(late, p => p.Ata = Now);
        await RunAfterIntervalAsync();
        (await OpenAsync()).ShouldBeEmpty();
        (await HistoryAsync()).ShouldHaveSingleItem().ClearedAt.ShouldNotBeNull();

        await ChangeParcelAsync(late, p => p.Ata = null);
        await RunAfterIntervalAsync();
        (await OpenAsync()).ShouldHaveSingleItem().EntityId.ShouldBe(late);
        (await NotificationsAsync(_setup.AdminUserId)).Count.ShouldBe(2);
    }

    public static TheoryData<string, AlertCondition, string?, string?, int?, string[]> Conditions => new()
    {
        // condition, date field, empty field, period in hours, expected rows
        { "plain filter", AlertCondition.None, null, null, null, ["Due"] },
        { "overdue", AlertCondition.Overdue, "Eta", null, 0, ["Due", "Old"] },
        { "overdue with grace", AlertCondition.Overdue, "Eta", null, 30, ["Old"] },
        { "overdue while empty", AlertCondition.Overdue, "Eta", "Ata", 0, ["Due"] },
        { "stale DateTime", AlertCondition.Stale, "UpdatedAt", null, 24 * 5, ["Old"] },
        { "overdue DateOnly", AlertCondition.Overdue, "DueOn", null, 0, ["Old"] },
    };

    [Theory]
    [MemberData(nameof(Conditions))]
    public async Task Conditions_find_the_rows_they_describe(string name, AlertCondition condition, string? dateField, string? emptyField, int? hours, string[] expected)
    {
        await AddParcelAsync("Due", eta: Now.AddHours(-1), updated: Now.AddDays(-1), dueOn: DateOnly.FromDateTime(Now.UtcDateTime));
        await AddParcelAsync("Old", eta: Now.AddDays(-3), ata: Now.AddDays(-1), updated: Now.AddDays(-10), dueOn: DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-2));
        await AddParcelAsync("Future", eta: Now.AddDays(3), updated: Now, dueOn: DateOnly.FromDateTime(Now.UtcDateTime).AddDays(2));
        var rule = new AlertRuleRequest(name, "Parcels", condition == AlertCondition.None ? NameIs("Due") : null, condition, dateField, emptyField,
            hours is { } h ? TimeSpan.FromHours(h) : null);

        var preview = await ReadAsync<AlertPreviewDto>(await Admin.PostAsJsonAsync("/api/v1/alerts/preview", rule, Ct));
        preview.Problem.ShouldBeNull();
        preview.Rows.Select(r => r.Label).Order().ShouldBe(expected);
        preview.Count.ShouldBe(expected.Length);

        await CreateRuleAsync(rule);
        await app.RunJobAsync();
        (await OpenAsync()).Select(o => o.Label).Order().ShouldBe(expected);
    }

    [Fact]
    public async Task A_rule_over_the_cap_is_truncated_and_keeps_open_rows_beyond_it()
    {
        for (var i = 0; i < 5; i++)
        {
            await AddParcelAsync($"Late {i}", eta: Now.AddDays(-1));
        }

        var id = await CreateRuleAsync(Overdue() with { EmptyField = null });
        await app.RunJobAsync();
        var rule = (await RulesAsync()).Single(r => r.Id == id);
        (rule.LastMatched, rule.Truncated).ShouldBe((3, true));
        (await OpenAsync()).Count.ShouldBe(3);

        // the next checks see the same first three: the open ones beyond the cap are asked by id and stay open
        await RunAfterIntervalAsync();
        (await OpenAsync()).Count.ShouldBe(3);
        (await HistoryAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Recipients_hear_only_of_rows_and_fields_they_read()
    {
        var reader = await CreateUserAsync("reader@acme.test", ParcelPermissions.View);
        var insider = await CreateUserAsync("insider@acme.test", ParcelPermissions.View, ParcelPermissions.Restricted);
        var blind = await CreateUserAsync("blind@acme.test");
        await AddParcelAsync("Open", eta: Now.AddDays(-1));
        await AddParcelAsync("Restricted", eta: Now.AddDays(-1), restricted: true);
        var rule = await CreateRuleAsync(Overdue() with { EmptyField = null, RecipientUserIds = [reader, insider, blind] });

        // a recipient who is gone since the save (a save refuses unknown users) is skipped
        await app.WithDbAsync(null, _setup.TenantId, async db =>
        {
            var saved = await db.Set<AlertRule>().SingleAsync(r => r.Id == rule, Ct);
            saved.RecipientUserIds = [.. saved.RecipientUserIds, Guid.CreateVersion7()];
            return await db.SaveChangesAsync(Ct);
        });

        await app.RunJobAsync();
        (await OpenAsync()).Count.ShouldBe(2);
        (await NotificationsAsync(reader)).Select(n => n.Arguments![1]).ShouldBe(["Open"]);
        (await NotificationsAsync(insider)).Select(n => n.Arguments![1]).Order().ShouldBe(["Open", "Restricted"]);
        (await NotificationsAsync(blind)).ShouldBeEmpty();

        // the open list of a reader leaves the restricted row out too
        var readerClient = app.As(await CreateUserAsync("viewer@acme.test", ParcelPermissions.View, AlertPermissions.View), _setup.TenantId);
        (await readerClient.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences", Ct))!.Select(o => o.Label).ShouldBe(["Open"]);

        // a rule that names a protected field reaches only those who read it
        var costly = await CreateUserAsync("costs@acme.test", ParcelPermissions.View, ParcelPermissions.Costs);
        var byCost = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Cost", Operator = QueryOperator.GreaterThan, Value = "5" }] });
        await AddParcelAsync("Pricey", cost: 10);
        await CreateRuleAsync(new AlertRuleRequest("Pricey", "Parcels", byCost, RecipientUserIds: [reader, costly]));
        await app.RunJobAsync();
        (await NotificationsAsync(reader)).Select(n => n.Arguments![1]).ShouldBe(["Open"]);
        (await NotificationsAsync(costly)).Select(n => n.Arguments![1]).ShouldBe(["Pricey"]);
    }

    [Fact]
    public async Task Roles_and_groups_reach_their_members_and_many_rows_make_one_summary()
    {
        var byRole = await CreateUserAsync("member@acme.test", ParcelPermissions.View);
        var byGroup = await CreateUserAsync("grouped@acme.test", ParcelPermissions.View);
        var group = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Dispatch", null), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest([byGroup]), Ct)).EnsureSuccessStatusCode();
        await AddParcelAsync("Late 0", eta: Now.AddDays(-1));
        await AddParcelAsync("Late 1", eta: Now.AddDays(-1));

        // two rows, the limit is two: one notification per row (CreateUserAsync names the role after the address)
        await CreateRuleAsync(Overdue() with { EmptyField = null, RecipientRoles = ["Role member@acme.test"], RecipientGroupIds = [group] });
        await app.RunJobAsync();
        (await NotificationsAsync(byRole)).Count.ShouldBe(2);
        (await NotificationsAsync(byGroup)).Count.ShouldBe(2);

        // three rows: one summary
        await AddParcelAsync("Late 2", eta: Now.AddDays(-1));
        await CreateRuleAsync(new AlertRuleRequest("Second", "Parcels", RecipientRoles: ["Role member@acme.test"]));
        await app.RunJobAsync();
        var summary = (await NotificationsAsync(byRole)).Where(n => n.Body == "{1} rows alert.").ShouldHaveSingleItem();
        summary.Arguments.ShouldBe(["Second", "3"]);
    }

    [Fact]
    public async Task A_save_refuses_recipients_that_do_not_exist()
    {
        var member = await CreateUserAsync("member@acme.test", ParcelPermissions.View);
        var group = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Dispatch", null), Ct));
        var inactive = await CreateUserAsync("gone@acme.test", ParcelPermissions.View);
        await app.WithDbAsync(null, _setup.TenantId, async db =>
        {
            (await db.Set<Coworkee.Identity.Domain.User>().IgnoreQueryFilters().SingleAsync(u => u.Id == inactive, Ct)).IsActive = false;
            return await db.SaveChangesAsync(Ct);
        });
        var otherTenantsGroup = Guid.CreateVersion7();

        async Task<string> RefusedAsync(AlertRuleRequest rule)
        {
            var response = await Admin.PostAsJsonAsync("/api/v1/alerts/rules", rule, Ct);
            var body = await response.Content.ReadAsStringAsync(Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
            return body;
        }

        // the role is called "Role member@acme.test": another name, also a near one, would save and notify nobody
        (await RefusedAsync(Overdue() with { RecipientRoles = ["Administrator", "Role member@acme.test"] })).ShouldContain("Unknown roles: Administrator.");
        (await RefusedAsync(Overdue() with { RecipientUserIds = [member, inactive] })).ShouldContain($"Unknown or inactive users: {inactive}.");
        (await RefusedAsync(Overdue() with { RecipientGroupIds = [group, otherTenantsGroup] })).ShouldContain($"Unknown groups: {otherTenantsGroup}.");

        // an update is checked the same way; the system role admin and the recipients that exist save
        var id = await CreateRuleAsync(Overdue() with { RecipientRoles = ["admin", "Role member@acme.test"], RecipientUserIds = [member], RecipientGroupIds = [group] });
        (await Admin.PutAsJsonAsync($"/api/v1/alerts/rules/{id}", Overdue() with { RecipientRoles = ["Dispatchers"] }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RulesAsync()).Single(r => r.Id == id).Rule.RecipientRoles.ShouldBe(["admin", "Role member@acme.test"]);

        // the preview tells nobody and does not check them
        (await Admin.PostAsJsonAsync("/api/v1/alerts/preview", Overdue() with { RecipientRoles = ["Administrator"] }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rules_and_alerts_need_their_permissions()
    {
        var nobody = app.As(await CreateUserAsync("nobody@acme.test", ParcelPermissions.View), _setup.TenantId);
        var viewer = app.As(await CreateUserAsync("view@acme.test", ParcelPermissions.View, AlertPermissions.View), _setup.TenantId);
        var id = await CreateRuleAsync(Overdue());

        (await nobody.GetAsync("/api/v1/alerts/rules", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await nobody.GetAsync("/api/v1/alerts/occurrences", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await nobody.PostAsJsonAsync("/api/v1/alerts/occurrences/acknowledge", new AcknowledgeAlertsRequest([Guid.CreateVersion7()]), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.GetAsync("/api/v1/alerts/rules", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.PostAsJsonAsync("/api/v1/alerts/rules", Overdue(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.PutAsJsonAsync($"/api/v1/alerts/rules/{id}", Overdue(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.DeleteAsync($"/api/v1/alerts/rules/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.PostAsync($"/api/v1/alerts/rules/{id}/run", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.PostAsJsonAsync("/api/v1/alerts/preview", Overdue(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.GetAsync("/api/v1/alerts/fields/Parcels", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.GetAsync("/api/v1/alerts/sets", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_rule_names_only_what_its_author_reads()
    {
        var manager = app.As(await CreateUserAsync("manager@acme.test", ParcelPermissions.View, AlertPermissions.Manage), _setup.TenantId);
        var byCost = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Cost", Operator = QueryOperator.GreaterThan, Value = "5" }] });

        (await manager.PostAsJsonAsync("/api/v1/alerts/rules", new AlertRuleRequest("Costs", "Parcels", byCost), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await manager.PostAsJsonAsync("/api/v1/alerts/rules", new AlertRuleRequest("Label", "Parcels", LabelField: "Cost"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await manager.PostAsJsonAsync("/api/v1/alerts/rules", new AlertRuleRequest("Hidden", "Parcels", LabelField: "Notes"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await manager.GetFromJsonAsync<DataFilterFieldDto[]>("/api/v1/alerts/fields/Parcels", Ct))!.Select(f => f.Name).ShouldNotContain("Cost");
        (await Admin.GetFromJsonAsync<DataFilterFieldDto[]>("/api/v1/alerts/fields/Parcels", Ct))!.Select(f => f.Name).ShouldContain("Cost");
        (await manager.GetFromJsonAsync<string[]>("/api/v1/alerts/sets", Ct))!.ShouldBe(["Crates", "Parcels"]);

        // wrong kinds, unknown sets and links out of the app are refused
        (await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { DateField = "Name" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { EmptyField = "Weight" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { EntitySet = "Users" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { Link = "https://evil.test/{id}" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { Condition = AlertCondition.Stale, Period = null }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Changed() with { Amount = 5 }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rules_and_alerts_of_another_tenant_stay_apart()
    {
        var other = Guid.CreateVersion7();
        await app.WithDbAsync(null, other, async db =>
        {
            var rule = new AlertRule { TenantId = other, Name = "Theirs", EntitySet = "Parcels", OwnerId = Guid.CreateVersion7() };
            db.Add(rule);
            db.Add(new Parcel { TenantId = other, Name = "Their parcel", Eta = Now.AddDays(-1) });
            await db.SaveChangesAsync(Ct);
            db.Add(AlertOccurrence.Raise(rule, new AlertMatch(Guid.CreateVersion7(), "Their parcel", null), ["Name"], Now));
            return await db.SaveChangesAsync(Ct);
        });
        await AddParcelAsync("Ours", eta: Now.AddDays(-1));
        await CreateRuleAsync(Overdue() with { EmptyField = null });

        await app.RunJobAsync();
        (await RulesAsync()).Select(r => r.Rule.Name).ShouldBe(["Arrival overdue"]);
        (await OpenAsync()).Select(o => o.Label).ShouldBe(["Ours"]);
    }

    [Fact]
    public async Task A_change_of_the_app_signals_changed_rules_and_acknowledging_rearms_them()
    {
        var parcel = await AddParcelAsync("Moving", eta: Now.AddDays(5));
        await CreateRuleAsync(Changed() with { RecipientUserIds = [_setup.AdminUserId] });

        await ChangeParcelAsync(parcel, p => p.Eta = Now.AddDays(6));
        await app.SettleAsync();
        (await OpenAsync()).ShouldBeEmpty();

        await ChangeParcelAsync(parcel, p => p.Eta = Now.AddDays(9));
        await app.SettleAsync();
        var open = (await OpenAsync()).ShouldHaveSingleItem();
        (open.Previous, open.Value).ShouldBe((Now.AddDays(6).ToString("yyyy-MM-dd HH:mm 'UTC'"), Now.AddDays(9).ToString("yyyy-MM-dd HH:mm 'UTC'")));
        (await NotificationsAsync(_setup.AdminUserId)).ShouldHaveSingleItem().Body.ShouldBe("{1}: {2} changed from {3} to {4}.");

        // while open another move updates the alert and tells nobody again
        await ChangeParcelAsync(parcel, p => p.Eta = Now.AddDays(1));
        await app.SettleAsync();
        (await OpenAsync()).ShouldHaveSingleItem().Value.ShouldBe(Now.AddDays(1).ToString("yyyy-MM-dd HH:mm 'UTC'"));
        (await NotificationsAsync(_setup.AdminUserId)).Count.ShouldBe(1);

        (await ReadAsync<int>(await Admin.PostAsJsonAsync("/api/v1/alerts/occurrences/acknowledge", new AcknowledgeAlertsRequest([open.Id]), Ct))).ShouldBe(1);
        var history = (await HistoryAsync()).ShouldHaveSingleItem();
        history.AcknowledgedBy.ShouldBe(_setup.AdminUserId);

        await ChangeParcelAsync(parcel, p => p.Eta = Now.AddDays(10));
        await app.SettleAsync();
        (await OpenAsync()).ShouldHaveSingleItem();
        (await OutboxTypesAsync()).ShouldContain(nameof(AlertRaised));
        (await OutboxTypesAsync()).ShouldContain(nameof(AlertCleared));
    }

    [Fact]
    public async Task Numbers_of_a_change_and_the_threshold_read_without_the_zeros_of_the_column_scale()
    {
        // Weight is a decimal(18,2) column: the old value comes back from the database as 119.00, the new one as it was set; the amount is stored as (18,4)
        var parcel = await AddParcelAsync("Heavy");
        await ChangeParcelAsync(parcel, p => p.Weight = 119);
        var id = await CreateRuleAsync(Changed() with { DateField = "Weight", Period = null, Amount = 25, RecipientUserIds = [_setup.AdminUserId] });
        (await RulesAsync()).Single(r => r.Id == id).Rule.Amount.ShouldBe(25m);
        (await Admin.GetStringAsync("/api/v1/alerts/rules", Ct)).ShouldContain("\"amount\":25,");

        await ChangeParcelAsync(parcel, p => p.Weight = 159);
        await app.SettleAsync();
        var open = (await OpenAsync()).ShouldHaveSingleItem();
        (open.Previous, open.Value).ShouldBe(("119", "159"));
        (await NotificationsAsync(_setup.AdminUserId)).ShouldHaveSingleItem().Arguments.ShouldBe(["Eta moved", "Heavy", "Weight", "119", "159"]);
    }

    [Fact]
    public async Task Apps_signal_changes_of_other_systems_without_a_tenant()
    {
        var parcel = await AddParcelAsync("External", eta: Now);
        await CreateRuleAsync(Changed() with { Filter = NameIs("External") });
        await CreateRuleAsync(Changed() with { Name = "Others", Filter = NameIs("Someone else") });

        await app.WithServicesAsync(null, null, services =>
            services.GetRequiredService<IAlertSignals>().ChangedAsync("Parcel", parcel, "eta", Now.ToString("O"), Now.AddDays(3).ToString("O"), Ct));
        (await OpenAsync()).ShouldHaveSingleItem().RuleName.ShouldBe("Eta moved");

        // a number by more than the amount, the property's spelling does not matter
        await CreateRuleAsync(new AlertRuleRequest("Heavier", "Parcels", Condition: AlertCondition.Changed, DateField: "Weight", Amount: 5));
        await app.WithServicesAsync(null, null, async services =>
        {
            var signals = services.GetRequiredService<IAlertSignals>();
            await signals.ChangedAsync("Parcels", parcel, "Weight", 10m, 12m, Ct);
            await signals.ChangedAsync("Parcels", parcel, "WEIGHT", 10, 20, Ct);
        });
        (await OpenAsync()).Select(o => (o.RuleName, o.Value)).Order().ShouldBe([("Eta moved", Now.AddDays(3).ToString("yyyy-MM-dd HH:mm 'UTC'")), ("Heavier", "20")]);
    }

    [Fact]
    public async Task Acknowledging_keeps_an_overdue_alert_open_until_it_clears()
    {
        var reader = app.As(await CreateUserAsync("ack@acme.test", ParcelPermissions.View, AlertPermissions.View), _setup.TenantId);
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var restricted = await AddParcelAsync("Restricted", eta: Now.AddDays(-1), restricted: true);
        await CreateRuleAsync(Overdue() with { EmptyField = null });
        await app.RunJobAsync();
        var open = await OpenAsync();

        // the reader may not see the restricted row: it stays unacknowledged
        (await ReadAsync<int>(await reader.PostAsJsonAsync("/api/v1/alerts/occurrences/acknowledge", new AcknowledgeAlertsRequest([.. open.Select(o => o.Id)]), Ct))).ShouldBe(1);
        var after = await OpenAsync();
        after.Count.ShouldBe(2);
        after.Single(o => o.EntityId == restricted).AcknowledgedAt.ShouldBeNull();
        after.Single(o => o.EntityId != restricted).AcknowledgedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_rule_that_cannot_be_read_any_more_keeps_its_alerts_and_says_why()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var manager = await CreateUserAsync("owner@acme.test", ParcelPermissions.View, AlertPermissions.Manage);
        var id = await ReadAsync<Guid>(await app.As(manager, _setup.TenantId).PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { EmptyField = null }, Ct));
        await app.RunJobAsync();
        (await OpenAsync()).Count.ShouldBe(1);

        // the owner loses the parcels: the rule reports it and clears nothing
        var roles = await Admin.GetFromJsonAsync<RoleDto[]>("/api/v1/identity/roles", Ct);
        var role = roles!.Single(r => r.Name == "Role owner@acme.test");
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role.Id}", new NameListRequest([AlertPermissions.Manage]), Ct)).EnsureSuccessStatusCode();
        await RunAfterIntervalAsync();
        (await RulesAsync()).Single(r => r.Id == id).LastError.ShouldBe("The owner of the rule may not read Parcels.");
        (await OpenAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Deleting_a_rule_takes_its_alerts_and_erasing_its_owner_switches_it_off()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var id = await CreateRuleAsync(Overdue() with { EmptyField = null, RecipientUserIds = [_setup.AdminUserId] });
        var kept = await CreateRuleAsync(Overdue() with { Name = "Kept", EmptyField = null });
        await app.RunJobAsync();
        (await OpenAsync()).Count.ShouldBe(2);

        (await Admin.DeleteAsync($"/api/v1/alerts/rules/{id}", Ct)).EnsureSuccessStatusCode();
        (await OpenAsync()).ShouldHaveSingleItem().RuleId.ShouldBe(kept);

        await app.WithServicesAsync(null, _setup.TenantId, async services =>
        {
            var personal = services.GetServices<Application.Privacy.IPersonalDataContributor>().OfType<AlertPersonalData>().Single();
            await personal.EraseAsync(new Application.Privacy.PersonalDataSubject(_setup.AdminUserId, _setup.TenantId, "admin@acme.test"), Ct);
            await services.GetRequiredService<AlertsTestDbContext>().SaveChangesAsync(Ct);
        });
        var rule = (await app.WithDbAsync(null, _setup.TenantId, db => db.Set<AlertRule>().AsNoTracking().SingleAsync(Ct)));
        (rule.IsActive, rule.OwnerId).ShouldBe((false, Application.Privacy.PersonalDataSubject.ErasedUserId));
    }

    private static AlertRuleRequest Overdue() =>
        new("Arrival overdue", "Parcels", Condition: AlertCondition.Overdue, DateField: "Eta", EmptyField: "Ata", Period: TimeSpan.FromHours(12));

    private static AlertRuleRequest Changed() =>
        new("Eta moved", "Parcels", Condition: AlertCondition.Changed, DateField: "Eta", Period: TimeSpan.FromDays(2));

    private async Task RunAfterIntervalAsync()
    {
        app.Clock.Advance(TimeSpan.FromMinutes(16));
        await app.RunJobAsync();
    }

    private async Task<Guid> CreateRuleAsync(AlertRuleRequest rule) => await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/alerts/rules", rule, Ct));

    private async Task<AlertRuleDto[]> RulesAsync() => (await Admin.GetFromJsonAsync<AlertRuleDto[]>("/api/v1/alerts/rules", Ct))!;

    private async Task<List<AlertOccurrenceDto>> OpenAsync() => [.. (await Admin.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences", Ct))!];

    private async Task<List<AlertOccurrenceDto>> HistoryAsync() => [.. (await Admin.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences?open=false", Ct))!];

    private Task<List<Notification>> NotificationsAsync(Guid userId) =>
        app.WithDbAsync(null, _setup.TenantId, db => db.Set<Notification>().IgnoreQueryFilters().AsNoTracking().Where(n => n.UserId == userId).OrderBy(n => n.CreatedAt).ToListAsync(Ct));

    private Task<List<string>> OutboxTypesAsync() =>
        app.WithDbAsync(null, _setup.TenantId, async db => (await db.Set<OutboxMessage>().AsNoTracking().Select(m => m.Type).ToListAsync(Ct)).Select(t => t.Split(',')[0].Split('.')[^1]).ToList());

    private Task<Guid> AddParcelAsync(
        string name, DateTimeOffset? eta = null, DateTimeOffset? ata = null, DateTimeOffset? updated = null, DateOnly? dueOn = null, bool restricted = false, decimal cost = 0) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            var parcel = new Parcel
            {
                TenantId = _setup.TenantId, Name = name, Eta = eta, Ata = ata, UpdatedAt = (updated ?? Now).UtcDateTime, DueOn = dueOn, Restricted = restricted, Cost = cost,
            };
            db.Add(parcel);
            await db.SaveChangesAsync(Ct);
            return parcel.Id;
        });

    private Task ChangeParcelAsync(Guid id, Action<Parcel> change) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            change(await db.Set<Parcel>().SingleAsync(p => p.Id == id, Ct));
            return await db.SaveChangesAsync(Ct);
        });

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
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }
}
