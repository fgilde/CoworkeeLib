using System.Net;
using System.Net.Http.Json;
using Coworkee.Application.Messaging;
using Coworkee.Auditing.History;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Auditing.Tests;

/// <summary>
/// The history of a set whose type the context of a package maps (<see cref="IEntityDbContextSource"/>), on the app's connection: a restore brings a
/// deleted record back in that context and sends the command in one transaction of the app's context.
/// </summary>
public sealed class PackageHistoryTests(AuditApp app) : IAsyncLifetime
{
    // the table of the package is created once per run; the reset between tests does not know it, so the tests read their own rows by key
    private static bool _created;

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        if (!_created)
        {
            await ChitsAsync(null, null, async chits =>
            {
                var model = chits.GetService<IDesignTimeModel>().Model;
                var tables = chits.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());
                foreach (var command in chits.GetService<IMigrationsSqlGenerator>().Generate(tables, model))
                {
                    await command.ExecuteNonQueryAsync(chits.GetService<IRelationalConnection>(), cancellationToken: Ct);
                }

                return 0;
            });
            _created = true;
        }

        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Chit), "Chits", NotesModel.Manage, [])));
        app.App.Services.GetRequiredService<RuntimeHistory>().Registrations.Add(
            EntityHistoryRegistration.Create(typeof(Chit), "Chits", NotesModel.Manage, chit => new SaveChit(((Chit)chit).Id, ((Chit)chit).Text)));
    }

    public async ValueTask DisposeAsync()
    {
        SaveChitHandler.Refuse = false;
        app.App.Services.GetRequiredService<RuntimeHistory>().Registrations.Clear();
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Chits"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_deleted_record_of_a_package_comes_back_in_its_context_and_takes_the_command()
    {
        var id = await DeletedChitAsync();
        var history = (await Admin.GetFromJsonAsync<EntityHistoryDto>($"/api/v1/history/Chits/{id}", Ct))!;
        (history.CanRestore, history.IsDeleted).ShouldBe((true, true));
        history.Entries.Select(e => e.Action).ShouldBe(["Deleted", "Updated", "Created"]);
        (await Admin.GetFromJsonAsync<DeletedRecordDto[]>("/api/v1/history/Chits/deleted", Ct))!.Select(d => d.EntityId).ShouldContain(id.ToString());

        // back to the first state: undeleted in the package's context, then the command finds the record through the soft delete filter
        (await RestoreAsync(id, new EntityHistoryRestoreRequest(history.Entries[^1].Id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var restored = await ChitAsync(id);
        (restored.IsDeleted, restored.Text).ShouldBe((false, "one"));
    }

    [Fact]
    public async Task A_command_that_fails_leaves_the_record_of_a_package_deleted()
    {
        var id = await DeletedChitAsync();
        var history = (await Admin.GetFromJsonAsync<EntityHistoryDto>($"/api/v1/history/Chits/{id}", Ct))!;
        SaveChitHandler.Refuse = true;

        (await RestoreAsync(id, new EntityHistoryRestoreRequest(history.Entries[^1].Id))).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // the undelete was saved before the command ran, and went with the transaction
        var kept = await ChitAsync(id);
        (kept.IsDeleted, kept.Text).ShouldBe((true, "two"));
    }

    [Fact]
    public async Task A_set_whose_context_has_a_connection_of_its_own_has_no_history()
    {
        // a restore could not undelete and send the command in one transaction
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Stray), "Strays", NotesModel.Manage, [])));
        app.App.Services.GetRequiredService<RuntimeHistory>().Registrations.Add(
            EntityHistoryRegistration.Create(typeof(Stray), "Strays", NotesModel.Manage, stray => new SaveChit(((Stray)stray).Id, "")));
        try
        {
            (await Admin.GetFromJsonAsync<EntityHistorySetDto[]>("/api/v1/history", Ct))!.Select(s => s.EntitySet).ShouldBe(["Memos", "Chits"], ignoreOrder: true);
            foreach (var address in new[] { $"/api/v1/history/Strays/{Guid.CreateVersion7()}", "/api/v1/history/Strays/deleted" })
            {
                var response = await Admin.GetAsync(address, Ct);
                response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
                (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("history.unknown_set");
            }
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Strays"));
        }
    }

    private async Task<Guid> DeletedChitAsync()
    {
        var chit = new Chit { Text = "one" };
        await ChitsAsync(_setup.AdminUserId, _setup.TenantId, chits =>
        {
            chits.Add(chit);
            return chits.SaveChangesAsync(Ct);
        });
        await ChitsAsync(_setup.AdminUserId, _setup.TenantId, async chits =>
        {
            (await chits.Set<Chit>().SingleAsync(c => c.Id == chit.Id, Ct)).Text = "two";
            return await chits.SaveChangesAsync(Ct);
        });
        await ChitsAsync(_setup.AdminUserId, _setup.TenantId, async chits =>
        {
            chits.Remove(await chits.Set<Chit>().SingleAsync(c => c.Id == chit.Id, Ct));
            return await chits.SaveChangesAsync(Ct);
        });
        return chit.Id;
    }

    private async Task<HttpResponseMessage> RestoreAsync(Guid id, EntityHistoryRestoreRequest request)
    {
        var preview = await (await Admin.PostAsJsonAsync($"/api/v1/history/Chits/{id}/preview", request, Ct)).Content.ReadFromJsonAsync<EntityHistoryPreviewDto>(Ct);
        return await Admin.PostAsJsonAsync($"/api/v1/history/Chits/{id}/restore", request with { Version = preview!.Version }, Ct);
    }

    private Task<Chit> ChitAsync(Guid id) => ChitsAsync(null, null, chits => chits.Set<Chit>().IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == id, Ct));

    private async Task<T> ChitsAsync<T>(Guid? userId, Guid? tenantId, Func<ChitsContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<Chits>().Get());
    }
}

