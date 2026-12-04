using Medallion.Threading;
using AppLock = Coworkee.Application.IDistributedLock;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// Elsa's locks (its migrations, trigger indexing, resuming and dispatching instances) on the app's <see cref="AppLock"/>: the database (Postgres advisory lock,
/// SQL Server application lock, a temp file for SQLite) or Redis, so they hold across replicas. Elsa's default, a file lock under the working directory
/// (App_Data/locks), fails where the app may not write there (a container running as non-root) and locks nothing across replicas.
/// </summary>
internal sealed class ElsaLockProvider(AppLock locks) : IDistributedLockProvider
{
    public const string Prefix = "elsa:";

    public IDistributedLock CreateLock(string name) => new Lock(locks, Prefix + name);

    private sealed class Lock(AppLock locks, string name) : IDistributedLock
    {
        public string Name => name;

        public async ValueTask<IDistributedSynchronizationHandle?> TryAcquireAsync(TimeSpan timeout = default, CancellationToken cancellationToken = default) =>
            await locks.AcquireAsync(name, timeout == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : timeout, cancellationToken) is { } held ? new Handle(held) : null;

        public async ValueTask<IDistributedSynchronizationHandle> AcquireAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            await TryAcquireAsync(timeout ?? Timeout.InfiniteTimeSpan, cancellationToken) ?? throw new TimeoutException($"The lock '{name}' was not free within {timeout}.");

        public IDistributedSynchronizationHandle? TryAcquire(TimeSpan timeout = default, CancellationToken cancellationToken = default) =>
            TryAcquireAsync(timeout, cancellationToken).AsTask().GetAwaiter().GetResult();

        public IDistributedSynchronizationHandle Acquire(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
            AcquireAsync(timeout, cancellationToken).AsTask().GetAwaiter().GetResult();
    }

    private sealed class Handle(IAsyncDisposable held) : IDistributedSynchronizationHandle
    {
        private IAsyncDisposable? _held = held;

        // the app's locks report no loss (a SQL lock lives as long as its connection, Redis renews its own)
        public CancellationToken HandleLostToken => CancellationToken.None;

        public ValueTask DisposeAsync() => Interlocked.Exchange(ref _held, null)?.DisposeAsync() ?? ValueTask.CompletedTask;

        public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
