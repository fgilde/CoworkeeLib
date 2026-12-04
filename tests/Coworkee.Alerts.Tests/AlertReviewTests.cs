using System.Net;
using System.Net.Http.Json;
using Coworkee.Application;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Query;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Notifications;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Coworkee.Alerts.Tests;

/// <summary>Failures, scope and limits found in the review: failing rules, per-viewer lists, stored fields, quiet changes, owners, tenants, locks and jobs.</summary>
public sealed class AlertReviewTests(AlertsApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private DateTimeOffset Now => app.Clock.GetUtcNow();

    private static string CostAbove(int value) =>
        QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Cost", Operator = QueryOperator.GreaterThan, Value = value.ToString(System.Globalization.CultureInfo.InvariantCulture) }] });

    private static AlertRuleRequest Overdue(string name = "Late", string set = "Parcels") =>
        new(name, set, Condition: AlertCondition.Overdue, DateField: "Eta", Period: TimeSpan.FromHours(1));

    [Fact]
    public async Task A_failing_rule_records_why_waits_longer_and_leaves_the_other_rules_of_its_tenant()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var broken = await CreateRuleAsync(Overdue("Crates", "Crates"));
        var working = await CreateRuleAsync(Overdue());
        // the broken one is due first, so it runs first
        await app.WithDbAsync(null, _setup.TenantId, async db =>
        {
            (await db.Set<AlertRuleState>().SingleAsync(s => s.Id == broken, Ct)).NextRunAt = Now.AddMinutes(-5);
            return await db.SaveChangesAsync(Ct);
        });

        await app.RunJobAsync();

        (await OpenAsync()).ShouldHaveSingleItem().RuleId.ShouldBe(working);
        var state = await StateAsync(broken);
        state.LastError.ShouldNotBeNull().ShouldStartWith("The check failed: The crates are out of order.");
        state.NextRunAt.ShouldBe(Now.AddMinutes(30));
        (await RulesAsync()).Single(r => r.Id == broken).LastError.ShouldStartWith("The check failed");

        // the next failure waits twice as long
        app.Clock.Advance(TimeSpan.FromMinutes(31));
        await app.RunJobAsync();
        (await StateAsync(broken)).NextRunAt.ShouldBe(Now.AddMinutes(60));
    }

    [Fact]
    public async Task Viewers_see_only_rules_they_read_with_their_own_open_counts_and_without_the_owners_findings()
    {
        await AddParcelAsync("Open", eta: Now.AddDays(-1), cost: 10);
        await AddParcelAsync("Restricted", eta: Now.AddDays(-1), restricted: true, cost: 10);
        await CreateRuleAsync(Overdue());
        await CreateRuleAsync(new AlertRuleRequest("Costly", "Parcels", CostAbove(5)));
        await app.RunJobAsync();
        var viewer = app.As(await CreateUserAsync("viewer@acme.test", ParcelPermissions.View, AlertPermissions.View), _setup.TenantId);

        var rules = (await viewer.GetFromJsonAsync<AlertRuleDto[]>("/api/v1/alerts/rules", Ct))!;

        var late = rules.ShouldHaveSingleItem();
        late.Rule.Name.ShouldBe("Late");
        (late.Open, late.LastMatched, late.LastError).ShouldBe((1, null, null));
        (await RulesAsync()).Single(r => r.Rule.Name == "Late").ShouldSatisfyAllConditions(r => r.Open.ShouldBe(2), r => r.LastMatched.ShouldBe(2));
    }

    [Fact]
    public async Task An_alert_stays_hidden_by_the_fields_it_was_raised_with_after_the_rule_changed()
    {
        await AddParcelAsync("Pricey", cost: 10);
        var id = await CreateRuleAsync(new AlertRuleRequest("Costly", "Parcels", CostAbove(5)));
        await app.RunJobAsync();
        var reader = app.As(await CreateUserAsync("reader@acme.test", ParcelPermissions.View, AlertPermissions.View), _setup.TenantId);
        (await reader.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences", Ct))!.ShouldBeEmpty();

        // the rule no longer names the cost: the alert raised with it still does
        (await Admin.PutAsJsonAsync($"/api/v1/alerts/rules/{id}", new AlertRuleRequest("Costly", "Parcels"), Ct)).EnsureSuccessStatusCode();

        (await reader.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences", Ct))!.ShouldBeEmpty();
        (await OpenAsync()).ShouldHaveSingleItem().Label.ShouldBe("Pricey");
    }

    [Fact]
    public async Task A_signal_a_rule_cannot_check_fails_so_its_caller_tries_again()
    {
        var crate = await app.WithDbAsync(null, _setup.TenantId, async db =>
        {
            var row = new Crate { TenantId = _setup.TenantId, Name = "C1", Eta = Now };
            db.Add(row);
            await db.SaveChangesAsync(Ct);
            return row.Id;
        });
        await CreateRuleAsync(new AlertRuleRequest("Crate moved", "Crates", Condition: AlertCondition.Changed, DateField: "Eta", Period: TimeSpan.FromDays(1)));

        await app.WithServicesAsync(null, null, async services =>
            await Should.ThrowAsync<AggregateException>(() => services.GetRequiredService<IAlertSignals>().ChangedAsync("Crates", crate, "Eta", Now, Now.AddDays(3), Ct)));
    }

    [Fact]
    public async Task Changes_of_the_app_are_checked_in_a_background_job_not_in_the_outbox_batch()
    {
        var parcel = await AddParcelAsync("Moving", eta: Now);
        await CreateRuleAsync(new AlertRuleRequest("Moved", "Parcels", Condition: AlertCondition.Changed, DateField: "Eta", Period: TimeSpan.FromDays(1)));

        await ChangeParcelAsync(parcel, p => p.Eta = Now.AddDays(3));
        await app.ProcessOutboxAsync();

        (await OpenAsync()).ShouldBeEmpty();
        app.Jobs.Count.ShouldBe(1);
        await app.SettleAsync();
        (await OpenAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_quiet_changed_alert_ends_by_itself_and_recipients_get_links_they_can_open()
    {
        var parcel = await AddParcelAsync("Moving", eta: Now);
        var watcher = await CreateUserAsync("watcher@acme.test", ParcelPermissions.View, AlertPermissions.View);
        var outsider = await CreateUserAsync("outsider@acme.test", ParcelPermissions.View);
        await CreateRuleAsync(new AlertRuleRequest("Moved", "Parcels", Condition: AlertCondition.Changed, DateField: "Eta", Period: TimeSpan.FromDays(1),
            RecipientUserIds: [watcher, outsider]));
        await CreateRuleAsync(new AlertRuleRequest("Moved with link", "Parcels", Condition: AlertCondition.Changed, DateField: "Eta", Period: TimeSpan.FromDays(1),
            RecipientUserIds: [outsider], Link: "/parcels/{id}"));

        await ChangeParcelAsync(parcel, p => p.Eta = Now.AddDays(3));
        await app.SettleAsync();
        (await OpenAsync()).Count.ShouldBe(2);
        (await NotificationsAsync(watcher)).ShouldHaveSingleItem().Link.ShouldBe("/admin/alerts");
        (await NotificationsAsync(outsider)).Select(n => n.Link).Order().ShouldBe([null, $"/parcels/{parcel}"]);

        app.Clock.Advance(TimeSpan.FromHours(23));
        await app.RunJobAsync();
        (await OpenAsync()).Count.ShouldBe(2);
        app.Clock.Advance(TimeSpan.FromHours(2));
        await app.RunJobAsync();
        (await OpenAsync()).ShouldBeEmpty();
        (await HistoryAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Recipients_whose_rows_no_filter_narrows_cost_no_query_of_their_own()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var insiders = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            insiders.Add(await CreateUserAsync($"insider{i}@acme.test", ParcelPermissions.View, ParcelPermissions.Restricted));
        }

        await CreateRuleAsync(Overdue() with { RecipientUserIds = insiders });
        app.Commands.Texts.Clear();

        await app.RunJobAsync();

        app.Commands.Texts.Count(t => t.Contains("FROM \"Parcels\"", StringComparison.Ordinal)).ShouldBeLessThan(insiders.Count);
        foreach (var insider in insiders)
        {
            (await NotificationsAsync(insider)).ShouldHaveSingleItem();
        }
    }

    [Fact]
    public async Task Deleting_a_rule_leaves_its_alerts_to_the_database_cascade()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var id = await CreateRuleAsync(Overdue());
        await app.RunJobAsync();
        app.Commands.Texts.Clear();

        (await Admin.DeleteAsync($"/api/v1/alerts/rules/{id}", Ct)).EnsureSuccessStatusCode();

        app.Commands.Texts.ShouldNotContain(t => t.Contains("AlertOccurrences", StringComparison.Ordinal));
        (await app.WithDbAsync(null, _setup.TenantId, db => db.Set<AlertOccurrence>().CountAsync(Ct))).ShouldBe(0);
        (await app.WithDbAsync(null, _setup.TenantId, db => db.Set<AlertRuleState>().CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task A_check_never_overwrites_a_rule_saved_while_it_ran_and_check_now_waits_for_a_running_check()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var id = await CreateRuleAsync(Overdue());

        var stale = Should.ThrowAsync<DbUpdateConcurrencyException>(() => app.WithServicesAsync(null, _setup.TenantId, async services =>
        {
            var db = services.GetRequiredService<AlertsTestDbContext>();
            var rule = await db.Set<AlertRule>().Include(r => r.State).SingleAsync(r => r.Id == id, Ct);
            await services.GetRequiredService<AlertRaiser>().RunAsync(rule, Now, Ct);
            // saved by someone else in the meantime
            (await Admin.PutAsJsonAsync($"/api/v1/alerts/rules/{id}", Overdue("Renamed"), Ct)).EnsureSuccessStatusCode();
            await db.SaveChangesAsync(Ct);
        }));
        await stale;
        (await StateAsync(id)).LastRunAt.ShouldBeNull();
        (await OpenAsync()).ShouldBeEmpty();

        await app.WithServicesAsync(null, null, async services =>
        {
            await using var held = await services.GetRequiredService<IDistributedLock>().AcquireAsync(AlertJob.RuleLock(id), TimeSpan.FromSeconds(5), Ct);
            (await Admin.PostAsync($"/api/v1/alerts/rules/{id}/run", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        });
        (await Admin.PostAsync($"/api/v1/alerts/rules/{id}/run", null, Ct)).EnsureSuccessStatusCode();
        (await OpenAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Checks_leave_the_rule_and_its_audit_stamps_alone()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var id = await CreateRuleAsync(Overdue());

        await app.RunJobAsync();

        var rule = await app.WithDbAsync(null, _setup.TenantId, db => db.Set<AlertRule>().AsNoTracking().SingleAsync(r => r.Id == id, Ct));
        (rule.ModifiedAt, rule.ModifiedBy).ShouldBe((null, null));
        (await StateAsync(id)).LastRunAt.ShouldBe(Now);
    }

    [Fact]
    public async Task A_rule_of_an_owner_who_left_stops_and_says_why()
    {
        await AddParcelAsync("Late", eta: Now.AddDays(-1));
        var owner = await CreateUserAsync("owner@acme.test", ParcelPermissions.View, AlertPermissions.Manage);
        var id = await ReadAsync<Guid>(await app.As(owner, _setup.TenantId).PostAsJsonAsync("/api/v1/alerts/rules", Overdue(), Ct));
        await app.WithDbAsync(null, _setup.TenantId, async db =>
        {
            (await db.Set<User>().IgnoreQueryFilters().SingleAsync(u => u.Id == owner, Ct)).IsActive = false;
            return await db.SaveChangesAsync(Ct);
        });

        await app.RunJobAsync();

        (await OpenAsync()).ShouldBeEmpty();
        (await StateAsync(id)).LastError.ShouldBe("The owner of the rule is no longer an active user; saving the rule makes you its owner.");
    }

    [Fact]
    public async Task Rules_of_tenants_that_are_not_active_do_not_run()
    {
        var other = Guid.CreateVersion7();
        var id = await app.WithDbAsync(null, other, async db =>
        {
            var rule = new AlertRule { TenantId = other, Name = "Orphan", EntitySet = "Parcels", Condition = AlertCondition.None, OwnerId = Guid.CreateVersion7() };
            rule.State = new AlertRuleState { Id = rule.Id, TenantId = other, NextRunAt = Now.AddMinutes(-1) };
            db.Add(rule);
            await db.SaveChangesAsync(Ct);
            return rule.Id;
        });

        await app.RunJobAsync();

        (await app.WithDbAsync(null, other, db => db.Set<AlertRuleState>().AsNoTracking().SingleAsync(s => s.Id == id, Ct))).LastRunAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("/\t/evil.test", false)]
    [InlineData("/\n/evil.test", false)]
    [InlineData("/shipments/ {id}", false)]
    [InlineData("//evil.test", false)]
    [InlineData("https://evil.test", false)]
    [InlineData(" /shipments/{id} ", true)]
    public async Task Links_are_addresses_inside_the_app(string link, bool valid)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/alerts/rules", Overdue() with { Link = link }, Ct);
        response.IsSuccessStatusCode.ShouldBe(valid, await response.Content.ReadAsStringAsync(Ct));
        if (valid)
        {
            (await RulesAsync()).ShouldHaveSingleItem().Rule.Link.ShouldBe("/shipments/{id}");
        }
    }

    [Fact]
    public async Task A_rule_without_a_person_to_own_it_is_refused_not_thrown()
    {
        await app.WithServicesAsync(null, null, async _ =>
        {
            using var system = CurrentUserScope.BeginSystem(_setup.TenantId, AlertPermissions.Manage, ParcelPermissions.View);
            await using var scope = app.App.Services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new CreateAlertRuleCommand(Overdue()), Ct);
            result.IsSuccess.ShouldBeFalse();
            result.Error!.Code.ShouldBe("alerts.no_owner");
        });
    }

    [Fact]
    public async Task A_field_through_a_collection_needs_the_permission_of_its_rows()
    {
        var pallets = await CreateUserAsync("pallets@acme.test", ParcelPermissions.Pallets);
        var both = await CreateUserAsync("both@acme.test", ParcelPermissions.Pallets, ParcelPermissions.View);

        async Task<string?> UnreadableAs(Guid user)
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user, _setup.TenantId));
            await using var scope = app.App.Services.CreateAsyncScope();
            var set = scope.ServiceProvider.GetRequiredService<ODataEntityRegistry>().Find("Pallets")!;
            return await EntityQueryRules.UnreadableAsync(scope.ServiceProvider, set, ["Parcels.Name"], Ct);
        }

        (await UnreadableAs(pallets)).ShouldBe("Parcels.Name");
        (await UnreadableAs(both)).ShouldBeNull();
    }

    [Fact]
    public async Task An_unreadable_rule_id_is_a_bad_request_not_a_server_error()
    {
        var response = await Admin.GetAsync("/api/v1/alerts/occurrences?ruleId=not-a-guid", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("ruleId");
    }

    [Fact]
    public void The_watched_fields_never_fail_a_save()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        scopes.CreateScope().Returns(_ => throw new InvalidOperationException("no table"));
        var watches = new AlertWatches(scopes, TimeProvider.System, NullLogger<AlertWatches>.Instance);

        watches.Current.Watches.ShouldBeEmpty();
    }

    private async Task<Guid> CreateRuleAsync(AlertRuleRequest rule) => await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/alerts/rules", rule, Ct));

    private async Task<AlertRuleDto[]> RulesAsync() => (await Admin.GetFromJsonAsync<AlertRuleDto[]>("/api/v1/alerts/rules", Ct))!;

    private Task<AlertRuleState> StateAsync(Guid id) => app.WithDbAsync(null, _setup.TenantId, db => db.Set<AlertRuleState>().AsNoTracking().SingleAsync(s => s.Id == id, Ct));

    private async Task<List<AlertOccurrenceDto>> OpenAsync() => [.. (await Admin.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences", Ct))!];

    private async Task<List<AlertOccurrenceDto>> HistoryAsync() => [.. (await Admin.GetFromJsonAsync<AlertOccurrenceDto[]>("/api/v1/alerts/occurrences?open=false", Ct))!];

    private Task<List<Notification>> NotificationsAsync(Guid userId) =>
        app.WithDbAsync(null, _setup.TenantId, db => db.Set<Notification>().IgnoreQueryFilters().AsNoTracking().Where(n => n.UserId == userId).OrderBy(n => n.CreatedAt).ToListAsync(Ct));

    private Task<Guid> AddParcelAsync(string name, DateTimeOffset? eta = null, bool restricted = false, decimal cost = 0) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            var parcel = new Parcel { TenantId = _setup.TenantId, Name = name, Eta = eta, UpdatedAt = Now.UtcDateTime, Restricted = restricted, Cost = cost };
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
