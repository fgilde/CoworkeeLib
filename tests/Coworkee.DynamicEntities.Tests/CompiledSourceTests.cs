using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Contracts.Identity;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>
/// A compiled set with references, a collection and an enum (a shipment of a forwarding app) as the source of a mapping into a dynamic set and of
/// an external API binding: the rules follow references by path and read collections with children(...), as the user may read them.
/// </summary>
public sealed class CompiledSourceTests(DynamicApp app) : IAsyncLifetime
{
    private const string Mappings = "/api/v1/dynamic-mappings";
    private const string Apis = "/api/v1/external-apis";
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;
    private WebApplication _api = null!;
    private string _apiUrl = "";
    private readonly ConcurrentQueue<(string Path, string Body)> _calls = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly MappingRule[] ToRecords =
    [
        new("Number", "{Number}"), new("From", "{PortOfLoading.UnLoCode}"), new("To", "{PortOfDischarge.UnLoCode}"), new("Mode", "{Mode}"),
        new("Boxes", "count(children(\"Containers\"))"), new("Weight", "sum(children(\"Containers\").Weight)"),
    ];

    public async ValueTask InitializeAsync()
    {
        var api = WebApplication.CreateSlimBuilder();
        api.WebHost.UseUrls("http://127.0.0.1:0");
        _api = api.Build();
        _api.MapPost("/{**path}", async (HttpRequest request) =>
        {
            using var reader = new StreamReader(request.Body);
            _calls.Enqueue((request.Path.Value!, await reader.ReadToEndAsync()));
            return Results.Text("""{"ok":true}""", "application/json", statusCode: 201);
        });
        await _api.StartAsync();
        _apiUrl = _api.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');

        _setup = await app.SetupAsync();
        _host = await DynamicHost.StartAsync(app, _setup, configure: builder =>
        {
            builder.Configuration["Coworkee:Webhooks:RequireHttps"] = "false";
            builder.Configuration["Coworkee:Webhooks:AllowPrivateNetworks"] = "true";
            builder.Configuration["Coworkee:Webhooks:AllowedPorts:0"] = new Uri(_apiUrl).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            builder.Services.AddSingleton<UserJobs>();
            builder.Services.AddScoped<IBackgroundJobs, UserJobsClient>();
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await _api.DisposeAsync();
    }

    private Task RunJobsAsync() => _host.Services.GetRequiredService<UserJobs>().RunAsync(_host.Services);

    // shipments from Hamburg: to Shanghai with two containers, to a port nobody may see with one, and one without ports or containers
    private Task<List<Guid>> ShipmentsAsync(int more = 0) => _host.InScopeAsync(_setup.TenantId, async services =>
    {
        var db = services.GetRequiredService<CoworkeeDbContext>();
        var hamburg = new Port { UnLoCode = "DEHAM", Name = "Hamburg", TenantId = _setup.TenantId };
        var shanghai = new Port { UnLoCode = "CNSHA", Name = "Shanghai", TenantId = _setup.TenantId };
        var hidden = new Port { UnLoCode = Shipments.HiddenPort, Name = "Secret", TenantId = _setup.TenantId };
        var shipments = new List<Shipment>
        {
            new() { Number = "S-1", Mode = ShipmentMode.Sea, PortOfLoading = hamburg, PortOfDischarge = shanghai, TenantId = _setup.TenantId,
                Containers = [new() { Number = "MSCU1", Weight = 10.5m }, new() { Number = "MSCU2", Weight = 4m }] },
            new() { Number = "S-2", Mode = ShipmentMode.Air, PortOfLoading = hamburg, PortOfDischarge = hidden, TenantId = _setup.TenantId,
                Containers = [new() { Number = "AKE1", Weight = 1m }] },
            new() { Number = "S-3", Mode = ShipmentMode.Road, TenantId = _setup.TenantId },
        };
        shipments.AddRange(Enumerable.Range(0, more).Select(i => new Shipment
        {
            Number = $"B-{i:D4}", Mode = ShipmentMode.Sea, PortOfLoading = hamburg, PortOfDischarge = shanghai, TenantId = _setup.TenantId,
            Containers = [new() { Number = $"C{i}a", Weight = 1m }, new() { Number = $"C{i}b", Weight = 2m }],
        }));
        db.AddRange(shipments);
        await db.SaveChangesAsync(Ct);
        return shipments.Select(s => s.Id).ToList();
    });

    private Task PublishRecordsAsync() => _host.PublishedAsync("ShipmentRecord", "ShipmentRecords", Definition(
        Property(1, "Number", DynamicPropertyType.Text),
        Property(2, "From", DynamicPropertyType.Text),
        Property(3, "To", DynamicPropertyType.Text),
        Property(4, "Mode", DynamicPropertyType.Text),
        Property(5, "Boxes", DynamicPropertyType.Number),
        Property(6, "Weight", DynamicPropertyType.Number)));

    private async Task<ExternalApiBindingDto> BindingAsync(string set, ExternalApiBodyMode mode, params MappingRule[] rules)
    {
        var connection = await OkAsync<ExternalApiConnectionDto>(await _host.Admin.PostAsJsonAsync($"{Apis}/connections",
            new ExternalApiConnectionRequest("carrier" + Guid.NewGuid().ToString("N")[..6], "Carrier", _apiUrl, null, ExternalApiAuth.None), Json, Ct));
        var operation = await OkAsync<ExternalApiOperationDto>(await _host.Admin.PostAsJsonAsync($"{Apis}/operations",
            new ExternalApiOperationRequest(connection.Id, "book", "Book", "POST", "/bookings", [], mode, ItemsPath: mode == ExternalApiBodyMode.Object ? "items" : null), Json, Ct));
        return await OkAsync<ExternalApiBindingDto>(await _host.Admin.PostAsJsonAsync($"{Apis}/bindings",
            new ExternalApiBindingRequest(operation.Id, set, "Book " + set, rules), Json, Ct));
    }

    [Fact]
    public async Task Shipments_map_to_a_dynamic_set_with_ports_containers_and_mode_are_transferred_and_then_sent_to_an_api()
    {
        var ids = await ShipmentsAsync();
        await PublishRecordsAsync();

        // the editor offers the references and the collection next to the plain members
        var fields = await OkAsync<DynamicMappingFieldsDto>(await _host.Admin.GetAsync($"{Mappings}/fields?source=Shipments&target=ShipmentRecords", Ct));
        fields.Source.ShouldContain("PortOfLoading");
        fields.Source.ShouldContain("Containers");
        fields.Source.ShouldContain("Mode");
        fields.Fields!.ShouldContain(new FormulaFieldDto("PortOfLoading", "Port", FormulaFieldKind.Reference));
        fields.Fields!.ShouldContain(new FormulaFieldDto("PortOfLoading.UnLoCode", "Text"));
        fields.Fields!.ShouldContain(new FormulaFieldDto("Containers", "ShipmentContainer", FormulaFieldKind.Collection));
        fields.Fields!.ShouldContain(new FormulaFieldDto("Containers.Weight", "Number"));
        fields.Fields!.ShouldContain(new FormulaFieldDto("Mode", "Choice"));

        var preview = await OkAsync<List<DynamicMappedRecordDto>>(await _host.Admin.PostAsJsonAsync($"{Mappings}/preview", new DynamicMappingPreviewRequest("Shipments", ToRecords), Json, Ct));
        preview.ShouldAllBe(r => r.Errors.Count == 0);
        var first = preview.Single(r => r.Id == ids[0]);
        (Text(first, "From"), Text(first, "To"), Text(first, "Mode"), Number(first, "Boxes"), Number(first, "Weight")).ShouldBe(("DEHAM", "CNSHA", "Sea", 2m, 14.5m));
        // the port the row filter hides is no value; no ports and no containers are none
        var second = preview.Single(r => r.Id == ids[1]);
        (Text(second, "From"), second.Values["To"], Text(second, "Mode"), Number(second, "Boxes")).ShouldBe(("DEHAM", null, "Air", 1m));
        var third = preview.Single(r => r.Id == ids[2]);
        (third.Values["From"], Number(third, "Boxes"), Number(third, "Weight")).ShouldBe((null, 0m, 0m));

        var mapping = await OkAsync<DynamicMappingDto>(await _host.Admin.PostAsJsonAsync(Mappings,
            new DynamicMappingRequest("Shipments as records", "Shipments", "ShipmentRecords", ToRecords, KeyTarget: "Number"), Json, Ct));
        await OkAsync<DataTransferJobDto>(await _host.Admin.PostAsJsonAsync($"{Mappings}/{mapping.Id}/transfer", new DynamicMappingRecordsRequest(ids), Json, Ct));
        await RunJobsAsync();
        var records = (await _host.JsonAsync("/odata/ShipmentRecords?$orderby=Number")).GetProperty("value").EnumerateArray().ToList();
        records.Select(r => (r.GetProperty("Number").GetString(), r.GetProperty("From").GetString(), r.GetProperty("Boxes").GetDecimal()))
            .ShouldBe([("S-1", "DEHAM", 2m), ("S-2", "DEHAM", 1m), ("S-3", null, 0m)]);

        // the dynamic records go on to the carrier's API, one call per record
        var binding = await BindingAsync("ShipmentRecords", ExternalApiBodyMode.PerRecord,
            new("body.reference", "{Number}"), new("body.route", "{From} & '-' & {To}"), new("body.mode", "lower({Mode})"), new("body.kg", "{Weight}"));
        var sent = await OkAsync<List<ExternalApiJobDto>>(await _host.Admin.PostAsJsonAsync($"{Apis}/bindings/{binding.Id}/send",
            records.Take(1).Select(r => r.GetProperty("Id").GetGuid()).ToArray(), Json, Ct));
        sent.ShouldHaveSingleItem();
        await RunJobsAsync();
        var call = _calls.ShouldHaveSingleItem();
        call.Path.ShouldBe("/bookings");
        var body = JsonDocument.Parse(call.Body).RootElement;
        (body.GetProperty("reference").GetString(), body.GetProperty("route").GetString(), body.GetProperty("mode").GetString(), body.GetProperty("kg").GetDecimal())
            .ShouldBe(("S-1", "DEHAM-CNSHA", "sea", 14.5m));
    }

    [Fact]
    public async Task A_binding_on_the_compiled_set_sends_a_large_selection_with_ports_and_containers_in_one_call()
    {
        var ids = await ShipmentsAsync(more: 300);
        var binding = await BindingAsync("Shipments", ExternalApiBodyMode.Object,
            new("body.number", "{Number}"), new("body.pol", "{PortOfLoading.UnLoCode}"), new("body.polName", "{PortOfLoading.Name}"), new("body.pod", "{PortOfDischarge.UnLoCode}"),
            new("body.mode", "{Mode}"), new("body.containers", "count(children(\"Containers\"))"), new("body.weight", "sum(children(\"Containers\").Weight)"));

        var sent = await OkAsync<List<ExternalApiJobDto>>(await _host.Admin.PostAsJsonAsync($"{Apis}/bindings/{binding.Id}/send", ids.ToArray(), Json, Ct));
        sent.ShouldHaveSingleItem().RecordIds.Count.ShouldBe(303);
        await RunJobsAsync();

        var items = JsonDocument.Parse(_calls.ShouldHaveSingleItem().Body).RootElement.GetProperty("items").EnumerateArray().ToList();
        items.Count.ShouldBe(303);
        var one = items.Single(i => i.GetProperty("number").GetString() == "S-1");
        (one.GetProperty("pol").GetString(), one.GetProperty("polName").GetString(), one.GetProperty("pod").GetString(), one.GetProperty("mode").GetString(),
            one.GetProperty("containers").GetDecimal(), one.GetProperty("weight").GetDecimal()).ShouldBe(("DEHAM", "Hamburg", "CNSHA", "Sea", 2m, 14.5m));
        items.Single(i => i.GetProperty("number").GetString() == "S-2").GetProperty("pod").ValueKind.ShouldBe(JsonValueKind.Null);
        items.Where(i => i.GetProperty("number").GetString()!.StartsWith("B-", StringComparison.Ordinal)).ShouldAllBe(i => i.GetProperty("weight").GetDecimal() == 3m);
    }

    [Fact]
    public async Task Ports_a_user_may_not_read_are_no_value_of_his_rules_and_a_path_must_end_at_a_value()
    {
        var ids = await ShipmentsAsync();
        await PublishRecordsAsync();
        var reader = _host.As(await _host.UserAsync(Shipments.View, DynamicEntitiesPermissions.Mappings.Manage));

        var fields = await OkAsync<DynamicMappingFieldsDto>(await reader.GetAsync($"{Mappings}/fields?source=Shipments&target=ShipmentRecords", Ct));
        fields.Source.ShouldNotContain("PortOfLoading");
        fields.Source.ShouldContain("Containers");
        fields.Fields!.ShouldNotContain(f => f.Path == "PortOfLoading" || f.Path.StartsWith("PortOfLoading.", StringComparison.Ordinal));
        fields.Fields!.ShouldContain(new FormulaFieldDto("Containers.Weight", "Number"));
        (await reader.PostAsJsonAsync(Mappings, new DynamicMappingRequest("x", "Shipments", "ShipmentRecords", [new("From", "{PortOfLoading.UnLoCode}")]), Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // rules an administrator wrote: for this user the ports cannot be read
        var preview = await OkAsync<List<DynamicMappedRecordDto>>(await reader.PostAsJsonAsync($"{Mappings}/preview",
            new DynamicMappingPreviewRequest("Shipments", [new("Number", "{Number}"), new("From", "{PortOfLoading.UnLoCode}")]), Json, Ct));
        var first = preview.Single(r => r.Id == ids[0]);
        Text(first, "Number").ShouldBe("S-1");
        first.Errors["From"].ShouldContain("cannot be read");

        var wrong = await OkAsync<List<DynamicMappedRecordDto>>(await _host.Admin.PostAsJsonAsync($"{Mappings}/preview", new DynamicMappingPreviewRequest("Shipments",
            [new("From", "{PortOfLoading}"), new("To", "{Containers.Number}"), new("Number", "{PortOfLoading.Nope}")]), Json, Ct));
        var errors = wrong.Single(r => r.Id == ids[0]).Errors;
        errors["From"].ShouldContain("is a record, no value");
        errors["To"].ShouldContain("children(\"Containers\")");
        errors["Number"].ShouldContain("cannot be read");
    }

    private static string? Text(DynamicMappedRecordDto record, string target) => record.Values[target] is JsonElement { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    private static decimal Number(DynamicMappedRecordDto record, string target) => ((JsonElement)record.Values[target]!).GetDecimal();
}