/// <summary>A record of a package: no type of the app's model.</summary>
public sealed class Chit : AuditedAggregateRoot, IMultiTenant, ISoftDelete
{
    public required string Text { get; set; }

    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

/// <summary>The context of the package: its own table, and the library's tables its saves write.</summary>
public sealed class ChitsContext(DbContextOptions<ChitsContext> options, ICurrentUser currentUser) : CoworkeeDbContext(options, currentUser, [])
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Chit>().ToTable("PackageChits").Property(c => c.Text).HasMaxLength(100);
        modelBuilder.MapCoworkeeTables();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>The package's context of a scope, on the connection of the app's context, opened when something asks for it.</summary>
internal sealed class Chits(IServiceProvider services) : IDisposable
{
    private ChitsContext? _context;

    public IEnumerable<DbContext> Opened => _context is null ? [] : [_context];

    public ChitsContext Get()
    {
        if (_context is null)
        {
            var app = services.GetRequiredService<CoworkeeDbContext>();
            var options = new DbContextOptionsBuilder<ChitsContext>();
            options.UseConnectionOf(app).AddCoworkeeInterceptors(services);
            _context = new ChitsContext(options.Options, services.GetRequiredService<ICurrentUser>());
            _context.Database.UseTransaction(app.Database.CurrentTransaction?.GetDbTransaction());
        }

        return _context;
    }

    public void Dispose() => _context?.Dispose();
}

internal sealed class ChitsSource : IEntityDbContextSource
{
    public DbContext? For(IServiceProvider services, Type entityType) => entityType == typeof(Chit) ? services.GetRequiredService<Chits>().Get() : null;

    public IEnumerable<DbContext> Opened(IServiceProvider services) => services.GetRequiredService<Chits>().Opened;
}

/// <summary>A record of a package whose context opens a connection of its own.</summary>
public sealed class Stray : AuditedAggregateRoot, IMultiTenant, ISoftDelete
{
    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

public sealed class StraysContext(DbContextOptions<StraysContext> options, ICurrentUser currentUser) : CoworkeeDbContext(options, currentUser, [])
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Stray>().ToTable("PackageStrays");
        modelBuilder.MapCoworkeeTables();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>The context of the strays of a scope: the app's database, not the app's connection.</summary>
internal sealed class Strays(IServiceProvider services) : IDisposable
{
    private StraysContext? _context;

    public IEnumerable<DbContext> Opened => _context is null ? [] : [_context];

    public StraysContext Get()
    {
        if (_context is null)
        {
            var options = new DbContextOptionsBuilder<StraysContext>();
            options.UseCoworkeeDatabase(services.GetRequiredService<IConfiguration>(), "test");
            _context = new StraysContext(options.Options, services.GetRequiredService<ICurrentUser>());
        }

        return _context;
    }

    public void Dispose() => _context?.Dispose();
}

internal sealed class StraysSource : IEntityDbContextSource
{
    public DbContext? For(IServiceProvider services, Type entityType) => entityType == typeof(Stray) ? services.GetRequiredService<Strays>().Get() : null;

    public IEnumerable<DbContext> Opened(IServiceProvider services) => services.GetRequiredService<Strays>().Opened;
}

public sealed record SaveChit(Guid Id, string Text) : ICommand<Result>;

internal sealed class SaveChitHandler(IServiceProvider services) : IHandler<SaveChit, Result>
{
    /// <summary>The command fails after it found the record, as a rule of the app would.</summary>
    public static bool Refuse { get; set; }

    public async Task<Result> HandleAsync(SaveChit command, CancellationToken cancellationToken)
    {
        // through the soft delete filter: a record that was deleted is found only once the undelete reached the database
        if (await services.DbContextFor(typeof(Chit)).Set<Chit>().SingleOrDefaultAsync(c => c.Id == command.Id, cancellationToken) is not { } chit)
        {
            return Error.NotFound("chit.not_found", "Gone.");
        }

        if (Refuse)
        {
            return Error.Conflict("chit.refused", "Not now.");
        }

        chit.Text = command.Text;
        return Result.Success();
    }
}
