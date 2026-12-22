using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Features;
using Coworkee.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.ExternalApis.Tests;

public sealed class ExternalApiTests(ExternalApisApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private const string Base = "/api/v1/external-apis";

    [Fact]
    public async Task A_connection_keeps_its_secret_protected_never_answers_it_and_only_managers_see_it()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.Bearer, Secret: "s3cret-token"));

        connection.HasSecret.ShouldBeTrue();
        (await Admin.GetStringAsync($"{Base}/connections", Ct)).ShouldNotContain("s3cret-token");
        var stored = await app.WithDbAsync(null, _setup.TenantId, db => db.Set<ExternalApiConnection>().IgnoreQueryFilters().SingleAsync(Ct));
        stored.ProtectedSecret.ShouldNotBeNull().ShouldNotContain("s3cret-token");

        // null keeps the secret, "" removes it (and a bearer sign-in needs one)
        var kept = await ReadAsync<ExternalApiConnectionDto>(await Admin.PutAsJsonAsync($"{Base}/connections/{connection.Id}",
            new ExternalApiConnectionRequest("shop", "Shop 2", app.ApiUrl, null, ExternalApiAuth.Bearer), Ct));
        kept.HasSecret.ShouldBeTrue();
        (await Admin.PutAsJsonAsync($"{Base}/connections/{connection.Id}", new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.Bearer, Secret: ""), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var sender = app.As(await CreateUserAsync("sender@acme.test", ExternalApiPermissions.Send, GadgetPermissions.View), _setup.TenantId);
        (await sender.GetAsync($"{Base}/connections", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sender.PostAsJsonAsync($"{Base}/connections", new ExternalApiConnectionRequest("x", "X", app.ApiUrl, null, ExternalApiAuth.None), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var (other, otherAdmin) = await CreateTenantAsync("beta");
        (await ReadAsync<List<ExternalApiConnectionDto>>(await app.As(otherAdmin, other).GetAsync($"{Base}/connections", Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_secret_never_follows_a_new_address_or_sign_in_without_being_entered_again()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.Bearer, Secret: "s3cret"));
        Task<HttpResponseMessage> PutAsync(ExternalApiConnectionRequest request) => Admin.PutAsJsonAsync($"{Base}/connections/{connection.Id}", request, Ct);

        foreach (var moved in new[]
        {
            new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl + "/other", null, ExternalApiAuth.Bearer),
            new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.ApiKey, AuthName: "X-Key"),
            new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.Basic, AuthName: "ada"),
        })
        {
            var refused = await PutAsync(moved);
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("enter the secret again");
        }

        // without a sign-in the secret is dropped with the move; entered again it follows the new address
        (await ReadAsync<ExternalApiConnectionDto>(await PutAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl + "/v2", null, ExternalApiAuth.None)))).HasSecret.ShouldBeFalse();
        (await ReadAsync<ExternalApiConnectionDto>(await PutAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.Bearer, Secret: "n3w"))))
            .HasSecret.ShouldBeTrue();
        // the title alone keeps it
        (await ReadAsync<ExternalApiConnectionDto>(await PutAsync(new ExternalApiConnectionRequest("shop", "Shop 2", app.ApiUrl, null, ExternalApiAuth.Bearer)))).HasSecret.ShouldBeTrue();
    }

    [Fact]
    public async Task A_base_address_passes_the_url_guard_and_names_only_settings_that_are_no_secrets()
    {
        async Task<HttpStatusCode> SaveAsync(string? baseUrl, string? service = null) =>
            (await Admin.PostAsJsonAsync($"{Base}/connections", new ExternalApiConnectionRequest("k" + Guid.NewGuid().ToString("N")[..8], "T", baseUrl, service, ExternalApiAuth.None), Ct)).StatusCode;

        (await SaveAsync("http://127.0.0.1:1/")).ShouldBe(HttpStatusCode.BadRequest);
        (await SaveAsync("file:///etc/passwd")).ShouldBe(HttpStatusCode.BadRequest);
        (await SaveAsync(null)).ShouldBe(HttpStatusCode.BadRequest);
        (await SaveAsync("https://{setting:Nope}/api")).ShouldBe(HttpStatusCode.BadRequest);
        (await SaveAsync(null, "nope")).ShouldBe(HttpStatusCode.BadRequest);
        (await SaveAsync(app.ApiUrl + "/v1")).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_base_address_takes_a_constant_when_no_setting_has_the_name_and_names_what_it_does_not_know()
    {
        async Task<HttpResponseMessage> SaveAsync(string baseUrl) =>
            await Admin.PostAsJsonAsync($"{Base}/connections", new ExternalApiConnectionRequest("k" + Guid.NewGuid().ToString("N")[..8], "T", baseUrl, null, ExternalApiAuth.None), Ct);

        var unknown = await SaveAsync("{{NOPE_URL}}/v1");
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await unknown.Content.ReadAsStringAsync(Ct)).ShouldContain("There is no setting or constant 'NOPE_URL'.");

        // the constant fills the address of the import; the setting Test.ApiUrl wins over the constant of that name (which points nowhere)
        var connection = await ReadAsync<ExternalApiConnectionDto>(await SaveAsync("{{" + TestConstants.ApiUrl + "}}/v1"));
        var answer = app.Answer;
        app.Answer = call => call.Url.EndsWith("/openapi.json", StringComparison.Ordinal) ? (200, OpenApi3) : (404, "{}");
        try
        {
            app.Calls.Clear();
            (await ReadAsync<ExternalApiImportResultDto>(await Admin.PostAsJsonAsync($"{Base}/operations/import",
                new ExternalApiImportRequest(connection.Id, null, "/openapi.json"), Ct))).Added.ShouldBe(2);
            (await ReadAsync<ExternalApiImportResultDto>(await Admin.PostAsJsonAsync($"{Base}/operations/import",
                new ExternalApiImportRequest(connection.Id, null, "{{Test.ApiUrl}}/v1/openapi.json"), Ct))).Updated.ShouldBe(2);
            app.Calls.Select(c => c.Url).ShouldBe(["/v1/openapi.json", "/v1/openapi.json"]);

            // a constant without a value today: saved, but nothing is fetched
            var expired = await ReadAsync<ExternalApiConnectionDto>(await SaveAsync("{{" + TestConstants.Expired + "}}/v1"));
            var refused = await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(expired.Id, null, "/openapi.json"), Ct);
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain($"The constant '{TestConstants.Expired}' has no value today.");
        }
        finally
        {
            app.Answer = answer;
        }
    }

    [Fact]
    public async Task Import_reads_openapi_3_and_swagger_2_and_a_second_import_updates_by_key_keeping_the_status_settings()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.None));
        var result = await ReadAsync<ExternalApiImportResultDto>(await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, OpenApi3), Ct));

        result.Added.ShouldBe(2);
        var operations = await ReadAsync<List<ExternalApiOperationDto>>(await Admin.GetAsync($"{Base}/operations?connectionId={connection.Id}", Ct));
        var create = operations.Single(o => o.Key == "createOrder");
        create.FullKey.ShouldBe("shop.createOrder");
        create.Method.ShouldBe("POST");
        create.Path.ShouldBe("/shops/{shop}/orders");
        create.Parameters.Select(p => (p.Name, p.In, p.Required)).ShouldBe(
            [("shop", ExternalApiParameterLocation.Path, true), ("dryRun", ExternalApiParameterLocation.Query, false), ("X-Tenant", ExternalApiParameterLocation.Header, true)],
            ignoreOrder: true);
        create.BodyMode.ShouldBe(ExternalApiBodyMode.PerRecord);
        create.BodyFields.ShouldBe(["number", "total"]);
        operations.Single(o => o.Key == "importOrders").BodyMode.ShouldBe(ExternalApiBodyMode.Array);

        // the admin's status questions, idempotency key and fixed parameter values stay through a second import
        var poll = create with
        {
            ResponseMode = ExternalApiResponseMode.Poll, ResultIdPath = "id", StatusPath = "/status/{id}", StatusField = "state", DoneValues = ["done"], IdempotencyKey = true,
            Parameters = [.. create.Parameters.Select(p => p.Name == "X-Tenant" ? p with { Value = "acme" } : p)],
        };
        (await Admin.PutAsJsonAsync($"{Base}/operations/{create.Id}", Request(poll), Ct)).EnsureSuccessStatusCode();
        var again = await ReadAsync<ExternalApiImportResultDto>(await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, OpenApi3), Ct));
        (again.Added, again.Updated).ShouldBe((0, 2));
        var reimported = (await ReadAsync<List<ExternalApiOperationDto>>(await Admin.GetAsync($"{Base}/operations", Ct))).Single(o => o.Key == "createOrder");
        (reimported.StatusPath, reimported.IdempotencyKey, reimported.Parameters.Single(p => p.Name == "X-Tenant").Value).ShouldBe(("/status/{id}", true, "acme"));

        var swagger = await ReadAsync<ExternalApiImportResultDto>(await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, Swagger2), Ct));
        swagger.Keys.ShouldBe(["getPet"]);
        (await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, "{ not json"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Import_reads_a_yaml_document_like_its_json()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.None));

        var result = await ReadAsync<ExternalApiImportResultDto>(await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, OpenApi3Yaml), Ct));

        result.Keys.ShouldBe(["createOrder", "importOrders"], ignoreOrder: true);
        var create = (await ReadAsync<List<ExternalApiOperationDto>>(await Admin.GetAsync($"{Base}/operations?connectionId={connection.Id}", Ct))).Single(o => o.Key == "createOrder");
        (create.Method, create.Path, create.BodyMode).ShouldBe(("POST", "/shops/{shop}/orders", ExternalApiBodyMode.PerRecord));
        create.Parameters.Select(p => (p.Name, p.In, p.Required)).ShouldBe(
            [("shop", ExternalApiParameterLocation.Path, true), ("dryRun", ExternalApiParameterLocation.Query, false), ("X-Tenant", ExternalApiParameterLocation.Header, true)],
            ignoreOrder: true);
        create.BodyFields.ShouldBe(["number", "total"]);
        (await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, "openapi: [3\n  paths: {"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, "just: text"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Import_fetches_the_document_on_the_server_with_settings_below_the_base_address_and_signs_in_only_at_the_connections_host()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("ofd", "OFD", app.ApiUrl + "/v1", null, ExternalApiAuth.Bearer, Secret: "s3cret"));
        var answer = app.Answer;
        app.Answer = call => call.Url.EndsWith("/swagger.yaml", StringComparison.Ordinal) ? (200, OpenApi3Yaml)
            : call.Url.EndsWith("/huge.json", StringComparison.Ordinal) ? (200, new string(' ', 5_000_001))
            : call.Url.EndsWith("/openapi.json", StringComparison.Ordinal) ? (200, OpenApi3)
            : (404, "{}");
        try
        {
            async Task<HttpResponseMessage> ImportAsync(string url, bool withAuth = false) =>
                await Admin.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, null, url, withAuth), Ct);

            // a setting written as other tools write it, no sign-in: the secret stays at home
            app.Calls.Clear();
            (await ReadAsync<ExternalApiImportResultDto>(await ImportAsync("{{Test.ApiUrl}}/API/swagger.yaml"))).Added.ShouldBe(2);
            var plain = app.Calls.Single();
            plain.Url.ShouldBe("/API/swagger.yaml");
            plain.Headers.ShouldNotContainKey("authorization");

            // a path is taken below the connection's base address; with its sign-in
            app.Calls.Clear();
            (await ReadAsync<ExternalApiImportResultDto>(await ImportAsync("/openapi.json", withAuth: true))).Updated.ShouldBe(2);
            var signed = app.Calls.Single();
            signed.Url.ShouldBe("/v1/openapi.json");
            signed.Headers["authorization"].ShouldBe("Bearer s3cret");
            (await ReadAsync<ExternalApiImportResultDto>(await ImportAsync("{setting:Test.ApiUrl}/v1/openapi.json", withAuth: true))).Updated.ShouldBe(2);

            app.Calls.Clear();
            // the sign-in never goes to another host, unknown settings and answers that are no document are refused
            (await ImportAsync("http://localhost:1/openapi.json", withAuth: true)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await ImportAsync("{{Nope}}/openapi.json")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await ImportAsync("/missing.json")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await ImportAsync("ftp://example.com/openapi.json")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            var huge = await ImportAsync("/huge.json");
            huge.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await huge.Content.ReadAsStringAsync(Ct)).ShouldContain("larger than 5 million characters");
            app.Calls.Select(c => c.Url).ShouldBe(["/v1/missing.json", "/v1/huge.json"]);

            // the URL guard of outgoing calls: with private networks off nothing leaves
            app.Calls.Clear();
            app.Policy.AllowPrivateNetworks = false;
            try
            {
                (await ImportAsync("/openapi.json")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
                (await ImportAsync("http://169.254.169.254/latest/meta-data")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
                app.Calls.ShouldBeEmpty();
            }
            finally
            {
                app.Policy.AllowPrivateNetworks = true;
            }

            // only managers import, also from an address
            var sender = app.As(await CreateUserAsync("sender@acme.test", ExternalApiPermissions.Send), _setup.TenantId);
            (await sender.PostAsJsonAsync($"{Base}/operations/import", new ExternalApiImportRequest(connection.Id, null, "/openapi.json"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            app.Calls.ShouldBeEmpty();
        }
        finally
        {
            app.Answer = answer;
        }
    }

    [Fact]
    public async Task A_binding_sends_each_selected_record_with_its_values_in_path_query_header_and_body_and_logs_without_the_secret()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var lamp = await AddGadgetAsync("Lamp", 12.5m);
        var desk = await AddGadgetAsync("Desk", 80m);
        await AddGadgetAsync("Chair", 5m);
        app.Answer = call => (201, $$"""{"id":"o-{{call.Url.Split('/', '?')[2]}}"}""");

        var jobs = await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp, desk }, Ct));
        jobs.Count.ShouldBe(2);
        jobs.ShouldAllBe(j => j.Status == ExternalApiJobStatus.Queued);
        await app.SettleAsync();

        var calls = app.Calls.OrderBy(c => c.Url, StringComparer.Ordinal).ToList();
        calls.Select(c => (c.Method, c.Url)).ShouldBe([("POST", "/orders/DESK?rush=true"), ("POST", "/orders/LAMP?rush=true")]);
        calls.ShouldAllBe(c => c.Headers["authorization"] == "Bearer s3cret" && c.Headers["x-channel"] == "web");
        // the number as the database gives it (12.50 from SQL Server's decimal)
        var order = JsonDocument.Parse(calls[1].Body).RootElement.GetProperty("order");
        (order.GetProperty("name").GetString(), order.GetProperty("total").GetDecimal(), order.EnumerateObject().Count()).ShouldBe(("Lamp", 12.5m, 2));

        var job = await ReadAsync<ExternalApiJobDetailDto>(await Admin.GetAsync($"{Base}/jobs/{jobs.Single(j => j.RecordIds.Contains(lamp)).Id}", Ct));
        job.Job.Status.ShouldBe(ExternalApiJobStatus.Succeeded);
        job.Job.ResponseStatus.ShouldBe(201);
        job.Result.ShouldBe("""{"id":"o-LAMP"}""");
        job.Calls.Single().Request.ShouldContain("Authorization: ***");
        job.Calls.Single().Request.ShouldNotContain("s3cret");
    }

    [Fact]
    public async Task An_object_body_takes_all_records_in_one_call_and_the_server_asks_for_the_status_until_done()
    {
        var (binding, operation) = await OrderBindingAsync(ExternalApiBodyMode.Object, op => op with
        {
            ItemsPath = "data.items", ResponseMode = ExternalApiResponseMode.Poll, ResultIdPath = "ticket.id", StatusPath = "/status/{id}", StatusField = "state",
            DoneValues = ["done"], FailedValues = ["rejected"],
        });
        var lamp = await AddGadgetAsync("Lamp", 1m);
        var desk = await AddGadgetAsync("Desk", 2m);
        var states = new Queue<string>(["running", "running", "done"]);
        app.Answer = call => call.Url.StartsWith("/status/", StringComparison.Ordinal) ? (200, $$"""{"state":"{{states.Dequeue()}}"}""") : (202, """{"ticket":{"id":"T 1"}}""");

        var job = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp, desk }, Ct))).Single();
        await app.SettleAsync();
        (await JobAsync(job.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Waiting);
        var body = JsonDocument.Parse(app.Calls.Single().Body).RootElement;
        body.GetProperty("data").GetProperty("items").GetArrayLength().ShouldBe(2);

        for (var i = 0; i < 3; i++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(10));
            await app.SettleAsync();
        }

        var done = await JobAsync(job.Id);
        done.Job.Status.ShouldBe(ExternalApiJobStatus.Succeeded);
        done.Job.ResultId.ShouldBe("T 1");
        done.Calls.Select(c => c.Kind).ShouldBe(["send", "status", "status", "status"]);
        // sent escaped, the fake API reads it decoded
        app.Calls.Last().Url.ShouldBe("/status/T 1");
        app.Jobs.Delays.Skip(1).ShouldBe([TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(40)]);
        operation.FullKey.ShouldBe("shop.order");
    }

    [Fact]
    public async Task A_failure_on_the_way_is_tried_again_with_back_off_a_refusal_fails_at_once_and_a_failed_job_can_be_sent_again()
    {
        // a POST is repeated only with the idempotency key
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord, op => op with { IdempotencyKey = true });
        var lamp = await AddGadgetAsync("Lamp", 1m);
        app.Answer = _ => (503, """{"error":"busy"}""");

        var job = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        (await JobAsync(job.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Queued);
        for (var i = 0; i < 2; i++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(5));
            await app.SettleAsync();
        }

        var failed = await JobAsync(job.Id);
        failed.Job.Status.ShouldBe(ExternalApiJobStatus.Failed);
        failed.Job.Attempts.ShouldBe(3);
        failed.Job.Error.ShouldBe("The endpoint answered 503.");
        app.Calls.Select(c => c.Headers["idempotency-key"]).Distinct().ShouldBe([job.Id.ToString()]);
        app.Jobs.Delays.ShouldBe([TimeSpan.Zero, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)]);
        failed.CanExplain.ShouldBeFalse();
        (await Admin.PostAsync($"{Base}/jobs/{job.Id}/explain", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        app.Answer = _ => (422, """{"error":"number taken"}""");
        (await Admin.PostAsync($"{Base}/jobs/{job.Id}/retry", null, Ct)).EnsureSuccessStatusCode();
        await app.SettleAsync();
        var refused = await JobAsync(job.Id);
        (refused.Job.Status, refused.Job.Attempts, refused.Result).ShouldBe((ExternalApiJobStatus.Failed, 1, """{"error":"number taken"}"""));
        (await Admin.PostAsync($"{Base}/jobs/{job.Id}/retry", null, Ct)).EnsureSuccessStatusCode();
        (await Admin.PostAsync($"{Base}/jobs/{job.Id}/retry", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Sending_needs_the_send_permission_and_read_on_the_set_and_a_user_follows_only_his_own_jobs()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var lamp = await AddGadgetAsync("Lamp", 1m);
        var secret = await AddGadgetAsync("secret", 1m);
        var sender = app.As(await CreateUserAsync("sender@acme.test", ExternalApiPermissions.Send, GadgetPermissions.View, GadgetPermissions.Prices), _setup.TenantId);
        var other = app.As(await CreateUserAsync("other@acme.test", ExternalApiPermissions.Send, GadgetPermissions.View, GadgetPermissions.Prices), _setup.TenantId);
        var blind = app.As(await CreateUserAsync("blind@acme.test", ExternalApiPermissions.Send), _setup.TenantId);
        var reader = app.As(await CreateUserAsync("reader@acme.test", GadgetPermissions.View), _setup.TenantId);

        (await ReadAsync<List<ExternalApiOfferDto>>(await sender.GetAsync($"{Base}/offers/Gadgets", Ct))).Single().Title.ShouldBe("Order");
        (await ReadAsync<List<ExternalApiOfferDto>>(await blind.GetAsync($"{Base}/offers/Gadgets", Ct))).ShouldBeEmpty();
        (await reader.GetAsync($"{Base}/offers/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await reader.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await blind.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // a row the user does not see is not sent, nor is anything else of the send
        (await sender.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp, secret }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await sender.GetAsync($"{Base}/bindings", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var job = (await ReadAsync<List<ExternalApiJobDto>>(await sender.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        (await ReadAsync<List<ExternalApiJobDto>>(await sender.GetAsync($"{Base}/jobs?recordId={lamp}", Ct))).Single().Id.ShouldBe(job.Id);
        (await ReadAsync<List<ExternalApiJobDto>>(await other.GetAsync($"{Base}/jobs", Ct))).ShouldBeEmpty();
        (await other.GetAsync($"{Base}/jobs/{job.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.PostAsync($"{Base}/jobs/{job.Id}/retry", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReadAsync<List<ExternalApiJobDto>>(await Admin.GetAsync($"{Base}/jobs", Ct))).Single().CreatedBy.ShouldNotBe(_setup.AdminUserId);

        var (tenant, tenantAdmin) = await CreateTenantAsync("beta");
        var stranger = app.As(tenantAdmin, tenant);
        (await ReadAsync<List<ExternalApiJobDto>>(await stranger.GetAsync($"{Base}/jobs", Ct))).ShouldBeEmpty();
        (await stranger.GetAsync($"{Base}/jobs/{job.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await stranger.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_rule_reads_only_what_the_user_may_read_of_the_record()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.None));
        var operation = await OperationAsync(new ExternalApiOperationRequest(connection.Id, "price", "Price", "POST", "/prices", [], ExternalApiBodyMode.PerRecord));
        var binding = await ReadAsync<ExternalApiBindingDto>(await Admin.PostAsJsonAsync($"{Base}/bindings",
            new ExternalApiBindingRequest(operation.Id, "Gadgets", "Price", [new MappingRule("body.price", "{Price}")]), Ct));
        var lamp = await AddGadgetAsync("Lamp", 7m);
        var cheap = app.As(await CreateUserAsync("cheap@acme.test", ExternalApiPermissions.Send, GadgetPermissions.View), _setup.TenantId);

        (await cheap.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        app.Jobs.Pending.ShouldBe(0);
    }

    [Fact]
    public async Task The_bindings_of_every_tenant_name_the_set_they_send_so_it_is_not_deleted_for_good()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var (tenant, admin) = await CreateTenantAsync("beta");

        var uses = await app.InScopeAsync(admin, tenant, services =>
            services.GetServices<Coworkee.OData.IEntitySetUsage>().Single().UsesAsync("Gadgets", Ct));

        uses.ShouldBe([new Coworkee.OData.EntitySetUse("api-binding", binding.Title)]);
        (await app.InScopeAsync(admin, tenant, services => services.GetServices<Coworkee.OData.IEntitySetUsage>().Single().UsesAsync("Widgets", Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Code_sends_objects_to_an_operation_by_its_key_with_an_api_key_in_the_query_masked_in_the_log()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.ApiKey, "api_key", ExternalApiKeyLocation.Query, Secret: "k3y"));
        await OperationAsync(new ExternalApiOperationRequest(connection.Id, "note", "Note", "PUT", "/notes/{id}", [new ExternalApiParameter("id", ExternalApiParameterLocation.Path)],
            ExternalApiBodyMode.PerRecord));
        var sender = await CreateUserAsync("code@acme.test", ExternalApiPermissions.Send);

        var sent = await app.InScopeAsync(sender, _setup.TenantId, services =>
            services.GetRequiredService<IExternalApis>().SendAsync("shop.note", [new { Id = 7, Text = "Hello" }], Ct));
        sent.IsSuccess.ShouldBeTrue();
        await app.SettleAsync();

        var call = app.Calls.Single();
        (call.Method, call.Url).ShouldBe(("PUT", "/notes/7?api_key=k3y"));
        call.Body.ShouldBe("""{"id":7,"text":"Hello"}""");
        var log = (await JobAsync(sent.Value.Single().Id)).Calls.Single().Request;
        log.ShouldContain("api_key=***");
        log.ShouldNotContain("k3y");
        (await app.InScopeAsync(await CreateUserAsync("none@acme.test"), _setup.TenantId, services =>
            services.GetRequiredService<IExternalApis>().SendAsync("shop.note", [new { Id = 7 }], Ct))).Error!.Kind.ShouldBe(Core.Results.ErrorKind.Forbidden);
        (await app.InScopeAsync(sender, _setup.TenantId, services =>
            services.GetRequiredService<IExternalApis>().SendAsync("shop.nope", [new { Id = 7 }], Ct))).Error!.Kind.ShouldBe(Core.Results.ErrorKind.NotFound);
    }

    [Fact]
    public async Task OAuth_client_credentials_fetch_a_token_once_and_a_follow_up_reads_the_result_id_of_the_job()
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("tax", "Tax office", app.ApiUrl, null, ExternalApiAuth.OAuthClientCredentials, "client-1",
            TokenUrl: app.ApiUrl + "/token", Scope: "submit", Secret: "cl1ent"));
        var submit = await OperationAsync(new ExternalApiOperationRequest(connection.Id, "submit", "Submit", "POST", "/submissions", [], ExternalApiBodyMode.PerRecord));
        var pdf = await OperationAsync(new ExternalApiOperationRequest(connection.Id, "pdf", "Receipt", "GET", "/submissions/{id}/pdf", [new ExternalApiParameter("id", ExternalApiParameterLocation.Path)],
            ExternalApiBodyMode.None, FollowUpOf: submit.Id));
        app.Answer = call => call.Url switch
        {
            "/token" => (200, """{"access_token":"tok-1","expires_in":3600}"""),
            "/submissions" => (200, """{"id":"S-9"}"""),
            _ => (200, """{"pdf":"..."}"""),
        };
        var sender = await CreateUserAsync("tax@acme.test", ExternalApiPermissions.Send);

        var first = await app.InScopeAsync(sender, _setup.TenantId, s => s.GetRequiredService<IExternalApis>().SendAsync("tax.submit", [new { year = 2026 }, new { year = 2025 }], Ct));
        await app.SettleAsync();

        app.Calls.Count(c => c.Url == "/token").ShouldBe(1);
        app.Calls.Single(c => c.Url == "/token").Body.ShouldContain("client_id=client-1");
        app.Calls.Where(c => c.Url == "/submissions").ShouldAllBe(c => c.Headers["authorization"] == "Bearer tok-1");
        var client = app.As(sender, _setup.TenantId);
        var job = await ReadAsync<ExternalApiJobDetailDto>(await client.GetAsync($"{Base}/jobs/{first.Value[0].Id}", Ct));
        job.Job.ResultId.ShouldBeNull();
        job.FollowUps.Single().Id.ShouldBe(pdf.Id);

        var next = await ReadAsync<List<ExternalApiJobDto>>(await client.PostAsync($"{Base}/jobs/{job.Job.Id}/follow-up/{pdf.Id}", null, Ct));
        await app.SettleAsync();
        app.Calls.Last().Url.ShouldBe("/submissions/S-9/pdf");
        (await JobAsync(next.Single().Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Succeeded);

        // a token revoked early: the 401 drops it, Send again fetches a new one
        var revoked = true;
        app.Answer = call => call.Url switch
        {
            "/token" => (200, """{"access_token":"tok-2","expires_in":3600.0}"""),
            "/submissions" when revoked => (401, "{}"),
            _ => (200, """{"id":"S-10"}"""),
        };
        var refused = await app.InScopeAsync(sender, _setup.TenantId, s => s.GetRequiredService<IExternalApis>().SendAsync("tax.submit", [new { year = 2024 }], Ct));
        await app.SettleAsync();
        (await JobAsync(refused.Value.Single().Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Failed);
        revoked = false;
        (await client.PostAsync($"{Base}/jobs/{refused.Value.Single().Id}/retry", null, Ct)).EnsureSuccessStatusCode();
        await app.SettleAsync();
        app.Calls.Count(c => c.Url == "/token").ShouldBe(2);
        app.Calls.Last().Headers["authorization"].ShouldBe("Bearer tok-2");
    }

    [Fact]
    public async Task A_post_without_an_idempotency_key_is_not_repeated_after_a_timeout_or_5xx_but_a_put_and_a_rate_limit_are()
    {
        var (binding, operation) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var lamp = await AddGadgetAsync("Lamp", 1m);
        app.Answer = _ => (502, """{"error":"gateway"}""");

        var post = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        var failed = await JobAsync(post.Id);
        (failed.Job.Status, failed.Job.Attempts).ShouldBe((ExternalApiJobStatus.Failed, 1));
        app.Calls.Single().Headers.ShouldNotContainKey("idempotency-key");
        // a rate limit says it was not taken
        app.Answer = _ => (429, "{}");
        (await Admin.PostAsync($"{Base}/jobs/{post.Id}/retry", null, Ct)).EnsureSuccessStatusCode();
        await app.SettleAsync();
        (await JobAsync(post.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Queued);

        await ReadAsync<ExternalApiOperationDto>(await Admin.PutAsJsonAsync($"{Base}/operations/{operation.Id}", Request(operation) with { Method = "PUT" }, Ct));
        app.Answer = _ => (503, "{}");
        var put = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        (await JobAsync(put.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Queued);
    }

    [Fact]
    public async Task A_job_never_stays_running_when_the_answer_breaks_off_or_the_process_ends_during_the_call()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var lamp = await AddGadgetAsync("Lamp", 1m);
        app.Answer = _ => (200, ExternalApisApp.BreakOff);

        var broken = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        var detail = await JobAsync(broken.Id);
        // a POST that may have arrived is not repeated by itself
        (detail.Job.Status, detail.Calls.Count).ShouldBe((ExternalApiJobStatus.Failed, 1));

        // the process ended while the job ran: the sweep fails it after the lease
        app.Answer = _ => (200, "{}");
        var left = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        app.Jobs.Clear();
        await app.WithDbAsync(null, _setup.TenantId, db => db.Set<ExternalApiJob>().Where(j => j.Id == left.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.Status, ExternalApiJobStatus.Running), Ct));
        var sweep = app.App.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<ExternalApiJobSweep>().Single();
        (await sweep.SweepAsync(Ct)).ShouldBe(0);
        app.Clock.Advance(TimeSpan.FromMinutes(16));
        await sweep.SweepAsync(Ct);
        var swept = await JobAsync(left.Id);
        swept.Job.Status.ShouldBe(ExternalApiJobStatus.Failed);
        swept.Job.Error.ShouldNotBeNull().ShouldContain("broke off");
    }

    [Fact]
    public async Task Two_runs_of_the_same_job_send_it_once()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await AddGadgetAsync($"Lamp {i}", i));
        }

        app.Answer = _ =>
        {
            Thread.Sleep(100);
            return (200, "{}");
        };
        var sent = await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", ids, Ct));
        app.Jobs.Clear();
        // a queue that delivers each job twice at the same moment
        await Task.WhenAll(sent.SelectMany(job => new[] { RunAsync(job.Id), RunAsync(job.Id) }));

        app.Calls.Count.ShouldBe(5);
        foreach (var job in sent)
        {
            (await JobAsync(job.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Succeeded);
        }

        async Task RunAsync(Guid id)
        {
            await Task.Yield();
            using var actor = Core.Security.CurrentUserScope.Begin(new Core.Security.ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
            await using var scope = app.App.Services.CreateAsyncScope();
            await ActivatorUtilities.CreateInstance<ExternalApiJobRunner>(scope.ServiceProvider).ExecuteAsync(id, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Calls_follow_the_url_guard_at_call_time_never_a_redirect_and_find_the_id_in_a_long_answer()
    {
        var (binding, operation) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var lamp = await AddGadgetAsync("Lamp", 1m);
        var oauth = await ConnectionAsync(new ExternalApiConnectionRequest("tax", "Tax", app.ApiUrl, null, ExternalApiAuth.OAuthClientCredentials, "c",
            TokenUrl: app.ApiUrl + "/token", Secret: "s"));
        await OperationAsync(new ExternalApiOperationRequest(oauth.Id, "submit", "Submit", "POST", "/s", [], ExternalApiBodyMode.PerRecord));

        // private networks switched off after the connections were saved: nothing leaves, neither the call nor the token request
        app.Policy.AllowPrivateNetworks = false;
        try
        {
            var blocked = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
            for (var i = 0; i < 3; i++)
            {
                await app.SettleAsync();
                app.Clock.Advance(TimeSpan.FromMinutes(5));
            }

            (await JobAsync(blocked.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Failed);

            var token = await app.InScopeAsync(_setup.AdminUserId, _setup.TenantId, s => s.GetRequiredService<IExternalApis>().SendAsync("tax.submit", [new { year = 2026 }], Ct));
            await app.SettleAsync();
            var refused = await JobAsync(token.Value.Single().Id);
            refused.Job.Status.ShouldBe(ExternalApiJobStatus.Failed);
            refused.Job.Error.ShouldNotBeNull().ShouldStartWith("No token from the token address");
        }
        finally
        {
            app.Policy.AllowPrivateNetworks = true;
        }

        app.Calls.ShouldBeEmpty();

        // a redirect is an answer, not a way somewhere else
        app.Answer = _ => (302, "{}");
        var moved = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        (await JobAsync(moved.Id)).Job.Error.ShouldBe("The endpoint answered 302.");
        app.Calls.Single().Url.ShouldStartWith("/orders/");

        // the id after 40,000 characters is found; the log keeps the beginning
        await ReadAsync<ExternalApiOperationDto>(await Admin.PutAsJsonAsync($"{Base}/operations/{operation.Id}", Request(operation) with
        {
            ResponseMode = ExternalApiResponseMode.Poll, ResultIdPath = "id", StatusPath = "/status/{id}", StatusField = "state", DoneValues = ["done"],
        }, Ct));
        app.Answer = _ => (200, $$"""{"filler":"{{new string('x', 40_000)}}","id":"L-1"}""");
        var longer = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        var waiting = await JobAsync(longer.Id);
        (waiting.Job.Status, waiting.Job.ResultId).ShouldBe((ExternalApiJobStatus.Waiting, "L-1"));
        waiting.Calls.Single().Response!.Length.ShouldBeLessThan(20_000);
    }

    [Fact]
    public async Task A_status_question_carries_the_operation_headers_and_waits_through_a_404_right_after_the_submit()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord, op => op with
        {
            ResponseMode = ExternalApiResponseMode.Poll, ResultIdPath = "id", StatusPath = "/status/{id}", StatusField = "state", DoneValues = ["done"],
        });
        var lamp = await AddGadgetAsync("Lamp", 1m);
        var answers = new Queue<(int, string)>([(404, "{}"), (200, """{"state":"done"}""")]);
        app.Answer = call => call.Url.StartsWith("/status/", StringComparison.Ordinal) ? answers.Dequeue() : (202, """{"id":"T-1"}""");

        var job = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        for (var i = 0; i < 3; i++)
        {
            await app.SettleAsync();
            app.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        (await JobAsync(job.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Succeeded);
        app.Calls.Where(c => c.Url.StartsWith("/status/", StringComparison.Ordinal)).ShouldAllBe(c => c.Headers["x-channel"] == "web");
    }

    [Fact]
    public async Task A_dot_segment_never_reaches_another_endpoint_and_credential_headers_are_masked_in_the_log()
    {
        var (binding, operation) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var dots = await AddGadgetAsync("..", 1m);
        (await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { dots }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        await ReadAsync<ExternalApiOperationDto>(await Admin.PutAsJsonAsync($"{Base}/operations/{operation.Id}", Request(operation) with
        {
            Parameters = [.. operation.Parameters, new ExternalApiParameter("X-Api-Token", ExternalApiParameterLocation.Header, Value: "fixed-t0ken")],
        }, Ct));
        var lamp = await AddGadgetAsync("Lamp", 1m);
        var job = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        await app.SettleAsync();
        app.Calls.Single().Headers["x-api-token"].ShouldBe("fixed-t0ken");
        var log = (await JobAsync(job.Id)).Calls.Single().Request;
        log.ShouldContain("X-Api-Token: ***");
        log.ShouldContain("X-Channel: web");
    }

    [Fact]
    public async Task A_job_whose_enqueue_was_lost_is_queued_again_by_the_sweep_as_its_starter()
    {
        var (binding, _) = await OrderBindingAsync(ExternalApiBodyMode.PerRecord);
        var lamp = await AddGadgetAsync("Lamp", 1m);
        var job = (await ReadAsync<List<ExternalApiJobDto>>(await Admin.PostAsJsonAsync($"{Base}/bindings/{binding.Id}/send", new[] { lamp }, Ct))).Single();
        // the row is saved, the queue never got it
        app.Jobs.Clear();
        var sweep = app.App.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<ExternalApiJobSweep>().Single();

        (await sweep.SweepAsync(Ct)).ShouldBe(0);
        app.Clock.Advance(TimeSpan.FromMinutes(16));
        (await sweep.SweepAsync(Ct)).ShouldBe(1);
        // the hosted sweep may have queued it too after the clock moved; the runner leaves a done job alone
        var queued = app.Jobs.TakeDue(app.Clock.GetUtcNow());
        queued.ShouldNotBeEmpty();
        queued.ShouldAllBe(j => j.JobId == job.Id && j.UserId == _setup.AdminUserId && j.TenantId == _setup.TenantId);
        queued.ForEach(app.Jobs.Add);
        await app.SettleAsync();

        (await JobAsync(job.Id)).Job.Status.ShouldBe(ExternalApiJobStatus.Succeeded);
        app.Calls.Count.ShouldBe(1);
        (await sweep.SweepAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public void A_job_signals_its_starter_and_the_tenant_pages()
    {
        var user = Guid.NewGuid();
        new ExternalApiJob { Url = "/x", CreatedBy = user }.RealtimeSignals.ShouldBe([ExternalApiTopics.Changed, $"user:{user}"]);
        new ExternalApiConnection { Key = "k", Title = "t" }.RealtimeSignals.ShouldBe([ExternalApiTopics.Changed]);
    }

    // ---- helpers

    private async Task<(ExternalApiBindingDto Binding, ExternalApiOperationDto Operation)> OrderBindingAsync(
        ExternalApiBodyMode mode, Func<ExternalApiOperationRequest, ExternalApiOperationRequest>? change = null)
    {
        var connection = await ConnectionAsync(new ExternalApiConnectionRequest("shop", "Shop", app.ApiUrl, null, ExternalApiAuth.Bearer, Secret: "s3cret"));
        var request = new ExternalApiOperationRequest(connection.Id, "order", "Order", "POST", "/orders/{code}",
            [
                new ExternalApiParameter("code", ExternalApiParameterLocation.Path),
                new ExternalApiParameter("rush", ExternalApiParameterLocation.Query, Value: "true"),
                new ExternalApiParameter("X-Channel", ExternalApiParameterLocation.Header, Value: "web"),
            ],
            mode);
        var operation = await OperationAsync(change?.Invoke(request) ?? request);
        var binding = await ReadAsync<ExternalApiBindingDto>(await Admin.PostAsJsonAsync($"{Base}/bindings", new ExternalApiBindingRequest(operation.Id, "Gadgets", "Order",
            [new MappingRule("code", "upper({Name})"), new MappingRule("body.order.name", "{Name}"), new MappingRule("body.order.total", "{Price}")]), Ct));
        return (binding, operation);
    }

    private async Task<ExternalApiConnectionDto> ConnectionAsync(ExternalApiConnectionRequest request) =>
        await ReadAsync<ExternalApiConnectionDto>(await Admin.PostAsJsonAsync($"{Base}/connections", request, Ct));

    private async Task<ExternalApiOperationDto> OperationAsync(ExternalApiOperationRequest request) =>
        await ReadAsync<ExternalApiOperationDto>(await Admin.PostAsJsonAsync($"{Base}/operations", request, Ct));

    private async Task<ExternalApiJobDetailDto> JobAsync(Guid id) => await ReadAsync<ExternalApiJobDetailDto>(await Admin.GetAsync($"{Base}/jobs/{id}", Ct));

    private static ExternalApiOperationRequest Request(ExternalApiOperationDto o) =>
        new(o.ConnectionId, o.Key, o.Title, o.Method, o.Path, o.Parameters, o.BodyMode, o.BodyFields, o.ItemsPath, o.ResponseMode, o.ResultIdPath, o.StatusPath, o.StatusField,
            o.DoneValues, o.FailedValues, o.FollowUpOf, o.IdempotencyKey);

    private Task<Guid> AddGadgetAsync(string name, decimal price) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            var gadget = new Gadget { Name = name, Price = price, TenantId = _setup.TenantId };
            db.Add(gadget);
            await db.SaveChangesAsync(Ct);
            return gadget.Id;
        });

    private async Task<(Guid Tenant, Guid Admin)> CreateTenantAsync(string identifier)
    {
        var tenant = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/tenants",
            new CreateTenantRequest(identifier, identifier, true, $"admin@{identifier}.test", "Admin#12345"), Ct));
        var admin = await app.WithDbAsync(null, tenant, db => db.Set<User>().IgnoreQueryFilters().Where(u => u.TenantId == tenant).Select(u => u.Id).SingleAsync(Ct));
        return (tenant, admin);
    }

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
            throw new HttpRequestException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private const string OpenApi3 = """
        {
          "openapi": "3.0.1",
          "info": { "title": "Shop", "version": "1" },
          "paths": {
            "/shops/{shop}/orders": {
              "parameters": [ { "name": "shop", "in": "path", "required": true, "schema": { "type": "string" } } ],
              "post": {
                "operationId": "createOrder",
                "summary": "Create an order",
                "parameters": [
                  { "name": "dryRun", "in": "query", "schema": { "type": "boolean" } },
                  { "name": "X-Tenant", "in": "header", "required": true, "schema": { "type": "string" } }
                ],
                "requestBody": { "content": { "application/json": { "schema": { "type": "object", "properties": { "number": { "type": "string" }, "total": { "type": "number" } } } } } },
                "responses": { "201": { "description": "created" } }
              }
            },
            "/orders/import": {
              "post": {
                "operationId": "importOrders",
                "requestBody": { "content": { "application/json": { "schema": { "type": "array", "items": { "type": "object", "properties": { "number": { "type": "string" } } } } } } },
                "responses": { "202": { "description": "accepted" } }
              }
            }
          }
        }
        """;

    private const string OpenApi3Yaml = """
        openapi: 3.0.1
        info:
          title: Shop
          version: "1"
        paths:
          /shops/{shop}/orders:
            parameters:
              - name: shop
                in: path
                required: true
                schema:
                  type: string
            post:
              operationId: createOrder
              summary: Create an order
              parameters:
                - name: dryRun
                  in: query
                  schema:
                    type: boolean
                - name: X-Tenant
                  in: header
                  required: true
                  schema:
                    type: string
              requestBody:
                content:
                  application/json:
                    schema:
                      type: object
                      properties:
                        number:
                          type: string
                        total:
                          type: number
              responses:
                "201":
                  description: created
          /orders/import:
            post:
              operationId: importOrders
              requestBody:
                content:
                  application/json:
                    schema:
                      type: array
                      items:
                        type: object
                        properties:
                          number:
                            type: string
              responses:
                "202":
                  description: accepted
        """;

    private const string Swagger2 = """
        {
          "swagger": "2.0",
          "info": { "title": "Pets", "version": "1" },
          "paths": {
            "/pets/{petId}": {
              "get": {
                "operationId": "getPet",
                "parameters": [ { "name": "petId", "in": "path", "required": true, "type": "string" } ],
                "responses": { "200": { "description": "ok" } }
              }
            }
          }
        }
        """;
}
