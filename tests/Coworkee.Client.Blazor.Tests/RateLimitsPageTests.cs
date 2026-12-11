using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Auditing;
using Coworkee.Client.Blazor.Components.Users;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.RateLimiting;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

public sealed class RateLimitsPageTests : ClientTestBase
{
    private static readonly Guid Partners = Guid.NewGuid();
    private static readonly Guid Sales = Guid.NewGuid();
    private static readonly Guid Ada = Guid.NewGuid();
    private readonly IRateLimitsApi _api = Substitute.For<IRateLimitsApi>();
    private readonly FakeODataClient _odata = new();

    private static readonly RateLimitRuleDto Global = Rule(null, "global", RateLimitRuleSource.Configured, RateLimitTarget.AllRoutes, limit: 1000);
    private static readonly RateLimitRuleDto Upload = Rule(null, "upload", RateLimitRuleSource.BuiltIn, RateLimitTarget.Policy, policy: "upload", limit: 120);
    private static readonly RateLimitRuleDto Ai = Rule(Guid.NewGuid(), "ai", RateLimitRuleSource.Rule, RateLimitTarget.Policy, policy: "ai", limit: 10);
    private static readonly RateLimitRuleDto Chat = Rule(Guid.NewGuid(), null, RateLimitRuleSource.Rule, RateLimitTarget.Route, route: "/api/chat", method: "POST", limit: 20);
    private static readonly RateLimitRuleDto ChatPartners = Rule(Guid.NewGuid(), null, RateLimitRuleSource.Rule, RateLimitTarget.Route, route: "/api/chat", limit: 200,
        roles: [Partners], groups: [Sales]);

