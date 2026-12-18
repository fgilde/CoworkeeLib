using Coworkee.Application;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Coworkee.Infrastructure.Tests;

/// <summary>
/// A context of a package (<see cref="NotesContext"/>, a second <see cref="CoworkeeDbContext"/> on the connection of the app's context) in the save
/// pipeline: one transaction with the app's context, the audit trail, the change sinks, the tenant and soft-delete rules.
/// </summary>
public sealed class PackageContextTests(DatabaseFixture database) : IAsyncLifetime
{
    // the table of the package is created once per run; the reset between tests does not know it, so the tests read their own rows by key
    private static bool _created;

    private readonly TestCurrentUser _user = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero));
    private readonly SinkLog _sink = new();
    private readonly NotesSource _source = new();

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync();
        if (!_created)
        {
            await using var provider = Services();
            await using var scope = provider.CreateAsyncScope();
            var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get();
            foreach (var command in notes.GetService<IMigrationsSqlGenerator>().Generate(Ddl(notes), notes.GetService<IDesignTimeModel>().Model))
            {
                await command.ExecuteNonQueryAsync(notes.GetService<IRelationalConnection>(), cancellationToken: Ct);
            }

            _created = true;
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_package_context_saves_with_the_apps_context_in_one_transaction()
    {
        await using var provider = Services();
        var note = new Note { Text = "Half" };
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<Notes>().Get().Add(note);
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Draft { Name = FailingSave.Trigger });
            await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));

            scope.ServiceProvider.GetRequiredService<IUnitOfWork>().InTransaction.ShouldBeFalse();
            scope.ServiceProvider.GetRequiredService<Notes>().Get().Database.CurrentTransaction.ShouldBeNull();
        }

        (await NotesAsync(provider, note.Id)).ShouldBeEmpty();
        (await AuditAsync(provider)).ShouldBeEmpty();
        _sink.Log.ShouldNotContain("Committed");
        _sink.Log.ShouldContain("Discarded");
    }

    [Fact]
    public async Task A_failed_save_leaves_nothing_to_a_second_save_in_the_same_scope()
    {
        await using var provider = Services();
        var note = new Note { Text = "Phantom" };
        await using (var scope = provider.CreateAsyncScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get();
            var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            notes.Add(note);
            app.Add(new Parcel { Code = "Without its note" });
            var draft = app.Add(new Draft { Name = FailingSave.Trigger });
            await Should.ThrowAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync(Ct));

            // the package context had accepted the note, the app's context still held the parcel: a second save would write the parcel alone
            notes.ChangeTracker.Entries().ShouldBeEmpty();
            app.ChangeTracker.Entries().ShouldBeEmpty();
            (await notes.Notes.FindAsync([note.Id], Ct)).ShouldBeNull();
            draft.Entity.Name = "does not fail";
            await unitOfWork.SaveChangesAsync(Ct);
        }

        (await NotesAsync(provider, note.Id)).ShouldBeEmpty();
        await using var read = provider.CreateAsyncScope();
        (await read.ServiceProvider.GetRequiredService<TestDbContext>().Set<Parcel>().CountAsync(p => p.Code == "Without its note", Ct)).ShouldBe(0);
        (await AuditAsync(provider)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_save_in_a_transaction_of_the_caller_is_undone_also_when_the_caller_commits()
    {
        await using var provider = Services();
        Note before = new() { Text = "Before" }, failed = new() { Text = "Failed" };
        await using (var scope = provider.CreateAsyncScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get();
            var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await using var transaction = await app.Database.BeginTransactionAsync(Ct);
            notes.Add(before);
            await unitOfWork.SaveChangesAsync(Ct);

            notes.Add(failed);
            app.Add(new Draft { Name = FailingSave.Trigger });
            await Should.ThrowAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync(Ct));
            notes.ChangeTracker.Entries().ShouldBeEmpty();
            await transaction.CommitAsync(Ct);
        }

        // what the caller saved before stays, the save that failed is gone as a whole (savepoint)
        (await NotesAsync(provider, before.Id, failed.Id)).ShouldHaveSingleItem().Id.ShouldBe(before.Id);
        (await AuditAsync(provider)).ShouldHaveSingleItem().EntityId.ShouldBe(before.Id.ToString());
    }

    [Fact]
    public async Task A_failed_save_of_the_apps_context_alone_leaves_an_opened_package_context_out_of_its_transaction()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();
        var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get();
        var id = Guid.CreateVersion7();
        (await notes.Notes.CountAsync(n => n.Id == id, Ct)).ShouldBe(0);
        var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // the database refuses the row (no code) inside the transaction EF began for the save, which the package context had joined
        app.Add(new Parcel { Code = null! });
        await Should.ThrowAsync<DbUpdateException>(() => app.SaveChangesAsync(Ct));

        notes.Database.CurrentTransaction.ShouldBeNull();
        (await notes.Notes.CountAsync(n => n.Id == id, Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task A_save_of_a_package_context_writes_one_audit_entry_with_the_tenant()
    {
        await using var provider = Services();
        var note = new Note { Text = "Audited" };
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<Notes>().Get().Add(note);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        var entry = (await AuditAsync(provider)).ShouldHaveSingleItem();
        entry.EntityType.ShouldBe(nameof(Note));
        entry.EntityId.ShouldBe(note.Id.ToString());
        entry.Action.ShouldBe(AuditAction.Created);
        entry.TenantId.ShouldBe(_user.TenantId);
        entry.ActorId.ShouldBe(_user.UserId);
        var saved = (await NotesAsync(provider, note.Id)).ShouldHaveSingleItem();
        saved.TenantId.ShouldBe(_user.TenantId!.Value);
        saved.CreatedAt.ShouldBe(_clock.GetUtcNow());
        saved.CreatedBy.ShouldBe(_user.UserId);
    }

    [Fact]
    public async Task Two_contexts_saved_in_one_unit_of_work_keep_their_changes_apart()
    {
        await using var provider = Services();
        var note = new Note { Text = "Mine" };
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<Notes>().Get().Add(note);
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Parcel { Code = "Theirs" });
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);

            scope.ServiceProvider.GetRequiredService<IUnitOfWork>().InTransaction.ShouldBeFalse();
            scope.ServiceProvider.GetRequiredService<Notes>().Get().Database.CurrentTransaction.ShouldBeNull();
        }

        (await AuditAsync(provider)).Select(a => a.EntityType).Order().ShouldBe([nameof(Note), nameof(Parcel)]);
        // each context's save hands the sinks its own changes once, and they hear of the commit after both, once
        _sink.Log.ShouldBe(["Saving Note", "Saving Parcel", "Committed"]);
        (await NotesAsync(provider, note.Id)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_package_context_joins_a_transaction_that_began_after_it_was_opened()
    {
        await using var provider = Services();
        Note rolledBack = new() { Text = "Rolled back" }, committed = new() { Text = "Committed" };
        await using (var scope = provider.CreateAsyncScope())
        {
            var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get();
            (await notes.Notes.CountAsync(n => n.Id == rolledBack.Id, Ct)).ShouldBe(0);
            var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await using (var transaction = await app.Database.BeginTransactionAsync(Ct))
            {
                // SQL Server refuses a command of the package context that is not in the pending transaction of the connection
                (await notes.Notes.CountAsync(n => n.Id == rolledBack.Id, Ct)).ShouldBe(0);
                notes.Add(rolledBack);
                app.Add(new Parcel { Code = "Rolled back" });
                await unitOfWork.SaveChangesAsync(Ct);
                (await notes.Notes.CountAsync(n => n.Id == rolledBack.Id, Ct)).ShouldBe(1);
                _sink.Log.ShouldBe(["Saving Note", "Saving Parcel"]);
                await transaction.RollbackAsync(Ct);
            }

            notes.Database.CurrentTransaction.ShouldBeNull();
            _sink.Log.ShouldBe(["Saving Note", "Saving Parcel", "Discarded"]);
            notes.ChangeTracker.Clear();
            app.ChangeTracker.Clear();
            _sink.Log.Clear();

            await using (var transaction = await app.Database.BeginTransactionAsync(Ct))
            {
                notes.Add(committed);
                await unitOfWork.SaveChangesAsync(Ct);
                _sink.Log.ShouldBe(["Saving Note"]);
                await transaction.CommitAsync(Ct);
            }

            notes.Database.CurrentTransaction.ShouldBeNull();
            _sink.Log.ShouldBe(["Saving Note", "Committed"]);
        }

        (await NotesAsync(provider, rolledBack.Id, committed.Id)).ShouldHaveSingleItem().Id.ShouldBe(committed.Id);
        (await AuditAsync(provider)).ShouldHaveSingleItem().EntityId.ShouldBe(committed.Id.ToString());
    }

    [Fact]
    public async Task A_package_context_opened_inside_a_transaction_of_the_apps_context_is_saved_in_it()
    {
        await using var provider = Services();
        var note = new Note { Text = "Late" };
        await using (var scope = provider.CreateAsyncScope())
        {
            var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            await using var transaction = await app.Database.BeginTransactionAsync(Ct);
            // opened without joining by hand: the unit of work puts it into the transaction before it saves
            var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get(join: false);
            notes.Add(note);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            _sink.Log.ShouldBe(["Saving Note"]);
            await transaction.RollbackAsync(Ct);
        }

        (await NotesAsync(provider, note.Id)).ShouldBeEmpty();
        (await AuditAsync(provider)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_package_context_reads_and_writes_the_rows_of_the_current_tenant_only()
    {
        await using var provider = Services();
        Note mine = new() { Text = "Mine" }, removed = new() { Text = "Removed" }, foreign = new() { Text = "Foreign" };
        var me = _user.TenantId;
        _user.TenantId = Guid.CreateVersion7();
        await SaveAsync(provider, notes => notes.Add(foreign));
        _user.TenantId = me;
        await SaveAsync(provider, notes => notes.AddRange(mine, removed));
        await SaveAsync(provider, async notes => notes.Remove(await notes.Notes.SingleAsync(n => n.Id == removed.Id, Ct)));

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Notes>().Get();
        Guid[] ids = [mine.Id, removed.Id, foreign.Id];
        (await db.Notes.Where(n => ids.Contains(n.Id)).Select(n => n.Id).ToListAsync(Ct)).ShouldBe([mine.Id]);
        // the row is still there, marked by the soft delete interceptor, and the audit trail has the delete
        var all = await db.Notes.IgnoreQueryFilters().Where(n => ids.Contains(n.Id)).ToListAsync(Ct);
        all.Count.ShouldBe(3);
        all.Single(n => n.Id == removed.Id).IsDeleted.ShouldBeTrue();
        (await AuditAsync(provider)).Count(a => a.EntityId == removed.Id.ToString() && a.Action == AuditAction.Deleted).ShouldBe(1);

        all.Single(n => n.Id == foreign.Id).Text = "Taken";
        (await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct)))
            .Message.ShouldContain("foreign tenant");
        (await NotesAsync(provider, foreign.Id)).ShouldBeEmpty();
        _user.TenantId = all.Single(n => n.Id == foreign.Id).TenantId;
        (await NotesAsync(provider, foreign.Id)).ShouldHaveSingleItem().Text.ShouldBe("Foreign");
    }

    [Fact]
    public async Task A_type_no_source_knows_goes_to_the_apps_context_as_before()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();
        var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        scope.ServiceProvider.DbContextFor(typeof(Document)).ShouldBeSameAs(app);
        scope.ServiceProvider.DbContextFor(typeof(Note)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<Notes>().Get());
    }

    [Fact]
    public async Task A_type_a_source_learns_later_leaves_the_apps_context()
    {
        await using var provider = Services();
        _source.Knows = false;
        await using var scope = provider.CreateAsyncScope();

        // "no owner" was kept per type for good: a type published while the app runs would stay with the app's context
        scope.ServiceProvider.DbContextFor(typeof(Note)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<TestDbContext>());
        _source.Knows = true;
        scope.ServiceProvider.DbContextFor(typeof(Note)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<Notes>().Get());
        _source.Knows = false;
        scope.ServiceProvider.DbContextFor(typeof(Note)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<TestDbContext>());
    }

    [Fact]
    public async Task The_tables_of_the_library_stay_out_of_the_ddl_of_a_package_context()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();
        var notes = scope.ServiceProvider.GetRequiredService<Notes>().Get();

        notes.Model.FindEntityType(typeof(AuditEntry)).ShouldNotBeNull();
        Ddl(notes).ShouldHaveSingleItem().ShouldBeOfType<CreateTableOperation>().Name.ShouldBe(NotesContext.Table);
    }

    private static IReadOnlyList<MigrationOperation> Ddl(DbContext context) =>
        context.GetService<IMigrationsModelDiffer>().GetDifferences(null, context.GetService<IDesignTimeModel>().Model.GetRelationalModel());

    private ServiceProvider Services() => database.CreateServices(_user, _clock, services =>
    {
        services.AddScoped<IEntityChangeSink>(_ => _sink);
        services.AddSingleton<IInterceptor, FailingSave>();
        services.AddSingleton<IEntityDbContextSource>(_source);
        services.AddScoped<Notes>();
    });

    private static Task SaveAsync(IServiceProvider provider, Action<NotesContext> change) => SaveAsync(provider, notes =>
    {
        change(notes);
        return Task.CompletedTask;
    });

    private static async Task SaveAsync(IServiceProvider provider, Func<NotesContext, Task> change)
    {
        await using var scope = provider.CreateAsyncScope();
        await change(scope.ServiceProvider.GetRequiredService<Notes>().Get());
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
    }

    private static async Task<List<Note>> NotesAsync(IServiceProvider provider, params Guid[] ids)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<Notes>().Get().Notes.Where(n => ids.Contains(n.Id)).ToListAsync(Ct);
    }

    private static async Task<List<AuditEntry>> AuditAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TestDbContext>().Set<AuditEntry>().ToListAsync(Ct);
    }
}

