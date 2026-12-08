using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Settings;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class ServicesPageTests : ClientTestBase
{
    [Fact]
    public void Shows_a_tile_per_service_with_its_health_and_link()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
        [
            new ServiceDto("grafana", "grafana", "https://localhost:17001", ServiceHealth.Healthy),
            new ServiceDto("mail", "mail", "http://localhost:8025", ServiceHealth.Unreachable),
        ], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.FindAll("[data-service]").Count.ShouldBe(2));
        page.Find("[data-service='mail'] [data-health]").GetAttribute("data-health").ShouldBe("Unreachable");
        var link = page.Find("[data-service='grafana'] a");
        (link.GetAttribute("href"), link.GetAttribute("target")).ShouldBe(("https://localhost:17001", "_blank"));
    }

    [Fact]
    public void The_state_stands_under_the_title_so_a_long_title_wraps_instead_of_running_into_it()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
        [
            new ServiceDto("rediscommander-signin", "Redis Commander", "https://localhost:17002", ServiceHealth.Unreachable),
        ], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.Find("[data-service]").ShouldNotBeNull());
        var header = page.Find("[data-service] .mud-card-header-content");
        header.QuerySelector("[data-service-title]")!.TextContent.ShouldBe("Redis Commander");
        header.QuerySelector("[data-service-title] + .mud-chip-container [data-health]").ShouldNotBeNull("the chip follows the title in the same column");
        page.FindAll("[data-service] .mud-card-header-actions").ShouldBeEmpty();
        page.Find("[data-service-title]").GetAttribute("style").ShouldContain("overflow-wrap:anywhere");
    }

    [Fact]
    public void The_aspire_dashboard_stands_on_top_with_its_sign_in_link_and_not_among_the_tiles()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
        [
            new ServiceDto("api", "api", "https://localhost:7001", ServiceHealth.Healthy),
            new ServiceDto("dashboard", "dashboard", "https://localhost:17100/login?t=abc", ServiceHealth.Healthy),
            new ServiceDto("dashboard", "dashboard", "https://other", ServiceHealth.Healthy, "aspireui"),
        ], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.Find("[data-dashboard-link]").GetAttribute("href").ShouldBe("https://localhost:17100/login?t=abc"));
        page.Find("[data-dashboard-link]").GetAttribute("target").ShouldBe("_blank");
        page.Find("[data-dashboard]").TextContent.ShouldContain("Aspire dashboard");
        page.FindAll("[data-source='app'] [data-service]").Select(s => s.GetAttribute("data-service")).ShouldBe(["api"]);
        page.Find("[data-source='aspireui'] [data-service='dashboard']").ShouldNotBeNull("an app of an AspireUI with that name is no dashboard");
    }

    [Fact]
    public void A_dashboard_that_does_not_answer_is_not_shown()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
            [new ServiceDto("dashboard", "dashboard", "https://aspire-dashboard.ext.example.io", ServiceHealth.Unreachable), new ServiceDto("api", "api", "https://api", ServiceHealth.Healthy)], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.Find("[data-service='api']").ShouldNotBeNull());
        page.FindAll("[data-dashboard]").ShouldBeEmpty();
        page.FindAll("[data-service='dashboard']").ShouldBeEmpty();
    }

    [Fact]
    public void Groups_the_services_by_source_and_links_every_url()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
        [
            new ServiceDto("billing", "billing", "https://billing", ServiceHealth.Healthy),
            new ServiceDto("shop", "shop", "https://shop", ServiceHealth.Healthy, "aspireui", ["https://shop", "https://shop-admin"]),
        ], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.FindAll("[data-source]").Count.ShouldBe(2));
        page.Find("[data-source='app'] [data-service='billing']").ShouldNotBeNull();
        page.Find("[data-source='aspireui'] h5").TextContent.ShouldBe("AspireUI");
        page.FindAll("[data-source='aspireui'] [data-service='shop'] a").Select(a => a.GetAttribute("href")).ShouldBe(["https://shop", "https://shop-admin"]);
        page.FindAll("[data-source-unavailable]").ShouldBeEmpty();
    }

    [Fact]
    public void Hints_at_every_source_that_could_not_be_asked()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
            [new ServiceDto("billing", "billing", "https://billing", ServiceHealth.Healthy)], ["aspireui"]));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.Find("[data-source-unavailable='aspireui']").TextContent.ShouldContain("AspireUI"));
        page.Find("[data-source='app'] [data-service='billing']").ShouldNotBeNull();
    }

    [Fact]
    public void A_service_without_an_address_looks_and_acts_like_no_link()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
        [
            new ServiceDto("shop", "shop", "", ServiceHealth.Unhealthy, "aspireui", []),
            new ServiceDto("billing", "billing", "https://billing", ServiceHealth.Healthy, "aspireui", ["https://billing"]),
        ], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.FindAll("[data-service]").Count.ShouldBe(2));
        page.Find("[data-service='shop']").ClassList.ShouldNotContain("cursor-pointer");
        page.FindAll("[data-service='shop'] a").ShouldBeEmpty();
        page.Find("[data-service='billing']").ClassList.ShouldContain("cursor-pointer");
    }

    [Fact]
    public void A_degraded_service_shows_a_warning_and_what_its_health_check_says()
    {
        Api.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult(
            [new ServiceDto("antivirus", "antivirus", "", ServiceHealth.Degraded, Description: "clamd does not answer yet; it loads its signatures")], []));
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies("perm:" + SettingsPermissions.Manage);

        var page = Render<Services>();

        page.WaitForAssertion(() => page.Find("[data-service='antivirus'] [data-health]").GetAttribute("data-health").ShouldBe("Degraded"));
        page.Find("[data-service='antivirus'] .mud-chip").ClassList.ShouldContain("mud-chip-color-warning");
        page.Find("[data-service='antivirus'] [data-service-description]").TextContent.ShouldBe("clamd does not answer yet; it loads its signatures");
        page.FindAll("[data-service='antivirus'] a").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("antivirus", "GppGood")]
    [InlineData("myapp-api", "Api")]
    [InlineData("pgadmin", "Storage")]
    [InlineData("something", "Cloud")]
    [InlineData("webdatastudio", "TableView")]
    [InlineData("rediscommander-signin", "Terminal")]
    [InlineData("redisinsight", "Troubleshoot")]
    [InlineData("redis", "Memory")]
    [InlineData("rabbitmq", "Hub")]
    [InlineData("prometheus-signin", "QueryStats")]
    [InlineData("grafana", "Insights")]
    [InlineData("signoz-signin", "Timeline")]
    [InlineData("kibana", "ManageSearch")]
    [InlineData("opensearch-dashboards", "ManageSearch")]
    [InlineData("meilisearch", "ManageSearch")]
    public void Services_get_an_icon_by_name(string name, string icon) =>
        ServiceIcons.For(name).ShouldBe(typeof(Icons.Material.Outlined).GetField(icon)!.GetValue(null));
}