    public RateLimitsPageTests()
    {
        Services.AddSingleton(_api);
        Services.AddSingleton<IODataClient>(_odata.With("Groups", new { Id = Sales, Name = "Sales" }));
        Services.AddSingleton(Substitute.For<IAuditApi>());
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Security.PermissionPolicy.For(RateLimitPermissions.Manage), Security.PermissionPolicy.For(AuditPermissions.Requests));
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleDto(Partners, "Partners", null, false)]);
        Api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns([RateLimitPermissions.Manage, AuditPermissions.Requests]);
        _api.GetRulesAsync(Arg.Any<CancellationToken>()).Returns([Global, Upload, Ai, Chat, ChatPartners]);
        _api.GetRoutesAsync(Arg.Any<CancellationToken>()).Returns(Routes);
        _api.GetEffectiveAsync(Arg.Any<CancellationToken>()).Returns(Routes);
    }

    private static IReadOnlyList<RateLimitRouteDto> Routes =>
    [
        new("/api/chat", "POST", "Chat", "ai", false, [Global, Chat, ChatPartners], [Global, Chat]),
        new("/api/v1/files", "POST", "Files", "upload", false, [Global, Upload], [Global, Upload]),
        new("/api/v1/brands", "GET", "Brands", null, false, [Global], [Global]),
        new("/hubs/realtime", null, null, null, true, [], []),
    ];

    private static RateLimitRuleDto Rule(Guid? id, string? builtIn, RateLimitRuleSource source, RateLimitTarget target, string? policy = null, string? route = null,
        string? method = null, int limit = 60, IReadOnlyList<Guid>? roles = null, IReadOnlyList<Guid>? groups = null, bool enabled = true) =>
        new(id, builtIn, source, target, policy, route, method, limit, TimeSpan.FromMinutes(1), RateLimitAlgorithm.FixedWindow, RateLimitPartition.Caller, roles ?? [], groups ?? [],
            enabled, null);

    private (IRenderedComponent<RateLimits> Page, IRenderedComponent<MudDialogProvider> Dialogs) RenderPage()
    {
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var page = Render<RateLimits>();
        page.WaitForAssertion(() => page.FindAll("[data-limits]").Count.ShouldBe(4));
        return (page, dialogs);
    }

    private static Task ExpandAsync(IRenderedComponent<RateLimits> page, string route) =>
        page.FindAll(".mud-table-body .mud-table-row").First(r => r.QuerySelector($"[data-route='{route}']") is not null).QuerySelector("button")!.ClickAsync(new());

    [Fact]
    public void The_routes_show_their_limits_with_the_raises_of_roles_and_groups_and_where_they_come_from()
    {
        var (page, _) = RenderPage();

        page.Find("[data-limits='POST api/chat']").TextContent.ShouldSatisfyAllConditions(
            t => t.ShouldContain("1,000/min · per caller"), t => t.ShouldContain("20/min · per caller"), t => t.ShouldContain("200/min · Partners, Sales"));
        page.Find("[data-route='POST api/chat']").TextContent.ShouldContain("/api/chat");
        page.Find("[data-limits='POST api/v1/files']").TextContent.ShouldContain("120/min");
        page.Find("[data-limits='* hubs/realtime']").TextContent.ShouldContain("Never limited");
        page.FindAll("[data-source]").Select(s => s.TextContent.Trim()).ShouldContain("Custom");
        page.FindAll("[data-source]").Select(s => s.TextContent.Trim()).ShouldContain("Built-in");
        // the rules for all routes and policies on top, a changed built-in one marked
        page.Find("[data-testid='rate-limits-general']").TextContent.ShouldSatisfyAllConditions(
            t => t.ShouldContain("All API routes"), t => t.ShouldContain("Configured"), t => t.ShouldContain("Built-in, changed"));

        page.Find("input[data-testid='rate-limits-search'], [data-testid='rate-limits-search'] input").Input("files");
        page.WaitForAssertion(() => page.FindAll("[data-limits]").Count.ShouldBe(1));
    }

    [Fact]
    public async Task An_audience_rule_without_a_limit_for_everyone_is_flagged_and_cannot_be_saved()
    {
        var orphan = Rule(Guid.NewGuid(), null, RateLimitRuleSource.Rule, RateLimitTarget.Route, route: "/api/v1/brands", method: "GET", limit: 500, roles: [Partners]);
        _api.GetRulesAsync(Arg.Any<CancellationToken>()).Returns([Global, Upload, Ai, Chat, ChatPartners, orphan]);
        var (page, dialogs) = RenderPage();
        page.Find("[data-testid='rate-limits-no-effect']").ShouldNotBeNull();
        await ExpandAsync(page, "GET api/v1/brands");
        page.WaitForAssertion(() => page.Find($"[data-no-effect='{orphan.Name}']"));

        _ = page.Find($"[data-edit-rule='{orphan.Name}']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-error']").TextContent
            .ShouldContain("An audience rule raises a limit; add a limit for everyone on this target first."));
        dialogs.Find("[data-testid='rate-limit-save']").HasAttribute("disabled").ShouldBeTrue();
        // without the audience it is the limit for everyone and fine
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudSelect<Guid>>().Instance.SelectedValuesChanged.InvokeAsync([]));
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-testid='rate-limit-error']").ShouldBeEmpty());
    }

    [Fact]
    public async Task A_rule_for_a_route_starts_from_its_limit_and_saves_with_the_chosen_window()
    {
        var (page, dialogs) = RenderPage();

        var adding = page.Find("[data-add-route='POST api/chat']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-summary']").TextContent.ShouldContain("20/min · per caller"));
        await dialogs.InvokeAsync(() => dialogs.Find("[data-preset='3600']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-summary']").TextContent.ShouldContain("20/h"));
        // an own window, starting from the preset it leaves (1 h): more than a day is refused
        await dialogs.InvokeAsync(() => dialogs.Find("[data-preset='custom']").ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-window'] input, input[data-testid='rate-limit-window']"));
        dialogs.Find("[data-testid='rate-limit-window'] input, input[data-testid='rate-limit-window']").Input("1500");
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-error']").TextContent.ShouldContain("whole number of seconds"));
        dialogs.Find("[data-testid='rate-limit-window'] input, input[data-testid='rate-limit-window']").Input("2");
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-testid='rate-limit-error']").ShouldBeEmpty());

        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='rate-limit-save']").ClickAsync(new()));
        await adding;

        await _api.Received(1).CreateAsync(Arg.Is<RateLimitRuleRequest>(r => r.Target == RateLimitTarget.Route && r.Route == "/api/chat" && r.Method == "POST"
            && r.PermitLimit == 20 && r.Window == TimeSpan.FromHours(2) && r.RoleIds!.Count == 0), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rules_are_edited_disabled_deleted_and_built_in_ones_reset()
    {
        var (page, dialogs) = RenderPage();

        await page.Find($"[data-toggle-rule='upload']").ClickAsync(new());
        await _api.Received(1).UpdateBuiltInAsync("upload", Arg.Is<RateLimitRuleRequest>(r => !r.Enabled && r.PermitLimit == 120), Arg.Any<CancellationToken>());

        // a reset discards the administrator's change: confirmed first
        var resetting = page.Find($"[data-reset-rule='ai']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog").TextContent.ShouldContain("gets its library or configuration values back"));
        await _api.DidNotReceive().ResetBuiltInAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Reset").ClickAsync(new()));
        await resetting;
        await _api.Received(1).ResetBuiltInAsync("ai", Arg.Any<CancellationToken>());
        page.FindAll("[data-reset-rule='upload']").ShouldBeEmpty("an unchanged built-in rule has nothing to reset");
        page.FindAll("[data-delete-rule='upload']").ShouldBeEmpty("a built-in rule is reset, not deleted");

        // the route's own rules sit in its row
        await ExpandAsync(page, "POST api/chat");
        page.WaitForAssertion(() => page.Find($"[data-edit-rule='{Chat.Name}']"));
        var editing = page.Find($"[data-edit-rule='{Chat.Name}']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-save']"));
        dialogs.Find("[data-testid='rate-limit-permits'] input, input[data-testid='rate-limit-permits']").Input("25");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='rate-limit-save']").ClickAsync(new()));
        await editing;
        await _api.Received(1).UpdateAsync(Chat.Id!.Value, Arg.Is<RateLimitRuleRequest>(r => r.PermitLimit == 25 && r.Route == "/api/chat"), Arg.Any<CancellationToken>());

        page.WaitForAssertion(() => page.Find($"[data-delete-rule='{ChatPartners.Name}']"));
        var deleting = page.Find($"[data-delete-rule='{ChatPartners.Name}']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;
        await _api.Received(1).DeleteAsync(ChatPartners.Id!.Value, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Who_gets_what_shows_the_limits_of_a_user_with_the_roles_and_groups()
    {
        var raised = ChatPartners;
        _api.PreviewAsync(Ada, "/api/chat", "POST", Arg.Any<CancellationToken>()).Returns([Global, raised]);
        var (page, _) = RenderPage();

        await page.InvokeAsync(() => page.FindComponent<UserPickerField>().Instance.ValueChanged.InvokeAsync(Ada));

        page.WaitForAssertion(() => page.Find("[data-limits='POST api/chat']").TextContent.ShouldContain("200/min · per caller"));
        page.Find("[data-limits='POST api/chat']").TextContent.ShouldNotContain("20/min · per caller");
        page.Find("[data-limits='POST api/v1/files']").TextContent.ShouldContain("120/min");
        await _api.DidNotReceive().PreviewAsync(Ada, "/api/v1/files", Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_change_by_someone_else_shows_at_once()
    {
        var (page, _) = RenderPage();
        var added = Rule(Guid.NewGuid(), null, RateLimitRuleSource.Rule, RateLimitTarget.Route, route: "/nowhere", limit: 7);
        _api.GetRulesAsync(Arg.Any<CancellationToken>()).Returns([Global, Upload, Ai, Chat, ChatPartners, added]);

        await page.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Type("RateLimit")));

        page.WaitForAssertion(() => page.Find($"[data-rule='{added.Name}']").TextContent.ShouldContain("7/min"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_request_log_shows_the_route_with_its_limit_and_offers_a_limit_to_managers(bool manager)
    {
        if (!manager)
        {
            Api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns([AuditPermissions.Requests]);
        }

        var (page, dialogs) = RenderRequestLog();

        page.Find(".mud-table-body .mud-table-row").ClassList.ShouldContain("cw-row-error");
        // request log viewers see the limits too (read-only list), only managers create one
        page.WaitForAssertion(() => page.Find("[data-request-limit='upload']").TextContent.ShouldContain("120/min · per caller"));
        await _api.DidNotReceive().GetRoutesAsync(Arg.Any<CancellationToken>());
        if (!manager)
        {
            page.FindAll("[data-testid='request-log-create-limit']").ShouldBeEmpty();
            return;
        }

        var creating = page.Find("[data-testid='request-log-create-limit']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-summary']").TextContent.ShouldContain("120/min"));
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='rate-limit-save']").ClickAsync(new()));
        await creating;
        await _api.Received(1).CreateAsync(Arg.Is<RateLimitRuleRequest>(r => r.Route == "/api/v1/files" && r.Method == "POST" && r.PermitLimit == 120),
            Arg.Any<CancellationToken>());
        await _api.Received(2).GetEffectiveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_request_log_of_another_tenant_shows_no_limits()
    {
        _api.GetEffectiveAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(403, "rate_limits.system_only", null));

        var (page, _) = RenderRequestLog();

        page.FindAll("[data-request-limit]").ShouldBeEmpty();
        page.FindAll("[data-testid='request-log-create-limit']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Create_limit_in_the_request_log_reports_a_failed_load_instead_of_opening_the_editor()
    {
        _api.GetRulesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(500, null, null, "The database is away."));
        var (page, dialogs) = RenderRequestLog();
        page.WaitForAssertion(() => page.Find("[data-testid='request-log-create-limit']"));

        await page.Find("[data-testid='request-log-create-limit']").ClickAsync(new());

        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldContain(s => s.Message == "The database is away.");
        dialogs.FindAll("[data-testid='rate-limit-save']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_custom_window_after_the_one_day_preset_keeps_the_day()
    {
        var (page, dialogs) = RenderPage();
        _ = page.Find("[data-add-route='POST api/chat']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("[data-preset='86400']"));

        await dialogs.InvokeAsync(() => dialogs.Find("[data-preset='86400']").ClickAsync(new()));
        await dialogs.InvokeAsync(() => dialogs.Find("[data-preset='custom']").ClickAsync(new()));

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-summary']").TextContent.ShouldContain("20/d"));
    }

    [Fact]
    public async Task Who_gets_what_copes_with_a_route_listed_twice()
    {
        _api.GetRoutesAsync(Arg.Any<CancellationToken>()).Returns([.. Routes, Routes[0]]);
        _api.PreviewAsync(Ada, "/api/chat", "POST", Arg.Any<CancellationToken>()).Returns([Global, ChatPartners]);
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var page = Render<RateLimits>();
        page.WaitForAssertion(() => page.FindAll("[data-limits]").Count.ShouldBe(5));

        await page.InvokeAsync(() => page.FindComponent<UserPickerField>().Instance.ValueChanged.InvokeAsync(Ada));

        page.WaitForAssertion(() => page.FindAll("[data-limits='POST api/chat']").ShouldAllBe(e => e.TextContent.Contains("200/min · per caller")));
    }

    [Fact]
    public void Switched_off_rate_limiting_is_noted_and_routes_wrap_after_their_slashes()
    {
        _api.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new RateLimitingStatusDto(false));

        var (page, _) = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-testid='rate-limits-disabled']").TextContent.ShouldContain("Coworkee:RateLimiting:Enabled"));
        page.Find("[data-route='POST api/v1/files'] code").InnerHtml.ShouldBe("/<wbr>api/<wbr>v1/<wbr>files<wbr>");
    }

    [Fact]
    public void Full_in_memory_counters_are_noted()
    {
        _api.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new RateLimitingStatusDto(true, CountersFull: true));

        var (page, _) = RenderPage();

        page.WaitForAssertion(() => page.Find("[data-testid='rate-limits-counters-full']").TextContent.ShouldContain("MaxMemoryCounters"));
        page.FindAll("[data-testid='rate-limits-disabled']").ShouldBeEmpty();
    }

    // the notice is asked again with every realtime reload of the page, not only when it opens
    [Fact]
    public async Task The_counters_notice_follows_the_realtime_reloads()
    {
        var (page, _) = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-testid='rate-limits-general']"));
        page.FindAll("[data-testid='rate-limits-counters-full']").ShouldBeEmpty();

        _api.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new RateLimitingStatusDto(true, CountersFull: true));
        await page.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Type("RateLimit")));
        page.WaitForAssertion(() => page.Find("[data-testid='rate-limits-counters-full']"));

        _api.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new RateLimitingStatusDto(true));
        await page.InvokeAsync(() => Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Type("RateLimit")));
        page.WaitForAssertion(() => page.FindAll("[data-testid='rate-limits-counters-full']").ShouldBeEmpty());
    }

    [Fact]
    public void The_editor_says_whose_roles_and_groups_count()
    {
        var (page, dialogs) = RenderPage();
        page.FindAll("[data-testid='rate-limits-disabled']").ShouldBeEmpty();

        _ = page.Find("[data-testid='rate-limits-add']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='rate-limit-audience-tenant']").TextContent.ShouldContain("system tenant"));
        RateLimitText.Segments("/api/v1/x").ShouldBe(["/", "api/", "v1/", "x"]);
    }

    [Fact]
    public void Before_the_migration_the_page_says_what_to_do()
    {
        _api.GetRulesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(409, "rate_limits.table_missing", null,
            "The table of the rate limit rules is missing: add a migration and apply it (coworkee migrations add RateLimits)."));

        var page = Render<RateLimits>();

        page.WaitForAssertion(() => page.Find("[data-testid='rate-limits-error']").TextContent.ShouldContain("add a migration"));
    }

    [Fact]
    public void Outside_the_system_tenant_the_page_shows_only_why()
    {
        _api.GetRulesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(403, "rate_limits.system_only", null));

        var page = Render<RateLimits>();

        page.WaitForAssertion(() => page.Find("[data-testid='rate-limits-error']").TextContent.ShouldContain("managed from the system tenant"));
        page.FindAll("[data-testid='rate-limits-routes'], [data-testid='rate-limits-general'], [data-testid='rate-limits-preview']").ShouldBeEmpty();
    }

    private (IRenderedComponent<RequestLog> Page, IRenderedComponent<MudDialogProvider> Dialogs) RenderRequestLog()
    {
        _odata.With("RequestLog",
            new RequestLogDto(Guid.CreateVersion7(), DateTimeOffset.UtcNow, null, null, null, null, null, "POST", "/api/v1/files", null, "/api/v1/files", "Upload", 429, 3,
                null, null, null, null));
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        var page = Render<RequestLog>();
        page.WaitForAssertion(() => page.Find("[data-request-route='/api/v1/files']"));
        return (page, dialogs);
    }
}
