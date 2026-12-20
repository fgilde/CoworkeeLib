using System.Net;
using System.Net.Http.Json;
using Coworkee.Application.Messaging;
using Coworkee.Auditing.History;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Auditing.Tests;

/// <summary>A set added while the app runs (<see cref="ODataRuntime.ApplyAsync"/>) shows and restores its history through an <see cref="IEntityHistorySource"/>.</summary>
public sealed class RuntimeHistoryTests(AuditApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private RuntimeHistory Source => app.App.Services.GetRequiredService<RuntimeHistory>();

    [Fact]
    public async Task A_history_source_opts_a_runtime_set_in_and_restore_sends_its_command()
    {
        var id = await SlipAsync(db =>
        {
            var slip = new Slip { Text = "one" };
            db.Add(slip);
            return slip;
        });
        await SlipAsync(async db => (await db.Set<Slip>().SingleAsync(s => s.Id == id, Ct)).Text = "two");
        (await Admin.GetAsync($"/api/v1/history/Slips/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Slip), "Slips", NotesModel.Manage, [])));
        Source.Registrations.Add(EntityHistoryRegistration.Create(typeof(Slip), "Slips", NotesModel.Manage, slip => new SaveSlip(((Slip)slip).Id, ((Slip)slip).Text)));
        try
        {
            (await Admin.GetFromJsonAsync<EntityHistorySetDto[]>("/api/v1/history", Ct))!.Select(s => s.EntitySet).ShouldBe(["Memos", "Slips"], ignoreOrder: true);
            var history = (await Admin.GetFromJsonAsync<EntityHistoryDto>($"/api/v1/history/Slips/{id}", Ct))!;
            history.Entries.Select(e => e.Action).ShouldBe(["Updated", "Created"]);
            (history.CanRestore, history.Entries[0].Changes.Single().NewText).ShouldBe((true, "two"));

            // back to the first state: the source's command is sent
            SaveSlipHandler.Sent.Clear();
            (await RestoreAsync(id, new EntityHistoryRestoreRequest(history.Entries[^1].Id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            SaveSlipHandler.Sent.ShouldBe([new SaveSlip(id, "one")]);
            (await SlipAsync(id)).Text.ShouldBe("one");

            // a deleted record comes back in the context that owns its type, then takes the command
            await SlipAsync(async db => db.Remove(await db.Set<Slip>().SingleAsync(s => s.Id == id, Ct)));
            (await SlipAsync(id)).IsDeleted.ShouldBeTrue();
            (await Admin.GetFromJsonAsync<DeletedRecordDto[]>("/api/v1/history/Slips/deleted", Ct))!.Select(d => d.EntityId).ShouldBe([id.ToString()]);
            var updated = (await Admin.GetFromJsonAsync<EntityHistoryDto>($"/api/v1/history/Slips/{id}", Ct))!.Entries.First(e => e.Action == "Updated" && e.Changes.Any(c => c.NewText == "two"));
            (await RestoreAsync(id, new EntityHistoryRestoreRequest(updated.Id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            var restored = await SlipAsync(id);
            (restored.IsDeleted, restored.Text).ShouldBe((false, "two"));

            // a user without the set's permission gets nothing of it
            var stranger = await app.CreateUserAsync(_setup.TenantId, Contracts.Auditing.AuditPermissions.View);
            (await app.As(stranger, _setup.TenantId).GetAsync($"/api/v1/history/Slips/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

            // the set went, the source still names it: no set, no history
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Slips"));
            (await Admin.GetAsync($"/api/v1/history/Slips/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await Admin.GetFromJsonAsync<EntityHistorySetDto[]>("/api/v1/history", Ct))!.Select(s => s.EntitySet).ShouldBe(["Memos"]);
        }
        finally
        {
            Source.Registrations.Clear();
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Slips"));
        }
    }

    [Fact]
    public async Task A_set_whose_type_no_context_maps_has_no_history()
    {
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Stub), "Stubs", NotesModel.Manage, [])));
        Source.Registrations.Add(EntityHistoryRegistration.Create(typeof(Stub), "Stubs", NotesModel.Manage, stub => new SaveSlip(((Stub)stub).Id, "")));
        try
        {
            foreach (var address in new[] { $"/api/v1/history/Stubs/{Guid.CreateVersion7()}", "/api/v1/history/Stubs/deleted" })
            {
                var response = await Admin.GetAsync(address, Ct);
                response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
                (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("history.unknown_set");
            }
        }
        finally
        {
            Source.Registrations.Clear();
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Stubs"));
        }
    }

    [Fact]
    public void A_registration_made_at_runtime_needs_its_names()
    {
        Should.Throw<ArgumentException>(() => EntityHistoryRegistration.Create(typeof(Slip), " ", NotesModel.Manage, _ => new SaveSlip(Guid.Empty, "")));
        Should.Throw<ArgumentException>(() => EntityHistoryRegistration.Create(typeof(Slip), "Slips", "", _ => new SaveSlip(Guid.Empty, "")));
    }

    [Fact]
    public void A_registration_made_at_runtime_needs_a_guid_id()
    {
        Should.Throw<InvalidOperationException>(() => EntityHistoryRegistration.Create(typeof(string), "Texts", NotesModel.Manage, _ => new SaveSlip(Guid.Empty, "")))
            .Message.ShouldContain("Guid Id");
    }

    private async Task<HttpResponseMessage> RestoreAsync(Guid id, EntityHistoryRestoreRequest request)
    {
        var preview = await (await Admin.PostAsJsonAsync($"/api/v1/history/Slips/{id}/preview", request, Ct)).Content.ReadFromJsonAsync<EntityHistoryPreviewDto>(Ct);
        return await Admin.PostAsJsonAsync($"/api/v1/history/Slips/{id}/restore", request with { Version = preview!.Version }, Ct);
    }

    private Task<Slip> SlipAsync(Guid id) => app.AsActorAsync(null, null, db => db.Set<Slip>().IgnoreQueryFilters().SingleAsync(s => s.Id == id, Ct));

    private Task<Guid> SlipAsync(Func<AuditTestDbContext, Slip> change) => app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, async db =>
    {
        var slip = change(db);
        await db.SaveChangesAsync(Ct);
        return slip.Id;
    });

    private Task SlipAsync(Func<AuditTestDbContext, Task> change) => app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, async db =>
    {
        await change(db);
        return await db.SaveChangesAsync(Ct);
    });
}

/// <summary>Mapped, but no set of the app's code and no AddEntityHistory: a test adds the set <c>Slips</c> and its history while the app runs.</summary>
public sealed class Slip : AuditedAggregateRoot, IMultiTenant, ISoftDelete
{
    public required string Text { get; set; }

    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

/// <summary>Soft deleted like a slip, but no context maps it.</summary>
public sealed class Stub : Entity, ISoftDelete
{
    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

public sealed record SaveSlip(Guid Id, string Text) : ICommand<Result>;

internal sealed class SaveSlipHandler(CoworkeeDbContext db) : IHandler<SaveSlip, Result>
{
    public static List<SaveSlip> Sent { get; } = [];

    public async Task<Result> HandleAsync(SaveSlip command, CancellationToken cancellationToken)
    {
        Sent.Add(command);
        if (await db.Set<Slip>().SingleOrDefaultAsync(s => s.Id == command.Id, cancellationToken) is not { } slip)
        {
            return Error.NotFound("slip.not_found", "Gone.");
        }

        slip.Text = command.Text;
        return Result.Success();
    }
}

/// <summary>The history registrations a test adds while the app runs.</summary>
public sealed class RuntimeHistory : IEntityHistorySource
{
    public List<EntityHistoryRegistration> Registrations { get; } = [];

    public IEnumerable<EntityHistoryRegistration> All => Registrations;

    public EntityHistoryRegistration? Find(string entitySet) => Registrations.Find(r => string.Equals(r.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase));
}