public sealed class Note : AuditedEntity, IMultiTenant, ISoftDelete
{
    public required string Text { get; set; }

    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

/// <summary>The context of a package: its own table, and the library's tables its saves write.</summary>
public sealed class NotesContext(DbContextOptions<NotesContext> options, ICurrentUser currentUser) : CoworkeeDbContext(options, currentUser, [])
{
    public const string Table = "PackageNotes";

    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Note>().ToTable(Table).Property(n => n.Text).HasMaxLength(100);
        modelBuilder.MapCoworkeeTables();
        base.OnModelCreating(modelBuilder);
    }
}

/// <summary>The package's context of a scope, opened when something asks for it.</summary>
internal sealed class Notes(IServiceProvider services) : IDisposable
{
    private NotesContext? _context;

    public IEnumerable<DbContext> Opened => _context is null ? [] : [_context];

    public NotesContext Get(bool join = true)
    {
        if (_context is null)
        {
            var app = services.GetRequiredService<CoworkeeDbContext>();
            var options = new DbContextOptionsBuilder<NotesContext>();
            options.UseConnectionOf(app).AddCoworkeeInterceptors(services);
            _context = new NotesContext(options.Options, services.GetRequiredService<ICurrentUser>());
            if (join)
            {
                _context.Database.UseTransaction(app.Database.CurrentTransaction?.GetDbTransaction());
            }
        }

        return _context;
    }

    public void Dispose() => _context?.Dispose();
}

internal sealed class NotesSource : IEntityDbContextSource
{
    public bool Knows { get; set; } = true;

    public DbContext? For(IServiceProvider services, Type entityType) =>
        Knows && entityType == typeof(Note) ? services.GetRequiredService<Notes>().Get() : null;

    public IEnumerable<DbContext> Opened(IServiceProvider services) => services.GetRequiredService<Notes>().Opened;
}
