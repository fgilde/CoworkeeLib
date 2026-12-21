using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.ExternalApis.Components;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions;
using NSubstitute;
using ExternalApisPage = Coworkee.Client.Blazor.ExternalApis.Pages.ExternalApis;

namespace Coworkee.Client.Blazor.ExternalApis.Tests;

/// <summary>The external APIs page, the send menu of lists and record pages, and the job dialog over a substitute API.</summary>
public sealed class ExternalApisClientTests : BunitContext
{
    private static readonly ExternalApiOfferDto Order = new(Guid.NewGuid(), "Order", "shop.order");

    private readonly IExternalApisApi _api = Substitute.For<IExternalApisApi>();
    private readonly FakeRealtime _realtime = new();
    private readonly Bunit.TestDoubles.BunitAuthorizationContext _auth;
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;

    static ExternalApisClientTests() => DefaultWaitTimeout = TimeSpan.FromSeconds(30);

    public ExternalApisClientTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServicesWithExtensions();
        _auth = AddAuthorization();
        _auth.SetAuthorized("ada@acme.test");
        Services.AddSingleton(_api);
        var core = Substitute.For<ICoworkeeApi>();
        core.GetServicesAsync(Arg.Any<CancellationToken>()).Returns(new ServiceDirectoryResult([], []));
        Services.AddSingleton(core);
        Services.AddSingleton(Substitute.For<Data.IDataTransferApi>());
        Services.AddSingleton<IRealtimeConnection>(_realtime);
        Services.AddScoped<RealtimeClient>();
        var texts = Substitute.For<Localization.ILocalizationApi>();
        texts.GetTextsAsync(default!, default).ReturnsForAnyArgs(call => new Contracts.Localization.TextsDto(call.Arg<string>(), new Dictionary<string, string>()));
        Services.AddSingleton(texts);
        Services.AddSingleton<Localization.CoworkeeLocalizer>();
        Services.AddSingleton(new CoworkeeClientOptions());
        Services.AddSingleton<Dialogs.DialogOptionsContributor>();
        Services.AddScoped<Dialogs.CoworkeeDialogOptions>();
        Services.AddScoped<Layout.LayoutPreferences>();
        Services.AddScoped<Coworkee.Client.Blazor.Components.LayoutState>();
        _api.GetOffersAsync("Gadgets", Arg.Any<CancellationToken>()).Returns([Order]);
        _popovers = Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private void Grant(params string[] permissions) => _auth.SetPolicies([.. permissions.Select(Security.PermissionPolicy.For)]);

