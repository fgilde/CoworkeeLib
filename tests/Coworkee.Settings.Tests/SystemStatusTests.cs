using System.Net;
using System.Net.Http.Json;
using Coworkee.Application.Status;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.Tests;

public sealed class SystemStatusTests(SettingsApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_status_shows_versions_database_and_outbox()
    {
        var status = (await app.As(_setup.AdminUserId, _setup.TenantId).GetFromJsonAsync<SystemStatusDto>("/api/v1/system/status", Ct))!;

        status.Sections[0].Key.ShouldBe("versions");
        var database = status.Sections.Single(s => s.Key == "database");
        database.Entries.Select(e => e.Label).ShouldBe(["Provider", "Server version", "Pending migrations", "Outbox backlog", "Outbox messages with errors", "Dead outbox messages"]);
        database.Entries.Single(e => e.Label == "Server version").Value.ShouldNotBeNullOrWhiteSpace();
        status.Sections.Single(s => s.Key == "versions").Entries.Single(e => e.Label == ".NET").Value.ShouldStartWith(".NET");
    }

    [Fact]
    public async Task The_status_is_shown_in_the_system_organisation_only()
    {
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();

        (await app.As(otherAdmin, otherTenant).GetAsync("/api/v1/system/status", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Dead_outbox_messages_show_apart_from_the_backlog_and_administrators_retry_or_delete_them_with_an_audit_entry()
    {
        var max = Coworkee.Infrastructure.Outbox.OutboxProcessor<CoworkeeDbContext>.MaxAttempts;
        var (dead1, dead2, dead3, live) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var admin = app.As(_setup.AdminUserId, _setup.TenantId);
        // the setup leaves messages of its own
        async Task<SystemStatusSection> DatabaseAsync() => (await admin.GetFromJsonAsync<SystemStatusDto>("/api/v1/system/status", Ct))!.Sections.Single(s => s.Key == "database");
        int Count(SystemStatusSection section, string label) => int.Parse(section.Entries.Single(e => e.Label == label).Value, System.Globalization.CultureInfo.InvariantCulture);
        var before = await DatabaseAsync();
        before.Actions.ShouldBeNull();
        await app.InDbAsync(async db =>
        {
            // NextAttemptAt in the future: the processor of the test app leaves them alone
            var later = DateTimeOffset.UtcNow.AddDays(1);
            db.AddRange(
                Message(dead1, max, "dead one", later), Message(dead2, max, "dead two", later), Message(dead3, max + 1, "dead three", later),
                Message(live, 1, "retrying", later));
            return await db.SaveChangesAsync(Ct);
        });

        var database = await DatabaseAsync();
        Count(database, "Outbox backlog").ShouldBe(Count(before, "Outbox backlog") + 1);
        Count(database, "Outbox messages with errors").ShouldBe(Count(before, "Outbox messages with errors") + 1);
        database.Entries.Single(e => e.Label == "Dead outbox messages").ShouldSatisfyAllConditions(e => e.Value.ShouldBe("3"), e => e.Level.ShouldBe(SystemStatusLevel.Error));
        database.Actions.ShouldNotBeNull().Select(a => (a.Id, a.Count, a.Destructive)).ShouldBe([("outbox-retry", 3, false), ("outbox-delete", 3, true)]);
        database.Problems.ShouldNotBeNull().Single(p => p.Message == "retrying").Key.ShouldBeNull();
        database.Problems!.Single(p => p.Message == "dead one").Key.ShouldBe(dead1.ToString());

        // another organisation's administrator and a user without Settings.Manage may not
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        (await app.As(otherAdmin, otherTenant).PostAsJsonAsync("/api/v1/system/status/actions", new SystemStatusActionRequest("database", "outbox-delete"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.As(Guid.CreateVersion7(), _setup.TenantId).PostAsJsonAsync("/api/v1/system/status/actions", new SystemStatusActionRequest("database", "outbox-delete"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.PostAsJsonAsync("/api/v1/system/status/actions", new SystemStatusActionRequest("database", "outbox-retry", live.ToString()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound); // not dead
        (await admin.PostAsJsonAsync("/api/v1/system/status/actions", new SystemStatusActionRequest("nothing", "outbox-retry"), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var retried = await admin.PostAsJsonAsync("/api/v1/system/status/actions", new SystemStatusActionRequest("database", "outbox-retry", dead1.ToString()), Ct);
        (await retried.Content.ReadFromJsonAsync<int>(Ct)).ShouldBe(1);
        var deleted = await admin.PostAsJsonAsync("/api/v1/system/status/actions", new SystemStatusActionRequest("database", "outbox-delete"), Ct);
        (await deleted.Content.ReadFromJsonAsync<int>(Ct)).ShouldBe(2);

        var left = await app.InDbAsync(db => db.Set<Coworkee.Infrastructure.Outbox.OutboxMessage>().Where(m => m.Id == dead1 || m.Id == dead2 || m.Id == dead3 || m.Id == live)
            .OrderBy(m => m.Id).Select(m => new { m.Id, m.Attempts }).ToListAsync(Ct));
        left.Select(m => m.Id).ShouldBe([dead1, live], ignoreOrder: true);
        // back in the queue (the processor may have tried it once since)
        left.Single(m => m.Id == dead1).Attempts.ShouldBeLessThan(max);
        var audit = await app.InDbAsync(db => db.Set<Coworkee.Infrastructure.Auditing.AuditEntry>().Where(e => e.EntityType == "SystemStatus.database")
            .OrderBy(e => e.OccurredAt).Select(e => new { e.EntityId, e.Action, e.Reason, e.ActorId }).ToListAsync(Ct));
        audit.Select(e => (e.EntityId, e.Action, e.Reason, e.ActorId)).ShouldBe(
        [
            (dead1.ToString(), Coworkee.Infrastructure.Auditing.AuditAction.Updated, "outbox-retry: 1", (Guid?)_setup.AdminUserId),
            ("*", Coworkee.Infrastructure.Auditing.AuditAction.Deleted, "outbox-delete: 2", (Guid?)_setup.AdminUserId),
        ]);
    }

    private static Coworkee.Infrastructure.Outbox.OutboxMessage Message(Guid id, int attempts, string error, DateTimeOffset next) => new()
    {
        Id = id, Type = "Test.Event", Payload = "{}", OccurredAt = DateTimeOffset.UtcNow, Attempts = attempts, Error = error, NextAttemptAt = next,
    };

    [Fact]
    public async Task The_database_card_links_WebDataStudio_only_when_the_app_has_it()
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();

        var with = await new DatabaseStatus(db, Options.Create(Tools(("webdatastudio", "https://data.example.com")))).GetAsync(Ct);
        var without = await new DatabaseStatus(db, Options.Create(Tools(("grafana", "https://grafana.example.com")))).GetAsync(Ct);

        with.Links.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(new StatusLink("WebDataStudio", "https://data.example.com", "webdatastudio"));
        without.Links.ShouldBeNull();
    }

    [Fact]
    public void Tool_links_take_the_sign_in_proxy_first_and_leave_out_tools_the_app_lacks()
    {
        var services = Tools(("rediscommander-signin", "https://commander.example.com"), ("rediscommander", "http://localhost:8081"), ("redisinsight", "http://localhost:5540"),
            ("webdatastudio", "not an address"));

        var links = services.ToolLinks(("webdatastudio", "WebDataStudio"), ("rediscommander", "Redis Commander"), ("redisinsight", "RedisInsight"), ("prometheus", "Prometheus"));

        links.ShouldNotBeNull().Select(l => (l.Title, l.Url, l.Icon, l.External)).ShouldBe(
            [("Redis Commander", "https://commander.example.com", "rediscommander", true), ("RedisInsight", "http://localhost:5540", "redisinsight", true)]);
        new CoworkeeServicesOptions().ToolLinks(("webdatastudio", "WebDataStudio")).ShouldBeNull();
    }

    private static CoworkeeServicesOptions Tools(params (string Name, string Url)[] tools)
    {
        var services = new CoworkeeServicesOptions();
        foreach (var (name, url) in tools)
        {
            services[name] = new CoworkeeServiceOptions { Url = url };
        }

        return services;
    }
}
