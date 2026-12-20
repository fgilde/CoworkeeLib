using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>A record keeps its version until it is raised: the preview, the job, what belongs to the record, and who may.</summary>
public sealed class RaiseTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Note => Property(2, "Note", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Total => Property(3, "Total", DynamicPropertyType.Number) with { Formula = "1+1" };

    private static DynamicPropertyDefinition Reference => Property(4, "Reference", DynamicPropertyType.Text);

    private TestJobs Jobs => _host.Services.GetRequiredService<TestJobs>();

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static string Url(string set, Guid id, string action) => $"{RecordsRoot}/{set}/{id}/{action}";

    private async Task<DynamicSchemaJobDto> RaisedAsync(string set, Guid id, HttpClient? client = null)
    {
        var job = await OkAsync<Guid>(await (client ?? _host.Admin).PostAsync(Url(set, id, "raise"), null, Ct));
        Jobs.Queued.ShouldBe([job]);
        await _host.RunJobsAsync();
        return await OkAsync<DynamicSchemaJobDto>(await (client ?? _host.Admin).GetAsync($"{Root}/jobs/{job}", Ct));
    }

    private Task<List<AuditEntry>> RaiseAuditsAsync() => app.WithDbAsync(db =>
        db.Set<AuditEntry>().AsNoTracking().Include(e => e.Changes).Where(e => e.Reason == RaiseJob.Reason).ToListAsync(Ct));

    [Fact]
    public async Task The_preview_lists_what_appears_disappears_and_gets_computed()
    {
        var secret = Property(5, "Secret", DynamicPropertyType.Text) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage };
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Note, Total with { Formula = null }));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Note", "keep me"));
        await _host.PublishedAsync("Move", "Moves", Definition(Number with { Name = "Code" }, Total, Reference, secret));
        await _host.PublishedAsync("Move", "Moves", Definition(Number with { Name = "Code" }, Total, Reference, secret, Property(6, "Later", DynamicPropertyType.Text)));

        // to the current version, or to one between; a renamed property neither appears nor disappears
        var preview = await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Moves", move.Id, "raise-preview"), Ct));
        (preview.From, preview.To).ShouldBe((1, 3));
        preview.Appear.ShouldBe(["Reference", "Secret", "Later"]);
        preview.Disappear.ShouldBe(["Note"]);
        preview.Computed.ShouldBe(["Total"]);
        preview.Problems.ShouldBeEmpty();
        preview.Children.ShouldBeEmpty();
        (await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Moves", move.Id, "raise-preview") + "?toVersion=2", Ct))).Appear.ShouldBe(["Reference", "Secret"]);

        // nothing is named that the user may not read
        var editor = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Edit("Move")));
        (await OkAsync<RaisePreviewDto>(await editor.GetAsync(Url("Moves", move.Id, "raise-preview"), Ct))).Appear.ShouldBe(["Reference", "Later"]);

        // a preview changes nothing; a version the schema has not, or one behind the record, is none to raise to
        (await _host.RowAsync("Move", move.Id))!.SchemaVersion.ShouldBe(1);
        await SchemaApi.RefusedAsync(await _host.Admin.GetAsync(Url("Moves", move.Id, "raise-preview") + "?toVersion=4", Ct), HttpStatusCode.BadRequest, RaiseHandlers.VersionInvalidCode);
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Moves", move.Id, "raise") + "?toVersion=0", null, Ct), HttpStatusCode.BadRequest, RaiseHandlers.VersionInvalidCode);
        var current = await _host.RecordAsync("Moves", ("Code", "M-2"));
        await SchemaApi.RefusedAsync(await _host.Admin.GetAsync(Url("Moves", current.Id, "raise-preview"), Ct), HttpStatusCode.Conflict, RaiseHandlers.VersionCurrentCode);
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Moves", current.Id, "raise"), null, Ct), HttpStatusCode.Conflict, RaiseHandlers.VersionCurrentCode);
        await SchemaApi.RefusedAsync(await _host.Admin.GetAsync(Url("Moves", Guid.NewGuid(), "raise-preview"), Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        Jobs.Queued.ShouldBeEmpty();
    }

    [Fact]
    public async Task Raising_a_record_runs_a_job_and_writes_an_audit_entry()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Note));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Note", "keep me"));
        var untouched = await _host.RecordAsync("Moves", ("Number", "M-2"));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Reference));
        var audits = (await app.AuditAsync("Move")).Count;
        _host.Realtime.Published.Clear();

        var job = await RaisedAsync("Moves", move.Id);

        (job.Kind, job.SchemaKey, job.Status, job.Total, job.Processed, job.Failed).ShouldBe((DynamicSchemaJobKind.Raise, "Move", DynamicSchemaJobStatus.Completed, 1, 1, 0));
        job.FinishedAt.ShouldNotBeNull();
        // the page of the record follows it
        _host.Realtime.Published.ShouldContain(m => m.Topic == RealtimeTopics.Entity("Move", move.Id));
        var raised = await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{move.Id}", Ct));
        raised.SchemaVersion.ShouldBe(2);
        // the token moved: who had the record open meets a conflict instead of saving by the names of the old version
        raised.ConcurrencyToken.ShouldNotBe(move.ConcurrencyToken);
        raised.Values.Keys.ShouldBe(["Number", "Reference"], ignoreOrder: true);
        (await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Reference", "R-1"))))).Values["Reference"].GetString().ShouldBe("R-1");
        (await _host.RowAsync("Move", untouched.Id))!.SchemaVersion.ShouldBe(1);
        // what the new version does not show is still in its column
        var row = (await _host.RowAsync("Move", move.Id))!;
        row.GetType().GetProperties().ShouldContain(p => Equals(p.GetValue(row), "keep me"));

        // one entry for the job, on the record, by who started it; one message for the set
        var entry = (await RaiseAuditsAsync()).ShouldHaveSingleItem();
        (entry.EntityType, entry.EntityId, entry.ActorId, entry.TenantId, entry.Action).ShouldBe(("Move", move.Id.ToString(), _setup.AdminUserId, _setup.TenantId, AuditAction.Updated));
        var change = entry.Changes.Single(c => c.Property == "SchemaVersion");
        (change.OldValue, change.NewValue).ShouldBe(("1", "2"));
        entry.Changes.Single(c => c.Property == "RaisedRecords").NewValue.ShouldBe("1");
        // the PUT above is the one more
        (await app.AuditAsync("Move")).Count.ShouldBe(audits + 2);
        _host.Realtime.Published.Count(m => m.Topic == "type:Move").ShouldBe(2);

        // nothing to raise, a version before the record's and one the schema does not have are refused
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Moves", move.Id, "raise"), null, Ct), HttpStatusCode.Conflict, RaiseHandlers.VersionCurrentCode);
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Moves", move.Id, "raise") + "?toVersion=1", null, Ct), HttpStatusCode.BadRequest, RaiseHandlers.VersionInvalidCode);
        await SchemaApi.RefusedAsync(await _host.Admin.GetAsync(Url("Moves", untouched.Id, "raise-preview") + "?toVersion=9", Ct), HttpStatusCode.BadRequest, RaiseHandlers.VersionInvalidCode);

        // a job the sweep queued a second time finds nothing left to do
        await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, DynamicSchemaJobStatus.Queued), Ct));
        Jobs.Queued.Enqueue(job.Id);
        await _host.RunJobsAsync();
        var again = await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{job.Id}", Ct));
        (again.Status, again.Total, again.Processed, again.Failed).ShouldBe((DynamicSchemaJobStatus.Completed, 1, 1, 0));
        (await RaiseAuditsAsync()).Count.ShouldBe(1);
        (await _host.RowAsync("Move", move.Id))!.SchemaVersion.ShouldBe(2);
    }

    [Fact]
    public async Task Raising_an_owner_raises_its_pins_and_children()
    {
        var ofCustomer = TestSchemas.Reference(2, "Customer", "Customer", belongsTo: true);
        var ofMove = TestSchemas.Reference(2, "Move", "Move", belongsTo: true);
        var title = Property(1, "Title", DynamicPropertyType.Text);
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, ofCustomer));
        await _host.PublishedAsync("Position", "Positions", Definition(title, ofMove));
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var other = await _host.RecordAsync("Customers", ("Name", "Other"));
        var moves = new List<DynamicRecordDto>();
        foreach (var (owner, number) in new[] { (customer, "M-1"), (customer, "M-2"), (other, "M-3") })
        {
            moves.Add(await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", number)), ownerId: owner.Id)));
        }

        var positions = new List<DynamicRecordDto>();
        foreach (var (owner, name) in new[] { (moves[0], "P-1"), (moves[0], "P-2"), (moves[1], "P-3"), (moves[2], "P-4") })
        {
            positions.Add(await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Positions", Values(("Title", name)), ownerId: owner.Id)));
        }

        var remark = Property(5, "Note", DynamicPropertyType.Text);
        await _host.PublishedAsync("Move", "Moves", Definition(Number, ofCustomer, remark));
        await _host.PublishedAsync("Position", "Positions", Definition(title, ofMove, remark));
        // what is under a customer keeps the version the customer pinned
        (await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-4")), ownerId: other.Id))).SchemaVersion.ShouldBe(1);

        // a record under another one is raised with it; the customer has its version, but not what is under it
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Moves", moves[0].Id, "raise"), null, Ct), HttpStatusCode.Conflict, RaiseHandlers.RaisedWithOwnerCode);
        var preview = await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Customers", customer.Id, "raise-preview"), Ct));
        (preview.From, preview.To).ShouldBe((1, 1));
        preview.Children.ShouldBe([new RaiseChildDto("Moves", 1, 2, 2)]);
        var audits = (await app.AuditAsync("Move")).Count + (await app.AuditAsync("Position")).Count;
        _host.Realtime.Published.Clear();

        var job = await RaisedAsync("Customers", customer.Id);

        (job.Status, job.Total, job.Processed, job.Failed).ShouldBe((DynamicSchemaJobStatus.Completed, 1 + 2 + 3, 6, 0));
        (await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Customers/{customer.Id}", Ct))).ChildVersions.ShouldBe(new Dictionary<string, int> { ["Move"] = 2 });
        foreach (var move in moves.Take(2))
        {
            var raised = await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{move.Id}", Ct));
            raised.SchemaVersion.ShouldBe(2);
            raised.ChildVersions.ShouldBe(new Dictionary<string, int> { ["Position"] = 2 });
        }

        foreach (var position in positions.Take(3))
        {
            (await _host.RowAsync("Position", position.Id))!.SchemaVersion.ShouldBe(2);
        }

        // the other customer and what is under it stay
        (await _host.RowAsync("Move", moves[2].Id))!.SchemaVersion.ShouldBe(1);
        (await _host.RowAsync("Position", positions[3].Id))!.SchemaVersion.ShouldBe(1);
        // new records under the raised customer are of the new versions
        var added = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-5"), ("Note", "new")), ownerId: customer.Id));
        added.SchemaVersion.ShouldBe(2);
        (await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Positions", Values(("Title", "P-5"), ("Note", "new")), ownerId: moves[0].Id))).SchemaVersion.ShouldBe(2);

        // bulk work: one entry for the job and one message per set, none per record
        var entry = (await RaiseAuditsAsync()).ShouldHaveSingleItem();
        (entry.EntityType, entry.EntityId).ShouldBe(("Customer", customer.Id.ToString()));
        entry.Changes.Single(c => c.Property == "RaisedRecords").NewValue.ShouldBe("6");
        // the two records added above
        ((await app.AuditAsync("Move")).Count + (await app.AuditAsync("Position")).Count).ShouldBe(audits + 2);
        _host.Realtime.Published.Where(m => m.Topic.StartsWith("type:", StringComparison.Ordinal)).Select(m => m.Topic).Take(3).Order()
            .ShouldBe(["type:Customer", "type:Move", "type:Position"]);

        // nothing is left to raise
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Customers", customer.Id, "raise"), null, Ct), HttpStatusCode.Conflict, RaiseHandlers.VersionCurrentCode);
    }

    [Fact]
    public async Task A_property_that_gained_a_formula_is_computed_by_the_raise_and_does_not_block_it()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Total with { Formula = null }));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Total", 5));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Total));
        // the template changed meanwhile: the raise renders the display as a save would
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PutAsJsonAsync($"{Root}/Move", Request("Move", "Moves") with { DisplayTemplate = "{{Number}}" }, Json, Ct));

        var preview = await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Moves", move.Id, "raise-preview"), Ct));
        preview.Computed.ShouldBe(["Total"]);
        preview.Problems.ShouldBeEmpty();

        var job = await RaisedAsync("Moves", move.Id);

        (job.Processed, job.Failed).ShouldBe((1, 0));
        var raised = await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{move.Id}", Ct));
        raised.SchemaVersion.ShouldBe(2);
        // the value typed under version 1 gives way to the formula of version 2 (1+1)
        raised.Values["Total"].GetDecimal().ShouldBe(2m);
        raised.Display.ShouldBe("M-1");
    }

    [Fact]
    public async Task A_child_its_version_refused_is_raised_with_its_owner_once_it_fits()
    {
        var ofCustomer = TestSchemas.Reference(2, "Customer", "Customer", belongsTo: true);
        var note = Property(5, "Note", DynamicPropertyType.Text);
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, ofCustomer, note));
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var move = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), ownerId: customer.Id));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, ofCustomer, note with { Required = RequiredMode.Block }));
        async Task<DynamicRecordDto> CustomerAsync() => await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Customers/{customer.Id}", Ct));
        (await CustomerAsync()).Behind.ShouldBeTrue();

        (await RaisedAsync("Customers", customer.Id)).Failed.ShouldBe(1);

        // the customer pins the new version while the move is still behind: it says so, and the preview shows the version the move has
        var pinned = await CustomerAsync();
        pinned.ChildVersions.ShouldBe(new Dictionary<string, int> { ["Move"] = 2 });
        pinned.Behind.ShouldBeTrue();
        (await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Customers", customer.Id, "raise-preview"), Ct))).Children.ShouldBe([new RaiseChildDto("Moves", 1, 2, 1)]);

        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Note", "now"))));
        var job = await RaisedAsync("Customers", customer.Id);

        (job.Processed, job.Failed).ShouldBe((2, 0));
        (await _host.RowAsync("Move", move.Id))!.SchemaVersion.ShouldBe(2);
        (await CustomerAsync()).Behind.ShouldBeFalse();
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsync(Url("Customers", customer.Id, "raise"), null, Ct), HttpStatusCode.Conflict, RaiseHandlers.VersionCurrentCode);
    }

    [Fact]
    public async Task The_preview_names_only_sets_the_user_sees_and_the_raise_takes_everything_that_belongs_to_the_record()
    {
        var ofCustomer = TestSchemas.Reference(2, "Customer", "Customer", belongsTo: true);
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, ofCustomer));
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var moves = new List<Guid>();
        foreach (var number in new[] { "M-1", "M-2" })
        {
            moves.Add((await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", number)), ownerId: customer.Id))).Id);
        }

        await _host.PublishedAsync("Move", "Moves", Definition(Number, ofCustomer, Property(5, "Note", DynamicPropertyType.Text)));
        var editor = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Customer"), DynamicEntitiesPermissions.Edit("Customer")));

        // who may not see the moves learns neither their set nor their number nor the version they get
        (await OkAsync<RaisePreviewDto>(await editor.GetAsync(Url("Customers", customer.Id, "raise-preview"), Ct))).Children.ShouldBeEmpty();
        var seen = await OkAsync<DynamicRecordDto>(await editor.GetAsync($"{RecordsRoot}/Customers/{customer.Id}", Ct));
        seen.ChildVersions.ShouldBeNull();
        seen.Behind.ShouldBeTrue();
        (await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Customers", customer.Id, "raise-preview"), Ct))).Children.ShouldBe([new RaiseChildDto("Moves", 1, 2, 2)]);

        // the customer's Edit covers what belongs to it
        (await RaisedAsync("Customers", customer.Id, editor)).Processed.ShouldBe(3);
        foreach (var move in moves)
        {
            (await _host.RowAsync("Move", move))!.SchemaVersion.ShouldBe(2);
        }
    }

    [Fact]
    public async Task A_record_that_breaks_the_target_version_is_reported_and_stays()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Note));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Note with { Required = RequiredMode.Block }));

        var problem = (await OkAsync<RaisePreviewDto>(await _host.Admin.GetAsync(Url("Moves", move.Id, "raise-preview"), Ct))).Problems.ShouldHaveSingleItem();
        (problem.Code, problem.Name).ShouldBe((RecordValidation.Required, "Note"));

        var job = await RaisedAsync("Moves", move.Id);

        (job.Status, job.Total, job.Processed, job.Failed).ShouldBe((DynamicSchemaJobStatus.Completed, 1, 0, 1));
        var row = (await _host.RowAsync("Move", move.Id))!;
        (row.SchemaVersion, row.Version).ShouldBe((1, move.ConcurrencyToken));
        (await RaiseAuditsAsync()).ShouldBeEmpty();

        // with the value the version asks for it goes through
        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Note", "now"))));
        (await RaisedAsync("Moves", move.Id)).Processed.ShouldBe(1);
        (await _host.RowAsync("Move", move.Id))!.SchemaVersion.ShouldBe(2);
    }

    [Fact]
    public async Task The_owner_of_the_job_follows_it_live()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Note));
        var editor = await _host.UserAsync(DynamicEntitiesPermissions.Edit("Move"));
        _host.Realtime.Published.Clear();

        // who started the job reads it without managing the schemas, and is told of every step on their own topic
        var job = await RaisedAsync("Moves", move.Id, _host.As(editor));

        job.Status.ShouldBe(DynamicSchemaJobStatus.Completed);
        _host.Realtime.Published.Count(m => m.Topic == RealtimeTopics.User(editor)).ShouldBeGreaterThanOrEqualTo(3);
        _host.Realtime.Published.ShouldNotContain(m => m.Topic == RealtimeTopics.User(_setup.AdminUserId));

        // nobody else's to read without that permission, and never another tenant's
        var colleague = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Edit("Move")));
        await SchemaApi.RefusedAsync(await colleague.GetAsync($"{Root}/jobs/{job.Id}", Ct), HttpStatusCode.NotFound, SchemaStore.JobNotFoundCode);
        (await _host.Admin.GetAsync($"{Root}/jobs/{job.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await SchemaApi.RefusedAsync(await (await _host.OtherTenantAsync(app)).GetAsync($"{Root}/jobs/{job.Id}", Ct), HttpStatusCode.NotFound, SchemaStore.JobNotFoundCode);
        (await _host.As(editor).GetAsync($"{Root}/jobs", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Without_edit_raise_is_forbidden()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Note));
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move"), DynamicEntitiesPermissions.Create("Move")));
        var beta = await _host.OtherTenantAsync(app);

        (await viewer.GetAsync(Url("Moves", move.Id, "raise-preview"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.PostAsync(Url("Moves", move.Id, "raise"), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var anonymous = Microsoft.AspNetCore.TestHost.HostBuilderTestServerExtensions.GetTestClient(_host.App);
        (await anonymous.PostAsync(Url("Moves", move.Id, "raise"), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        // the record of another tenant is none
        await SchemaApi.RefusedAsync(await beta.GetAsync(Url("Moves", move.Id, "raise-preview"), Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        await SchemaApi.RefusedAsync(await beta.PostAsync(Url("Moves", move.Id, "raise"), null, Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);

        Jobs.Queued.ShouldBeEmpty();
        (await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().CountAsync(Ct))).ShouldBe(0);
        (await _host.RowAsync("Move", move.Id))!.SchemaVersion.ShouldBe(1);
    }
}
