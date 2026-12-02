using System.Net;
using System.Net.Http.Json;
using Coworkee.Application.Status;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Infrastructure.Persistence;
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
        database.Entries.Select(e => e.Label).ShouldBe(["Provider", "Server version", "Pending migrations", "Outbox backlog", "Outbox messages with errors"]);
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
