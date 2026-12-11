using System.Net;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor;
using MudBlazor.Services;
using NSubstitute;

namespace Coworkee.Client.Blazor.ClientEntities.Tests;

public sealed class ClientEntitySwitchTests : BunitContext
{
    private readonly FakeServer _server = new();
    private readonly ICoworkeeApi _api = Substitute.For<ICoworkeeApi>();
    private readonly FakeTable _table = new();
    private readonly ClientEntities _entities;

    public ClientEntitySwitchTests()
    {
        _server.Rows.Add(new Gadget(Guid.CreateVersion7(), "Drill", "Tools", 99));
        _server.Rows.Add(new Gadget(Guid.CreateVersion7(), "Lamp", "Light", 35));
        _api.GetSettingsAsync(SettingScope.User, default).ReturnsForAnyArgs([]);
        _entities = new ClientEntities(new ClientEntityApi(new HttpClient(_server) { BaseAddress = new Uri("http://app/") }), _server,
            new NoClientEntityStorage(), null, new ClientEntitySignal(), NullLogger<ClientEntities>.Instance, new ClientEntityModes(_api, NullLogger<ClientEntityModes>.Instance));
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        var texts = Substitute.For<ILocalizationApi>();
        texts.GetTextsAsync(default!, default).ReturnsForAnyArgs(call => new Contracts.Localization.TextsDto(call.Arg<string>(), new Dictionary<string, string>()));
        Services.AddSingleton(texts);
        Services.AddSingleton<CoworkeeLocalizer>();
        Services.AddSingleton(_entities);
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private async Task<(IRenderedComponent<ClientEntitySwitch> Switch, IRenderedComponent<MudPopoverProvider> Popovers, ClientEntitySet<Gadget> Set)> LocalAsync()
    {
        var popovers = Render<MudPopoverProvider>();
        var control = Render<ClientEntitySwitch>(p => p.Add(c => c.Table, _table));
        control.Markup.Trim().ShouldStartWith("<style>");
        control.FindAll("[data-testid='client-entity-state']").ShouldBeEmpty();
        var set = (await _entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct))!;
        await set.WhenLocalAsync(Ct);
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("synced"));
        return (control, popovers, set);
    }

    [Fact]
    public async Task Shows_where_searching_runs_and_reloads_the_table_when_the_rows_arrive()
    {
        var (control, _, _) = await LocalAsync();

        control.Find("[data-testid='client-entity-state']").GetAttribute("data-mode").ShouldBe("Client");
        control.Find("[data-testid='client-entity-state']").ClassList.ShouldContain("local");
        control.WaitForAssertion(() => _table.Reloads.ShouldBe(1));
    }

    [Fact]
    public async Task Rows_fetched_again_unchanged_reload_no_table_a_changed_value_does()
    {
        var (control, _, set) = await LocalAsync();
        control.WaitForAssertion(() => _table.Reloads.ShouldBe(1));
        _server.NextChanges = new Contracts.Data.ClientEntityChanges(_server.Now.AddMinutes(1), 2, [.. _server.Rows.Select(r => r.Id)], [], false);

        await set.RefreshAsync(Ct);
        await Task.Delay(200, Ct);

        _table.Reloads.ShouldBe(1);
        _server.Rows[0] = _server.Rows[0] with { Price = 1 };
        _server.NextChanges = new Contracts.Data.ClientEntityChanges(_server.Now.AddMinutes(2), 2, [.. _server.Rows.Select(r => r.Id)], [], false);

        await set.RefreshAsync(Ct);

        control.WaitForAssertion(() => _table.Reloads.ShouldBe(2));
    }

    [Fact]
    public async Task While_the_copy_loads_the_menu_checks_the_server_and_shows_the_browser_as_pending()
    {
        var popovers = Render<MudPopoverProvider>();
        var control = Render<ClientEntitySwitch>(p => p.Add(c => c.Table, _table));
        var rows = new TaskCompletionSource();
        _server.RowsGate = rows.Task;
        var set = (await _entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct))!;
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("downloading"));

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());

        popovers.WaitForAssertion(() => Checked(popovers).ShouldBe(("Search in the browser (loading…)", false, true)));
        set.Mode.ShouldBe(ClientEntityMode.Client, "the choice stays the browser");
        rows.SetResult();
        await set.WhenLocalAsync(Ct);
        popovers.WaitForAssertion(() => Checked(popovers).ShouldBe(("Search in the browser", true, false)));
    }

    [Fact]
    public async Task A_copy_coming_as_one_snapshot_shows_a_running_ring_until_it_is_there()
    {
        // SQLite in the browser takes the whole copy as one file: no rows arrive one by one, so a ring by rows stayed at zero, i.e. invisible
        var store = new MemoryStore { TakesSnapshots = true };
        var entities = new ClientEntities(new ClientEntityApi(new HttpClient(_server) { BaseAddress = new Uri("http://app/") }), _server,
            new NoClientEntityStorage(), null, new ClientEntitySignal(), NullLogger<ClientEntities>.Instance, new ClientEntityModes(_api, NullLogger<ClientEntityModes>.Instance), store);
        Services.AddSingleton(entities);
        var snapshot = new TaskCompletionSource();
        _server.SnapshotGate = snapshot.Task;
        var control = Render<ClientEntitySwitch>(p => p.Add(c => c.Table, _table));

        var set = (await entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct))!;

        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("downloading"));
        control.Find(".cw-ce-ring").OuterHtml.ShouldContain("mud-progress-indeterminate");
        snapshot.SetResult();
        await set.WhenLocalAsync(Ct);
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("synced"));
        control.Find(".cw-ce-ring").OuterHtml.ShouldNotContain("mud-progress-indeterminate");
        _server.SnapshotRequests.ShouldBe(1);
        await entities.DisposeAsync();
    }

    [Fact]
    public async Task A_set_too_large_to_mirror_checks_the_server_and_shows_nothing_pending()
    {
        _server.MaxRows = 1;
        var popovers = Render<MudPopoverProvider>();
        var control = Render<ClientEntitySwitch>(p => p.Add(c => c.Table, _table));
        await _entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct);
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("too-large"));

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());

        popovers.WaitForAssertion(() => Checked(popovers).ShouldBe(("Search in the browser", false, true)));
    }

    [Fact]
    public async Task Without_a_table_the_switch_shows_the_set_it_names_and_switches_it()
    {
        var wait = TimeSpan.FromSeconds(15);
        var popovers = Render<MudPopoverProvider>();
        var control = Render<ClientEntitySwitch>(p => p.Add(c => c.EntitySet, "Gadgets"));
        control.FindAll("[data-testid='client-entity-state']").ShouldBeEmpty();
        var set = (await _entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct))!;
        await set.WhenLocalAsync(Ct);
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("synced"), wait);

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());
        popovers.WaitForElement("[data-choice='Server']", wait);
        await popovers.InvokeAsync(() => popovers.Find("[data-choice='Server']").ClickAsync(new()));

        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-mode").ShouldBe("Server"), wait);
        set.Mode.ShouldBe(ClientEntityMode.Server);
        _table.Reloads.ShouldBe(0, "no table to reload");
    }

    // the browser item's text and which of the two items carries the check
    private static (string Browser, bool BrowserChecked, bool ServerChecked) Checked(IRenderedComponent<MudPopoverProvider> popovers) =>
        (popovers.Find("[data-choice='Client']").TextContent.Trim(), popovers.FindAll("[data-choice='Client'] .cw-ce-check").Count == 1,
            popovers.FindAll("[data-choice='Server'] .cw-ce-check").Count == 1);

    [Fact]
    public async Task After_a_new_group_selection_the_switch_shows_the_server_until_the_new_set_is_local()
    {
        var (control, _, old) = await LocalAsync();
        string? State() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state");

        _server.Partition = "p2";
        await _entities.ScopeChangedAsync();

        control.WaitForAssertion(() => State().ShouldBe("idle"));
        control.Find("[data-testid='client-entity-state']").ClassList.ShouldContain("server");
        var feed = new TaskCompletionSource();
        _server.Feed = feed.Task;
        var next = _entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct);
        await Task.Delay(100, Ct);
        control.Find("[data-testid='client-entity-state']").ClassList.ShouldContain("server");
        feed.SetResult();
        var set = (await next)!;
        await set.WhenLocalAsync(Ct);

        set.ShouldNotBeSameAs(old);
        control.WaitForAssertion(() => State().ShouldBe("synced"));
        control.Find("[data-testid='client-entity-state']").ClassList.ShouldContain("local");
    }

    [Fact]
    public async Task A_new_partition_from_the_server_reloads_the_table_after_the_old_copy_went()
    {
        // a data filter signal (another membership or role) reloads the table at once from the still open copy; the copy goes later: the table asks again
        var (control, _, _) = await LocalAsync();
        control.WaitForAssertion(() => _table.Reloads.ShouldBe(1));
        ClientEntities.SettingsDelay = TimeSpan.Zero;
        _server.Partition = "p2";

        await _entities.SettingsChangedAsync();

        control.WaitForAssertion(() => _table.Reloads.ShouldBe(2));
        _entities.AnswersLocally("Gadgets").ShouldBeFalse();
    }

    [Fact]
    public async Task The_menu_pauses_and_resumes_the_sync()
    {
        var (control, popovers, set) = await LocalAsync();

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());
        popovers.WaitForElement("[data-testid='client-entity-pause']");
        await popovers.InvokeAsync(() => popovers.Find("[data-testid='client-entity-pause']").ClickAsync(new()));

        control.WaitForAssertion(() => set.SyncPaused.ShouldBeTrue());
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("paused"));

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());
        popovers.WaitForElement("[data-testid='client-entity-pause']");
        await popovers.InvokeAsync(() => popovers.Find("[data-testid='client-entity-pause']").ClickAsync(new()));

        control.WaitForAssertion(() => set.SyncPaused.ShouldBeFalse());
        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-state").ShouldBe("synced"));
    }

    [Fact]
    public async Task Choosing_the_server_sends_queries_there_and_is_remembered_for_the_user()
    {
        var (control, popovers, set) = await LocalAsync();

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());
        popovers.WaitForElement("[data-choice='Server']");
        await popovers.InvokeAsync(() => popovers.Find("[data-choice='Server']").ClickAsync(new()));

        control.WaitForAssertion(() => control.Find("[data-testid='client-entity-state']").GetAttribute("data-mode").ShouldBe("Server"));
        control.WaitForAssertion(() => _table.Reloads.ShouldBe(2));
        await _api.Received().SetSettingsAsync(SettingScope.User,
            Arg.Is<IReadOnlyDictionary<string, string?>>(v => v[TableSettings.ClientEntityModes]!.Contains("\"Gadgets\":\"Server\"")), Arg.Any<CancellationToken>());
        var before = _server.Queries.Count;
        await set.QueryAsync(new ODataQuery { Top = 5 }, Ct);
        _server.Queries.Count.ShouldBe(before + 1);
    }

    [Fact]
    public async Task Compare_runs_the_current_query_on_both_sides_reports_and_picks_the_faster()
    {
        var (control, popovers, set) = await LocalAsync();
        var snackbar = Services.GetRequiredService<ISnackbar>();

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());
        popovers.WaitForElement("[data-testid='client-entity-compare']");
        await popovers.InvokeAsync(() => popovers.Find("[data-testid='client-entity-compare']").ClickAsync(new()));

        control.WaitForAssertion(() => snackbar.ShownSnackbars.ShouldHaveSingleItem().Message.ShouldContain("Both found 1 rows."));
        snackbar.ShownSnackbars.Single().Message.ShouldMatch(@"^Browser \d+ ms, server \d+ ms\. .* from now on\.$");
        _server.Queries.ShouldContain(q => q.Filter != null && q.Filter.StartsWith("(Category eq 'Tools') and (Id ne ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Compare_of_a_query_the_browser_cannot_answer_says_so_and_searches_on_the_server()
    {
        var (control, popovers, set) = await LocalAsync();
        _table.Filter = "Unknown eq 1";
        var snackbar = Services.GetRequiredService<ISnackbar>();

        await control.Find("[data-testid='client-entity-state']").ClickAsync(new());
        popovers.WaitForElement("[data-testid='client-entity-compare']");
        await popovers.InvokeAsync(() => popovers.Find("[data-testid='client-entity-compare']").ClickAsync(new()));

        control.WaitForAssertion(() => snackbar.ShownSnackbars.ShouldHaveSingleItem().Message.ShouldStartWith("The browser cannot answer this query"));
        snackbar.ShownSnackbars.Single().Message.ShouldContain("Unknown");
        snackbar.ShownSnackbars.Single().Severity.ShouldBe(Severity.Warning);
        control.WaitForAssertion(() => set.Mode.ShouldBe(ClientEntityMode.Server));
    }

    [Fact]
    public async Task A_remembered_server_choice_applies_to_the_new_copy()
    {
        _api.GetSettingsAsync(SettingScope.User, default).ReturnsForAnyArgs([new SettingValueDto(TableSettings.ClientEntityModes, "{\"gadgets\":\"Server\"}", true)]);

        var set = (await _entities.SetAsync<Gadget>("Gadgets", cancellationToken: Ct))!;
        await set.WhenLocalAsync(Ct);

        await Task.Delay(50, Ct);
        set.Mode.ShouldBe(ClientEntityMode.Server);
    }

    [Theory]
    [InlineData("POST", "bff/logout", true, false)]
    [InlineData("POST", "api/v1/gadgets", false, true)]
    [InlineData("GET", "api/v1/gadgets", false, false)]
    public async Task The_http_handler_drops_the_copies_on_sign_out_and_refreshes_them_after_writes(string method, string path, bool cleared, bool mutated)
    {
        var storage = new MemoryStorage();
        storage.Saved["key"] = [1];
        var signal = new ClientEntitySignal();
        var raised = false;
        signal.Mutated += () => raised = true;
        using var client = new HttpClient(new ClientEntityHttpHandler(signal, storage, new CoworkeeClientOptions()) { InnerHandler = new Ok() }) { BaseAddress = new Uri("http://app/") };

        await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct);

        (storage.Saved.Count == 0).ShouldBe(cleared);
        raised.ShouldBe(mutated);
    }

    private sealed class Ok : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }

    private sealed class FakeTable : IDataTable
    {
        public int Reloads { get; private set; }

        public string EntitySet => "Gadgets";

        public string? Expand => null;

        public string Filter { get; set; } = "Category eq 'Tools'";

        public ODataQuery CurrentQuery => new() { Filter = Filter, Top = 25, Skip = 0 };

        public Task ReloadAsync()
        {
            Reloads++;
            return Task.CompletedTask;
        }
    }
}