    private static ExternalApiJobDto Job(ExternalApiJobStatus status, string? error = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Order", "Gadgets", [Guid.NewGuid()], status, 3, null, 503, error, null, DateTimeOffset.UtcNow, Guid.NewGuid(), null);

    [Fact]
    public void A_sender_sees_the_jobs_and_a_manager_the_connections_operations_and_bindings_too_which_follow_changes()
    {
        var jobs = new List<ExternalApiJobDto> { Job(ExternalApiJobStatus.Failed, "The endpoint answered 503.") };
        _api.GetJobsAsync(default, default, default, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<ExternalApiJobDto>>([.. jobs]));
        _api.GetConnectionsAsync(Arg.Any<CancellationToken>()).Returns([new ExternalApiConnectionDto(Guid.NewGuid(), "shop", "Shop", "https://shop.test", null, ExternalApiAuth.Bearer, null,
            ExternalApiKeyLocation.Header, null, null, true)]);
        Grant(ExternalApiPermissions.Send);

        var page = Render<ExternalApisPage>();
        page.WaitForAssertion(() => page.Find("[data-status='Failed']"));
        page.FindAll(".mud-tab").Count.ShouldBe(1);
        _api.DidNotReceiveWithAnyArgs().GetConnectionsAsync(default);

        jobs.Add(Job(ExternalApiJobStatus.Succeeded));
        _realtime.Push(ExternalApiTopics.Changed);
        page.WaitForAssertion(() => page.FindAll("[data-status]").Count.ShouldBe(2));

        Grant(ExternalApiPermissions.Send, ExternalApiPermissions.Manage);
        var managed = Render<ExternalApisPage>();
        managed.WaitForAssertion(() => managed.FindAll(".mud-tab").Count.ShouldBe(4));
        _api.Received().GetConnectionsAsync(Arg.Any<CancellationToken>());

        // the sign-in in the words of the connection dialog ("Bearer token", "API key"), not the enum's name
        managed.FindAll(".mud-tab")[1].Click();
        managed.WaitForAssertion(() => managed.Find("[data-testid='connections-table'] tbody").TextContent.ShouldContain("Bearer token"));
    }

    [Fact]
    public async Task A_list_sends_only_its_selected_rows_after_a_confirmation_that_names_how_many()
    {
        Grant(ExternalApiPermissions.Send);
        var table = new FakeTable();
        _api.SendAsync(default, default!, default).ReturnsForAnyArgs([Job(ExternalApiJobStatus.Queued), Job(ExternalApiJobStatus.Queued)]);

        var action = Render<ListSendAction>(p => p.Add(a => a.Table, table));
        await action.WaitForElement("[data-testid='external-api-send'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-offer='Order']").ClassList.ShouldContain("mud-disabled");

        table.SelectedKeys = [Guid.NewGuid(), Guid.NewGuid()];
        action.Render(p => p.Add(a => a.Table, table));
        _popovers.WaitForAssertion(() => _popovers.Find("[data-offer='Order']").ClassList.ShouldNotContain("mud-disabled"));
        _ = _popovers.Find("[data-offer='Order']").ClickAsync(new());

        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("2 records go to Order. This cannot be undone."));
        _ = _dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Send").ClickAsync(new());
        await EventuallyAsync(() => _api.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IExternalApisApi.SendAsync)));
        await _api.Received(1).SendAsync(Order.Id, Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(table.SelectedKeys)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Without_the_send_permission_or_a_selectable_list_there_is_no_menu_and_no_question()
    {
        Grant();
        var record = Render<RecordToolbarItems>(p => p.Add(r => r.EntitySet, "Gadgets").Add(r => r.Id, Guid.NewGuid()));
        Services.GetServices<RecordToolbarItem>().ShouldBeEmpty();
        record.FindAll("[data-testid='external-api-send']").ShouldBeEmpty();

        var send = Render<RecordSendAction>(p => p.Add(r => r.EntitySet, "Gadgets").Add(r => r.Id, Guid.NewGuid()));
        send.FindAll("[data-testid='external-api-send']").ShouldBeEmpty();
        Grant(ExternalApiPermissions.Send);
        var plain = Render<ListSendAction>(p => p.Add(a => a.Table, new FakeTable { CanSelect = false }));
        plain.FindAll("[data-testid='external-api-send']").ShouldBeEmpty();
        _api.DidNotReceiveWithAnyArgs().GetOffersAsync(default!, default);
    }

    [Fact]
    public async Task A_failed_job_is_sent_again_and_explained_from_its_dialog()
    {
        var job = Job(ExternalApiJobStatus.Failed, "The endpoint answered 422.");
        _api.GetJobAsync(job.Id, Arg.Any<CancellationToken>()).Returns(new ExternalApiJobDetailDto(job, """{"error":"number taken"}""",
            [new ExternalApiCallDto(Guid.NewGuid(), "send", "POST https://shop.test/orders\nAuthorization: ***", "HTTP 422", 422, "The endpoint answered 422.", 12, DateTimeOffset.UtcNow)],
            [], true));
        _api.RetryAsync(job.Id, Arg.Any<CancellationToken>()).Returns(job with { Status = ExternalApiJobStatus.Queued });
        _api.ExplainAsync(job.Id, Arg.Any<CancellationToken>()).Returns("The order number exists already.");
        var dialogs = Services.GetRequiredService<IDialogService>();
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();

        _ = _dialogs.InvokeAsync(() => JobDialog.ShowAsync(dialogs, l, job));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='job-error']").TextContent.ShouldContain("422"));
        _dialogs.Find("[data-testid='job-result']").TextContent.ShouldContain("number taken");
        // counts without a plural to get wrong ("1 records, 1 tries")
        _dialogs.Find("[data-testid='job-counts']").TextContent.ShouldBe("Records: 1, tries: 3");

        await _dialogs.Find("[data-testid='job-explain']").ClickAsync(new());
        await _api.Received(1).ExplainAsync(job.Id, Arg.Any<CancellationToken>());
        await _dialogs.Find("[data-testid='job-retry']").ClickAsync(new());
        await _api.Received(1).RetryAsync(job.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_connection_keeps_its_stored_secret_when_the_field_stays_empty()
    {
        var stored = new ExternalApiConnectionDto(Guid.NewGuid(), "shop", "Shop", "https://shop.test", null, ExternalApiAuth.Bearer, null, ExternalApiKeyLocation.Header, null, null, true);
        _api.SaveConnectionAsync(default, default!, default).ReturnsForAnyArgs(stored);
        var dialogs = Services.GetRequiredService<IDialogService>();
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();

        var shown = _dialogs.InvokeAsync(() => ConnectionDialog.ShowAsync(dialogs, l, stored));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='connection-save']"));
        await _dialogs.Find("[data-testid='connection-save']").ClickAsync(new());

        (await shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBe(stored);
        await _api.Received(1).SaveConnectionAsync(stored.Id, Arg.Is<ExternalApiConnectionRequest>(r => r.Secret == null && r.Auth == ExternalApiAuth.Bearer), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void An_openapi_file_is_chosen_with_a_button_and_fills_the_document()
    {
        var connection = new ExternalApiConnectionDto(Guid.NewGuid(), "shop", "Shop", "https://shop.test", null, ExternalApiAuth.None, null, ExternalApiKeyLocation.Header, null, null, false);
        var dialogs = Services.GetRequiredService<IDialogService>();
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();

        _ = _dialogs.InvokeAsync(() => ImportDialog.ShowAsync(dialogs, l, [connection]));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='import-run']"));
        // a button of the dialog, not the browser's own file input
        _dialogs.FindComponent<MudFileUpload<Microsoft.AspNetCore.Components.Forms.IBrowserFile>>().Find("button").TextContent.Trim().ShouldBe("Choose a file");

        _dialogs.FindComponent<Microsoft.AspNetCore.Components.Forms.InputFile>().UploadFiles(InputFileContent.CreateFromText("{\"openapi\":\"3.0.1\"}", "api.json"));

        _dialogs.WaitForAssertion(() => _dialogs.FindComponents<MudTextField<string>>().Single(f => f.Instance.Label == "Document").Instance.Value.ShouldBe("{\"openapi\":\"3.0.1\"}"));
    }

    [Fact]
    public async Task The_import_offers_file_address_and_paste_and_an_address_is_sent_for_the_server_to_fetch()
    {
        var connection = new ExternalApiConnectionDto(Guid.NewGuid(), "ofd", "OFD", "https://ofd.test", null, ExternalApiAuth.Bearer, null, ExternalApiKeyLocation.Header, null, null, true);
        var result = new ExternalApiImportResultDto(3, 0, ["a", "b", "c"], []);
        _api.ImportAsync(Arg.Any<ExternalApiImportRequest>(), Arg.Any<CancellationToken>()).Returns(result);
        var dialogs = Services.GetRequiredService<IDialogService>();
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();

        var shown = _dialogs.InvokeAsync(() => ImportDialog.ShowAsync(dialogs, l, [connection]));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='import-source']"));
        _dialogs.FindAll("[data-testid='import-source'] .mud-toggle-item").Select(b => b.TextContent.Trim()).ShouldBe(["File", "Address", "Paste"]);
        _dialogs.Find("[data-testid='import-run']").HasAttribute("disabled").ShouldBeTrue();

        _dialogs.FindAll("[data-testid='import-source'] .mud-toggle-item")[1].Click();
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='import-url']"));
        _dialogs.FindAll("[data-testid='import-file']").ShouldBeEmpty();
        _dialogs.Find("[data-testid='import-url']").Input("{{OFD_URL}}/API/swagger.yaml");
        _dialogs.Find("[data-testid='import-with-auth']").Change(true);
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='import-run']").HasAttribute("disabled").ShouldBeFalse());
        _dialogs.Find("[data-testid='import-run']").Click();

        (await shown.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken)).ShouldBe(result);
        await _api.Received(1).ImportAsync(
            Arg.Is<ExternalApiImportRequest>(r => r.ConnectionId == connection.Id && r.Document == null && r.Url == "{{OFD_URL}}/API/swagger.yaml" && r.WithAuth),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_pasted_yaml_document_is_sent_as_it_is()
    {
        var connection = new ExternalApiConnectionDto(Guid.NewGuid(), "shop", "Shop", "https://shop.test", null, ExternalApiAuth.None, null, ExternalApiKeyLocation.Header, null, null, false);
        var dialogs = Services.GetRequiredService<IDialogService>();
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();

        _ = _dialogs.InvokeAsync(() => ImportDialog.ShowAsync(dialogs, l, [connection]));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='import-source']"));
        _dialogs.FindAll("[data-testid='import-source'] .mud-toggle-item")[2].Click();
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-testid='import-file']").ShouldBeEmpty());
        _dialogs.Find("[data-testid='import-document']").Input("openapi: 3.0.1");
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='import-run']").HasAttribute("disabled").ShouldBeFalse());
        _dialogs.Find("[data-testid='import-run']").Click();

        _dialogs.WaitForAssertion(() => _api.Received(1).ImportAsync(
            Arg.Is<ExternalApiImportRequest>(r => r.Document == "openapi: 3.0.1" && r.Url == null), Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task The_fields_of_the_set_chosen_last_complete_the_formulas_whichever_answer_comes_first()
    {
        var transfer = Services.GetRequiredService<Data.IDataTransferApi>();
        transfer.GetSetsAsync(Arg.Any<CancellationToken>()).Returns([new DataTransferSetDto("Orders", false, true, []), new DataTransferSetDto("Customers", false, true, [])]);
        var (orders, customers) = (new TaskCompletionSource<IReadOnlyList<FormulaFieldDto>>(), new TaskCompletionSource<IReadOnlyList<FormulaFieldDto>>());
        transfer.GetFormulaFieldsAsync("Orders", Arg.Any<CancellationToken>()).Returns(orders.Task);
        transfer.GetFormulaFieldsAsync("Customers", Arg.Any<CancellationToken>()).Returns(customers.Task);
        var dialogs = Services.GetRequiredService<IDialogService>();
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();

        _ = _dialogs.InvokeAsync(() => BindingDialog.ShowAsync(dialogs, l, null, []));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='binding-set']"));
        var set = _dialogs.FindComponents<MudSelect<string>>().First();
        // Orders, then Customers before the answer for Orders is there; the slower answer for Orders must not win
        var first = _dialogs.InvokeAsync(() => set.Instance.ValueChanged.InvokeAsync("Orders"));
        var second = _dialogs.InvokeAsync(() => set.Instance.ValueChanged.InvokeAsync("Customers"));
        customers.SetResult([new FormulaFieldDto("Name", "string")]);
        await second;
        orders.SetResult([new FormulaFieldDto("Number", "string")]);
        await first;

        var dialog = _dialogs.FindComponent<BindingDialog>().Instance;
        var fields = (IReadOnlyList<FormulaFieldDto>)typeof(BindingDialog).GetField("_fields", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(dialog)!;
        fields.Select(f => f.Path).ShouldBe(["Name"]);
    }

    private static async Task EventuallyAsync(Func<bool> done)
    {
        for (var waited = 0; !done(); waited += 20)
        {
            waited.ShouldBeLessThan(5000);
            await Task.Delay(20, Xunit.TestContext.Current.CancellationToken);
        }
    }

    private sealed class FakeTable : IDataTable
    {
        public string EntitySet => "Gadgets";

        public string? Expand => null;

        public Data.ODataQuery CurrentQuery => new();

        public IReadOnlyCollection<Guid> SelectedKeys { get; set; } = [];

        public bool CanSelect { get; set; } = true;

        public Task ReloadAsync() => Task.CompletedTask;
    }

    private sealed class FakeRealtime : IRealtimeConnection
    {
        private Action<RealtimeEnvelope>? _handler;

        public event Func<Task>? Reconnected;

        public Task StartAsync() => Task.CompletedTask;

        public Task InvokeAsync(string method, string topic) => Task.CompletedTask;

        public void OnEvent(Action<RealtimeEnvelope> handler) => _handler = handler;

        public Task ReconnectAsync() => Reconnected?.Invoke() ?? Task.CompletedTask;

        public void Push(string topic) =>
            _handler?.Invoke(new RealtimeEnvelope(topic, RealtimeEventTypes.Signal, JsonSerializer.SerializeToElement(new { }, JsonSerializerOptions.Web)));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
