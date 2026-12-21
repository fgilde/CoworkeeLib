using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Application.Setup;
using Coworkee.Identity.Setup;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Mappings between sets: the editor's fields, preview, "view as", transfer through the import, AI suggestions, permissions and tenants.</summary>
public sealed class MappingTests(DynamicApp app) : IAsyncLifetime
{
    private const string Root = "/api/v1/dynamic-mappings";
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;
    private readonly FakeAi _ai = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await DynamicHost.StartAsync(app, _setup, configure: builder =>
        {
            builder.Services.AddSingleton<IAiStructuredGenerator>(_ai);
            builder.Services.AddSingleton<UserJobs>();
            builder.Services.AddScoped<IBackgroundJobs, UserJobsClient>();
        });
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static readonly MappingRule[] Rules = [new("Code", "'L-' & {Number}"), new("Size", "{Volume} * 2"), new("Note", "{Customer.Name}")];

    private async Task<(DynamicRecordDto First, DynamicRecordDto Second)> SetsAsync()
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text),
            Property(2, "Volume", DynamicPropertyType.Number),
            Reference(3, "Customer", "Customer"),
            Property(4, "Secret", DynamicPropertyType.Text) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage }));
        await _host.PublishedAsync("Lead", "Leads", Definition(
            Property(1, "Code", DynamicPropertyType.Text) with { Required = RequiredMode.Block },
            Property(2, "Size", DynamicPropertyType.Number),
            Property(3, "Note", DynamicPropertyType.Text)));
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        return (await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", 2), ("Customer", customer.Id), ("Secret", "s3")),
            await _host.RecordAsync("Moves", ("Number", "M-2"), ("Volume", 3)));
    }

    private async Task<DynamicMappingDto> SavedAsync(params MappingRule[] rules) =>
        await OkAsync<DynamicMappingDto>(await _host.Admin.PostAsJsonAsync(Root, new DynamicMappingRequest("Moves as leads", "Moves", "Leads", rules.Length > 0 ? rules : Rules), Json, Ct));

    private static string Text(DynamicMappedRecordDto record, string target) => ((JsonElement)record.Values[target]!).ToString();

    [Fact]
    public async Task Sets_and_target_fields_read_in_the_language_of_the_user_where_the_schema_has_titles_in_it()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Property(1, "Number", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Lead", "Leads", Definition(
            Property(1, "Code", DynamicPropertyType.Text) with { Titles = new Dictionary<string, string> { ["en"] = "Code", ["de"] = "Kennung" } },
            Property(2, "Size", DynamicPropertyType.Number)));
        await _host.ChangeAsync("Lead", s => s.Titles = """{"en":"Lead","de":"Interessent"}""");

        async Task<T> InAsync<T>(string culture, string url)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.AcceptLanguage.ParseAdd(culture);
            return await OkAsync<T>(await _host.Admin.SendAsync(request, Ct));
        }

        (await InAsync<List<DataTransferSetDto>>("de-CH", "/api/v1/data/sets")).Single(s => s.EntitySet == "Leads").Title.ShouldBe("Interessent");
        (await InAsync<List<DataTransferSetDto>>("en", "/api/v1/data/sets")).Single(s => s.EntitySet == "Leads").Title.ShouldBe("Lead");
        // a language without a title: the English one, which the client translates
        (await InAsync<List<DataTransferSetDto>>("fr", "/api/v1/data/sets")).Single(s => s.EntitySet == "Leads").Title.ShouldBe("Lead");
        var fields = await InAsync<DynamicMappingFieldsDto>("de", $"{Root}/fields?source=Moves&target=Leads");
        fields.Target.Single(f => f.Name == "Code").Label.ShouldBe("Kennung");
        fields.Target.Single(f => f.Name == "Size").Label.ShouldBe("Size");
    }

    [Fact]
    public async Task An_administrator_maps_moves_to_leads_previews_views_and_transfers_them()
    {
        var (first, second) = await SetsAsync();

        var fields = await OkAsync<DynamicMappingFieldsDto>(await _host.Admin.GetAsync($"{Root}/fields?source=Moves&target=Leads", Ct));
        fields.Source.ShouldBe(["Customer", "Number", "Secret", "Volume"]);
        fields.Target.Select(f => f.Name).ShouldBe(["Code", "Size", "Note"], ignoreOrder: true);
        // what the schema requires the editor marks as required: the transfer cannot create a lead without it
        fields.Target.Where(f => f.Required).Select(f => f.Name).ShouldBe(["Code"]);
        // the formula editor's completion: the reference with the members of the customer, each with its type
        fields.Fields!.ShouldContain(new FormulaFieldDto("Customer", "Customer", FormulaFieldKind.Reference));
        fields.Fields!.ShouldContain(new FormulaFieldDto("Customer.Name", "Text"));
        fields.Fields!.ShouldContain(new FormulaFieldDto("Volume", "Number"));

        var preview = await OkAsync<List<DynamicMappedRecordDto>>(await _host.Admin.PostAsJsonAsync($"{Root}/preview", new DynamicMappingPreviewRequest("Moves", Rules), Json, Ct));
        preview.Count.ShouldBe(2);
        var one = preview.Single(r => r.Id == first.Id);
        (Text(one, "Code"), ((JsonElement)one.Values["Size"]!).GetDecimal(), Text(one, "Note")).ShouldBe(("L-M-1", 4m, "Acme"));
        preview.Single(r => r.Id == second.Id).Values["Note"].ShouldBeNull();

        // a broken rule is refused on save, a target the set does not have as well
        (await _host.Admin.PostAsJsonAsync(Root, new DynamicMappingRequest("x", "Moves", "Leads", [new("Code", "{Number")]), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _host.Admin.PostAsJsonAsync(Root, new DynamicMappingRequest("x", "Moves", "Leads", [new("Nope", "1")]), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var mapping = await SavedAsync();
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas && m.Type == RealtimeEventTypes.Signal);
        (await OkAsync<List<DynamicMappingDto>>(await _host.Admin.GetAsync($"{Root}?source=Moves", Ct))).ShouldHaveSingleItem().Rules.Count.ShouldBe(3);

        var view = await OkAsync<DynamicMappingViewDto>(await _host.Admin.PostAsJsonAsync($"{Root}/{mapping.Id}/view", new DynamicMappingRecordsRequest([second.Id]), Json, Ct));
        view.Columns.Select(c => c.Name).ShouldBe(["Code", "Size", "Note"]);
        Text(view.Records.ShouldHaveSingleItem(), "Code").ShouldBe("L-M-2");
        (await _host.CountAsync("Leads")).ShouldBe(0);
        (await _host.Admin.PostAsJsonAsync($"{Root}/{mapping.Id}/view",
            new DynamicMappingRecordsRequest([.. Enumerable.Range(0, Mappings.DynamicMappings.MostViewed + 1).Select(_ => Guid.NewGuid())]), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var job = await OkAsync<DataTransferJobDto>(await _host.Admin.PostAsJsonAsync($"{Root}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest([first.Id]), Json, Ct));
        job.EntitySet.ShouldBe("Leads");
        await _host.Services.GetRequiredService<UserJobs>().RunAsync(_host.Services);
        var lead = (await _host.JsonAsync("/odata/Leads")).GetProperty("value").EnumerateArray().ShouldHaveSingleItem();
        (lead.GetProperty("Code").GetString(), lead.GetProperty("Size").GetDecimal(), lead.GetProperty("Note").GetString()).ShouldBe(("L-M-1", 4m, "Acme"));

        // the stored rules change with the token read; an old token is refused
        var changed = await OkAsync<DynamicMappingDto>(await _host.Admin.PutAsJsonAsync($"{Root}/{mapping.Id}?concurrencyToken={mapping.ConcurrencyToken}",
            new DynamicMappingRequest("Moves as leads", "Moves", "Leads", [new("Code", "{Number}")]), Json, Ct));
        changed.Rules.ShouldHaveSingleItem();
        (await _host.Admin.PutAsJsonAsync($"{Root}/{mapping.Id}?concurrencyToken={mapping.ConcurrencyToken}", new DynamicMappingRequest("x", "Moves", "Leads", Rules), Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await _host.Admin.DeleteAsync($"{Root}/{mapping.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await OkAsync<List<DynamicMappingDto>>(await _host.Admin.GetAsync(Root, Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_editor_names_the_owner_and_the_records_under_a_set_and_only_what_the_user_may_read()
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(
            Property(1, "Name", DynamicPropertyType.Text),
            Property(2, "Limit", DynamicPropertyType.Number) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage }));
        await _host.PublishedAsync("Move", "Moves", Definition(Property(1, "Number", DynamicPropertyType.Text), Reference(2, "Customer", "Customer")));
        await _host.PublishedAsync("Item", "Items", Definition(Property(1, "Weight", DynamicPropertyType.Number), Reference(2, "Move", "Move", belongsTo: true)));
        await _host.PublishedAsync("Lead", "Leads", Definition(Property(1, "Code", DynamicPropertyType.Text)));

        var moves = await OkAsync<DynamicMappingFieldsDto>(await _host.Admin.GetAsync($"{Root}/fields?source=Moves&target=Leads", Ct));
        moves.Fields!.ShouldContain(new FormulaFieldDto("Items", "Item", FormulaFieldKind.Collection));
        moves.Fields!.ShouldContain(new FormulaFieldDto("Items.Weight", "Number"));
        moves.Fields!.ShouldContain(new FormulaFieldDto("Customer.Limit", "Number"));
        var items = await OkAsync<DynamicMappingFieldsDto>(await _host.Admin.GetAsync($"{Root}/fields?source=Items&target=Leads", Ct));
        items.Fields!.ShouldContain(new FormulaFieldDto("owner", "Move", FormulaFieldKind.Reference));
        items.Fields!.ShouldContain(new FormulaFieldDto("owner.Number", "Text"));
        items.Fields!.ShouldContain(new FormulaFieldDto("owner.Customer.Name", "Text"));
        // the same list for every formula editor (external API bindings), from the data API
        (await OkAsync<List<FormulaFieldDto>>(await _host.Admin.GetAsync("/api/v1/data/Moves/formula-fields", Ct))).ShouldBe(moves.Fields!);

        // a user without the read permission of the limit, and without customers at all, is not offered them
        var user = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Mappings.Manage, DynamicEntitiesPermissions.View("Move"), DynamicEntitiesPermissions.View("Item"),
            DynamicEntitiesPermissions.View("Customer")));
        var seen = await OkAsync<List<FormulaFieldDto>>(await user.GetAsync("/api/v1/data/Moves/formula-fields", Ct));
        seen.ShouldContain(new FormulaFieldDto("Customer.Name", "Text"));
        seen.ShouldNotContain(f => f.Path == "Customer.Limit");
        var moveOnly = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        var paths = (await OkAsync<List<FormulaFieldDto>>(await moveOnly.GetAsync("/api/v1/data/Moves/formula-fields", Ct))).Select(f => f.Path).ToList();
        paths.ShouldContain("Number");
        paths.ShouldNotContain(p => p.StartsWith("Customer", StringComparison.Ordinal) || p.StartsWith("Items", StringComparison.Ordinal));
        // nobody learns the fields of a set he may not read
        var nobody = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Lead")));
        (await nobody.GetAsync("/api/v1/data/Moves/formula-fields", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Viewing_and_transferring_need_their_permissions_and_read_only_what_the_user_may_read_in_his_tenant()
    {
        var (first, _) = await SetsAsync();
        var mapping = await SavedAsync(new("Code", "{Number}"), new("Note", "{Customer.Name}"), new("Size", "len({Secret})"));

        // a reader of moves only: the mapping without its rules, the view without the customer (no read on customers) and without the secret
        var reader = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        (await OkAsync<List<DynamicMappingDto>>(await reader.GetAsync($"{Root}?source=Moves", Ct))).ShouldHaveSingleItem().Rules.ShouldBeEmpty();
        var seen = (await OkAsync<DynamicMappingViewDto>(await reader.PostAsJsonAsync($"{Root}/{mapping.Id}/view", new DynamicMappingRecordsRequest([first.Id]), Json, Ct)))
            .Records.ShouldHaveSingleItem();
        Text(seen, "Code").ShouldBe("M-1");
        seen.Errors.Keys.ShouldBe(["Note", "Size"], ignoreOrder: true);
        // ... and he may not import leads
        (await reader.PostAsJsonAsync($"{Root}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest([first.Id]), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // managing needs its permission
        foreach (var refused in new[]
                 {
                     await reader.PostAsJsonAsync(Root, new DynamicMappingRequest("x", "Moves", "Leads", Rules), Json, Ct),
                     await reader.PutAsJsonAsync($"{Root}/{mapping.Id}", new DynamicMappingRequest("x", "Moves", "Leads", Rules), Json, Ct),
                     await reader.DeleteAsync($"{Root}/{mapping.Id}", Ct),
                     await reader.GetAsync($"{Root}/{mapping.Id}", Ct),
                     await reader.GetAsync($"{Root}/fields?source=Moves&target=Leads", Ct),
                     await reader.PostAsJsonAsync($"{Root}/preview", new DynamicMappingPreviewRequest("Moves", Rules), Json, Ct),
                     await reader.PostAsJsonAsync($"{Root}/suggest", new DynamicMappingSuggestRequest("Moves", "Leads"), Json, Ct),
                 })
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // without read on the source: no mapping, no view
        var stranger = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Lead")));
        (await OkAsync<List<DynamicMappingDto>>(await stranger.GetAsync(Root, Ct))).ShouldBeEmpty();
        (await stranger.PostAsJsonAsync($"{Root}/{mapping.Id}/view", new DynamicMappingRecordsRequest(), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // another tenant sees and transfers only its own moves
        var beta = await _host.OtherTenantAsync(app);
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "B-1")), beta));
        var betaView = await OkAsync<DynamicMappingViewDto>(await beta.PostAsJsonAsync($"{Root}/{mapping.Id}/view", new DynamicMappingRecordsRequest([first.Id, theirs.Id]), Json, Ct));
        betaView.Records.Select(r => r.Id).ShouldBe([theirs.Id]);
        (await OkAsync<DynamicMappingViewDto>(await _host.Admin.PostAsJsonAsync($"{Root}/{mapping.Id}/view", new DynamicMappingRecordsRequest([theirs.Id]), Json, Ct)))
            .Records.ShouldBeEmpty();
        // a transfer names its records: none is no "all"
        (await beta.PostAsJsonAsync($"{Root}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest(), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var job = await OkAsync<DataTransferJobDto>(await beta.PostAsJsonAsync($"{Root}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest([first.Id, theirs.Id]), Json, Ct));
        job.Total.ShouldBe(1);
        await _host.Services.GetRequiredService<UserJobs>().RunAsync(_host.Services);
        (await _host.CountAsync("Leads", beta)).ShouldBe(1);
        (await _host.CountAsync("Leads")).ShouldBe(0);
    }

    [Fact]
    public async Task A_transfer_with_a_key_updates_the_records_of_an_earlier_transfer_instead_of_creating_them_again()
    {
        var (first, _) = await SetsAsync();
        (await _host.Admin.PostAsJsonAsync(Root, new DynamicMappingRequest("x", "Moves", "Leads", Rules, KeyTarget: "Nope"), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var mapping = await OkAsync<DynamicMappingDto>(await _host.Admin.PostAsJsonAsync(Root, new DynamicMappingRequest("Moves as leads", "Moves", "Leads", Rules, "Code"), Json, Ct));
        mapping.KeyTarget.ShouldBe("Code");

        await OkAsync<DataTransferJobDto>(await _host.Admin.PostAsJsonAsync($"{Root}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest([first.Id]), Json, Ct));
        await _host.Services.GetRequiredService<UserJobs>().RunAsync(_host.Services);
        await _host.PutRecordAsync("Moves", first.Id, Values(("Volume", 5)));
        await OkAsync<DataTransferJobDto>(await _host.Admin.PostAsJsonAsync($"{Root}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest([first.Id]), Json, Ct));
        await _host.Services.GetRequiredService<UserJobs>().RunAsync(_host.Services);

        var lead = (await _host.JsonAsync("/odata/Leads")).GetProperty("value").EnumerateArray().ShouldHaveSingleItem();
        (lead.GetProperty("Code").GetString(), lead.GetProperty("Size").GetDecimal()).ShouldBe(("L-M-1", 10m));

        // a user who may read moves but not import leads sees the mapping without the transfer
        var reader = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        (await OkAsync<List<DynamicMappingDto>>(await reader.GetAsync($"{Root}?source=Moves", Ct))).ShouldHaveSingleItem().CanTransfer.ShouldBeFalse();
        (await OkAsync<List<DynamicMappingDto>>(await _host.Admin.GetAsync($"{Root}?source=Moves", Ct))).ShouldHaveSingleItem().CanTransfer.ShouldBeTrue();
    }

    [Fact]
    public async Task Mappings_are_dispatcher_requests_the_assistant_and_mcp_find_with_their_permission_checks()
    {
        await SetsAsync();
        var requests = typeof(Mappings.MappingHandlers).Assembly.GetExportedTypes()
            .Where(t => t.Namespace == typeof(Mappings.MappingHandlers).Namespace && t.Name.EndsWith("Query", StringComparison.Ordinal) | t.Name.EndsWith("Command", StringComparison.Ordinal))
            .ToList();
        requests.Count.ShouldBe(9);
        requests.ShouldAllBe(t => t.IsDefined(typeof(Coworkee.Application.Authorization.RequiresPermissionAttribute), false)
                                  || t.IsDefined(typeof(Coworkee.Application.Messaging.AiToolAttribute), false));

        var reader = await _host.UserAsync(DynamicEntitiesPermissions.View("Move"));
        async Task<Coworkee.Core.Results.Result<T>> SendAsync<T>(Guid user, Coworkee.Application.Messaging.IRequest<Coworkee.Core.Results.Result<T>> request)
        {
            using var actor = Coworkee.Core.Security.CurrentUserScope.Begin(new Coworkee.Core.Security.ImpersonatedUser(user, _setup.TenantId));
            await using var scope = _host.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<Coworkee.Application.Messaging.IDispatcher>().SendAsync(request, Ct);
        }

        (await SendAsync(reader, new Mappings.SaveDynamicMappingCommand(null, new DynamicMappingRequest("x", "Moves", "Leads", Rules)))).Error!.Kind
            .ShouldBe(Coworkee.Core.Results.ErrorKind.Forbidden);
        var saved = await SendAsync(_setup.AdminUserId, new Mappings.SaveDynamicMappingCommand(null, new DynamicMappingRequest("Moves as leads", "Moves", "Leads", Rules)));
        (await SendAsync(reader, new Mappings.ListDynamicMappingsQuery("Moves"))).Value.ShouldHaveSingleItem().Id.ShouldBe(saved.Value.Id);
        (await SendAsync(reader, new Mappings.ViewDynamicMappingQuery(saved.Value.Id))).Value.Records.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Rules_read_referenced_records_through_the_data_filters_of_the_user_and_no_restricted_property_of_them()
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(
            Property(1, "Name", DynamicPropertyType.Text),
            Property(2, "Limit", DynamicPropertyType.Number) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage }));
        await _host.PublishedAsync("Move", "Moves", Definition(Property(1, "Number", DynamicPropertyType.Text), Reference(2, "Customer", "Customer")));
        await _host.PublishedAsync("Lead", "Leads", Definition(
            Property(1, "Code", DynamicPropertyType.Text), Property(2, "Size", DynamicPropertyType.Number), Property(3, "Note", DynamicPropertyType.Text)));
        var open = await _host.RecordAsync("Customers", ("Name", "Open"), ("Limit", 5));
        var secret = await _host.RecordAsync("Customers", ("Name", "Secret"), ("Limit", 7));
        var shown = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Customer", open.Id));
        var behind = await _host.RecordAsync("Moves", ("Number", "M-2"), ("Customer", secret.Id));
        var rule = Coworkee.Contracts.Query.QueryJson.Serialize(new Coworkee.Contracts.Query.QueryGroup
        {
            Children = [new Coworkee.Contracts.Query.QueryRule { Field = "Name", Operator = Coworkee.Contracts.Query.QueryOperator.NotEqual, Value = "Secret" }],
        });
        (await _host.Admin.PutAsJsonAsync("/api/v1/data-filters",
            new Coworkee.Contracts.DataFilters.SaveDataFilterRequest("Customers", Coworkee.Contracts.DataFilters.DataFilterLayer.Tenant, null, rule), Json, Ct)).EnsureSuccessStatusCode();
        var mapping = await SavedAsync(new("Code", "{Number}"), new("Note", "{Customer.Name}"), new("Size", "{Customer.Limit}"));

        var user = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move"), DynamicEntitiesPermissions.View("Customer")));
        var seen = (await OkAsync<DynamicMappingViewDto>(await user.PostAsJsonAsync($"{Root}/{mapping.Id}/view", new DynamicMappingRecordsRequest([shown.Id, behind.Id]), Json, Ct)))
            .Records.ToDictionary(r => r.Id);

        // the customer the data filter hides is no value; the one he sees gives its name, never the limit he may not read
        Text(seen[shown.Id], "Note").ShouldBe("Open");
        seen[behind.Id].Values["Note"].ShouldBeNull();
        seen[shown.Id].Errors.Keys.ShouldBe(["Size"]);
        seen[behind.Id].Values["Size"].ShouldBeNull();
    }

    [Fact]
    public async Task The_ai_suggests_rules_for_the_open_targets_from_names_only_and_wrong_ones_are_dropped()
    {
        await SetsAsync();
        _ai.Answer(new { rules = new[] { new { target = "Code", formula = "{Number}" }, new { target = "Size", formula = "{Nope}" }, new { target = "Other", formula = "1" } } });

        var rules = await OkAsync<List<MappingRule>>(await _host.Admin.PostAsJsonAsync($"{Root}/suggest",
            new DynamicMappingSuggestRequest("Moves", "Leads", [new("Note", "'x'")]), Json, Ct));

        rules.ShouldBe([new MappingRule("Code", "{Number}")]);
        var request = _ai.Requests.ShouldHaveSingleItem();
        request.Input.ShouldContain("Volume");
        request.Input.ShouldNotContain("M-1");
        request.Input.ShouldNotContain("\"Note\"");
    }
}
