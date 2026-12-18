using Coworkee.Application;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Changes;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Coworkee.Infrastructure.Tests;

/// <summary>What the unit of work does for the app's context and a context of <c>AddCoworkeeExternalDbContext</c>: pinned before package contexts joined it.</summary>
public sealed class UnitOfWorkTests(DatabaseFixture database) : IAsyncLifetime
{
    // the table of the external context is created once per run; the reset between tests does not know it, so the tests count their own rows
    private static bool _created;

    private readonly TestCurrentUser _user = new();
    private readonly SinkLog _sink = new();

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync();
        if (!_created)
        {
            await using var provider = Services();
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<MemoContext>().GetService<IRelationalDatabaseCreator>().CreateTablesAsync(Ct);
            _created = true;
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // one save without a transaction of the caller: EF's own transaction commits, then the save completes
    private static readonly string[] Saved = ["Saving Parcel", "Committed", "Committed"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_apps_context_alone_saves_and_tells_the_sinks_once()
    {
        await using var provider = Services();
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Parcel { Code = "Alone" });
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        _sink.Log.ShouldBe(Saved);
        await using var read = provider.CreateAsyncScope();
        (await read.ServiceProvider.GetRequiredService<TestDbContext>().Set<AuditEntry>().CountAsync(a => a.EntityType == nameof(Parcel), Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task An_external_context_is_saved_first_and_keeps_its_rows_when_the_apps_save_fails()
    {
        await using var provider = Services();
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<MemoContext>().Add(new Memo { Text = "Kept" });
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Draft { Name = FailingSave.Trigger });
            await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));
        }

        // the ceiling the unit of work always had: no transaction across the databases
        await using var read = provider.CreateAsyncScope();
        (await read.ServiceProvider.GetRequiredService<MemoContext>().Memos.CountAsync(m => m.Text == "Kept", Ct)).ShouldBe(1);
        (await read.ServiceProvider.GetRequiredService<TestDbContext>().Set<Draft>().CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task An_external_context_and_the_apps_context_save_in_one_call()
    {
        await using var provider = Services();
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<MemoContext>().Add(new Memo { Text = "Both" });
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Parcel { Code = "Both" });
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        }

        // the external context has none of the library's interceptors: the sinks see the app's rows only
        _sink.Log.ShouldBe(Saved);
        await using var read = provider.CreateAsyncScope();
        (await read.ServiceProvider.GetRequiredService<MemoContext>().Memos.CountAsync(m => m.Text == "Both", Ct)).ShouldBe(1);
        (await read.ServiceProvider.GetRequiredService<TestDbContext>().Set<Parcel>().CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_save_of_the_apps_context_alone_keeps_its_changes()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();
        var app = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        app.Add(new Parcel { Code = "Still pending" });
        var draft = app.Add(new Draft { Name = FailingSave.Trigger });
        await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));

        // without a context on its connection the unit of work never empties the change tracker: a handler may correct and save again
        draft.Entity.Name = "does not fail";
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        await using var read = provider.CreateAsyncScope();
        (await read.ServiceProvider.GetRequiredService<TestDbContext>().Set<Parcel>().CountAsync(p => p.Code == "Still pending", Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task An_external_context_on_the_apps_connection_is_saved_in_one_transaction_and_leaves_it()
    {
        await using var provider = Services(onTheAppsConnection: true);
        await using (var scope = provider.CreateAsyncScope())
        {
            var memos = scope.ServiceProvider.GetRequiredService<MemoContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            memos.Add(new Memo { Text = "Shared, failed" });
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Draft { Name = FailingSave.Trigger });
            await Should.ThrowAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync(Ct));
            memos.Database.CurrentTransaction.ShouldBeNull();

            memos.Add(new Memo { Text = "Shared" });
            scope.ServiceProvider.GetRequiredService<TestDbContext>().Add(new Parcel { Code = "Shared" });
            await unitOfWork.SaveChangesAsync(Ct);

            // no interceptor takes this context out of the transaction: a command of its own after the commit would fail on SQL Server
            memos.Database.CurrentTransaction.ShouldBeNull();
            (await memos.Memos.Where(m => m.Text.StartsWith("Shared")).Select(m => m.Text).ToListAsync(Ct)).ShouldBe(["Shared"]);
        }
    }

    [Fact]
    public async Task The_owner_of_a_type_is_its_external_context_and_otherwise_the_apps_context()
    {
        await using var provider = Services();
        await using var scope = provider.CreateAsyncScope();

        scope.ServiceProvider.DbContextFor(typeof(Memo)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<MemoContext>());
        scope.ServiceProvider.DbContextFor(typeof(Document)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<TestDbContext>());
        scope.ServiceProvider.DbContextFor(typeof(string)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<TestDbContext>());
    }

    private ServiceProvider Services(bool onTheAppsConnection = false) => database.CreateServices(_user, new FakeTimeProvider(), services =>
    {
        services.AddScoped<IEntityChangeSink>(_ => _sink);
        services.AddSingleton<IInterceptor, FailingSave>();
        services.AddDbContext<MemoContext>((provider, options) => _ = onTheAppsConnection
            ? options.UseConnectionOf(provider.GetRequiredService<CoworkeeDbContext>())
            : options.UseCoworkeeDatabase(database.Provider, database.ConnectionString));
        services.AddCoworkeeExternalDbContext<MemoContext>();
    });
}

public sealed class Memo
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Text { get; set; }
}

/// <summary>A plain context the library does not own, registered with <c>AddCoworkeeExternalDbContext</c>.</summary>
public sealed class MemoContext(DbContextOptions<MemoContext> options) : DbContext(options)
{
    public DbSet<Memo> Memos => Set<Memo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Memo>().ToTable("ExternalMemos").Property(m => m.Text).HasMaxLength(100);
}

/// <summary>What the sinks were told, in order.</summary>
internal sealed class SinkLog : IEntityChangeSink
{
    public List<string> Log { get; } = [];

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes) => Log.AddRange(changes.Select(c => $"Saving {c.Change.EntityType}"));

    public Task CommittedAsync(CancellationToken cancellationToken)
    {
        Log.Add("Committed");
        return Task.CompletedTask;
    }

    public void Discarded() => Log.Add("Discarded");
}

/// <summary>Fails the save of the app's context when it holds a draft named <see cref="Trigger"/>.</summary>
internal sealed class FailingSave : SaveChangesInterceptor
{
    public const string Trigger = "fail the save";

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        eventData.Context is TestDbContext db && db.ChangeTracker.Entries<Draft>().Any(e => e.Entity.Name == Trigger)
            ? throw new InvalidOperationException("The save of the app's context failed.")
            : ValueTask.FromResult(result);
}
