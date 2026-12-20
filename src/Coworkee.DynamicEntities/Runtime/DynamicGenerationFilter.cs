using System.Data.Common;
using Coworkee.Core.Results;
using Coworkee.AspNetCore.Http;
using Coworkee.DynamicEntities.Domain;
using Coworkee.OData;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OData;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// Before a request to a route of the sets is routed (an OData route, <c>/api/v1/dynamic</c>), the host follows the stored generation: the request
/// that notices a publish of another host is already routed by the new sets, and a set this host never saw is not answered with 404.
/// </summary>
/// <remarks>
/// It has to come before routing, which picks the set by the model, and so before authentication. What it costs depends on the request:
/// <list type="bullet">
/// <item>a set of the app's code, and every request of nobody (not signed in): the remembered generation, read from the database at most once a
/// second per host whatever the number of requests; when it is another one the host follows in the background and the request does not wait;</item>
/// <item>a signed-in request for a set of records, an unknown set, <c>$metadata</c>, <c>$batch</c> or the schemas: one read of the generation (one
/// row by its key), and when it is another one the change of the sets, for which it waits at most <see cref="DynamicRuntime.Wait"/>.</item>
/// </list>
/// </remarks>
internal sealed class DynamicGenerationFilter(DynamicRuntime runtime, DynamicSchemaCatalog catalog, ODataEntityRegistry registry, IOptions<ODataOptions> odata) : IStartupFilter
{
    /// <summary>The snapshot a request for records began with, for <see cref="DynamicExceptionHandler"/>.</summary>
    internal static readonly object Began = new();

    /// <summary>How long the generation is remembered for the requests that do not ask the database themselves.</summary>
    internal static readonly TimeSpan Remembered = TimeSpan.FromSeconds(1);

    private static readonly PathString Api = new("/api/v1/dynamic");
    private PathString[]? _prefixes;
    private volatile Tuple<long, HashSet<string>>? _compiled;

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (http, following) =>
        {
            if (Prefix(http.Request.Path) is not { } rest)
            {
                await following(http);
                return;
            }

            var api = http.Request.Path.StartsWithSegments(Api, StringComparison.OrdinalIgnoreCase);
            var set = api ? "" : rest.Value?.TrimStart('/').Split('/', '(')[0] ?? "";
            if ((!api && Compiled(set)) || !await SignedInAsync(http))
            {
                if (runtime.IsBehind || (await catalog.RememberedAsync(Remembered, http.RequestAborted) is { } stored && stored != runtime.Current.Generation))
                {
                    runtime.Follow();
                }
            }
            else
            {
                await runtime.FollowAsync(runtime.Wait, http.RequestAborted);
            }

            if (!api && !runtime.ServesSet(set))
            {
                await following(http);
                return;
            }

            // only a request for records: a column that is missing in a table of the app's code is an error of the app, never "send it again"
            http.Items[Began] = runtime.Current;
            if (api)
            {
                await following(http);
                return;
            }

            // OData reads the rows while it writes them. The start of the answer is held back, so that a query that fails on its first row
            // (a column another host just removed) can still be answered with a conflict instead of a broken 200.
            // ponytail: the first 16 KiB only, and only requests that name the set first: a column found missing later in a long answer, in a
            // part of a $batch, or on the way from a set of the app's code (/odata/Orders(1)/Moves) breaks the answer off or is a 500 once; the
            // host has followed by then, the next request is right. Buffer whole answers, or check the columns before the query, if that shows
            var body = http.Response.Body;
            await using var held = new HeldStart(body);
            http.Response.Body = held;
            try
            {
                await following(http);
                await held.ReleaseAsync(http.RequestAborted);
            }
            finally
            {
                http.Response.Body = body;
            }
        });
        next(app);
    };

    // nobody is signed in yet at this place of the pipeline: the handler is asked, and keeps its answer for the authentication that follows
    private static async Task<bool> SignedInAsync(HttpContext http)
    {
        try
        {
            return http.User.Identity?.IsAuthenticated == true || (await http.AuthenticateAsync()).Succeeded;
        }
        catch (InvalidOperationException)
        {
            // an app without a default scheme: nobody
            return false;
        }
    }

    private bool Compiled(string set)
    {
        var compiled = _compiled;
        if (compiled is null || compiled.Item1 != registry.Version)
        {
            var version = registry.Version;
            _compiled = compiled = new(version, registry.Entities.Where(e => !typeof(DynamicRecord).IsAssignableFrom(e.EntityType)).Select(e => e.EntitySet).ToHashSet(StringComparer.OrdinalIgnoreCase));
        }

        return compiled.Item2.Contains(set);
    }

    // the routes exist from the start; a publish changes what is behind them, never their prefixes
    private PathString? Prefix(PathString path)
    {
        foreach (var prefix in _prefixes ??= [Api, .. odata.Value.RouteComponents.Keys.Select(prefix => new PathString("/" + prefix.Trim('/')))])
        {
            if (prefix == "/")
            {
                return path;
            }

            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase, out var rest))
            {
                return rest;
            }
        }

        return null;
    }

    /// <summary>Keeps the first bytes of a response until there are more than <see cref="Limit"/> or the request is through; then it only passes on.</summary>
    private sealed class HeldStart(Stream inner) : Stream
    {
        private const int Limit = 16 * 1024;
        private MemoryStream? _start = new();

        public override bool CanRead => false;

        // while nothing left: the exception handler empties a response that has not started (SetLength(0))
        public override bool CanSeek => _start is not null;

        public override bool CanWrite => true;

        public override long Length => _start?.Length ?? throw new NotSupportedException();

        public override long Position { get => _start?.Position ?? throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public async Task ReleaseAsync(CancellationToken cancellationToken)
        {
            if (_start is { } start)
            {
                _start = null;
                start.Position = 0;
                await start.CopyToAsync(inner, cancellationToken);
                await start.DisposeAsync();
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_start is { } start && start.Length + buffer.Length <= Limit)
            {
                start.Write(buffer.Span);
                return;
            }

            await ReleaseAsync(cancellationToken);
            await inner.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_start is { } start && start.Length + count <= Limit)
            {
                start.Write(buffer, offset, count);
                return;
            }

            ReleaseAsync(CancellationToken.None).GetAwaiter().GetResult();
            inner.Write(buffer, offset, count);
        }

        // a flush does not let the start go: that is what is held back
        public override void Flush()
        {
            if (_start is null)
            {
                inner.Flush();
            }
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => _start is null ? inner.FlushAsync(cancellationToken) : Task.CompletedTask;

        public override void SetLength(long value) => (_start ?? throw new NotSupportedException()).SetLength(value);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    }
}

/// <summary>
/// A request that met a change of the schemas answers 409 <see cref="DynamicSchemaChangedException.Code"/> ("send it again"), never 500: it asked for
/// a record type no snapshot of this host has any more, or its query named a column another host removed meanwhile ("remove unused columns") and
/// this host had not followed yet. The second is only read so when the host really was behind: a missing column for another reason stays an error.
/// </summary>
internal sealed class DynamicExceptionHandler(DynamicRuntime runtime) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var chain = Chain(exception).ToList();
        var changed = chain.OfType<DynamicSchemaChangedException>().FirstOrDefault();
        if (changed is null && httpContext.Items[DynamicGenerationFilter.Began] is DynamicModelSnapshot began && chain.OfType<DbException>().Any(IsMissingColumn))
        {
            await runtime.EnsureCurrentAsync(cancellationToken);
            changed = ReferenceEquals(runtime.Current, began) ? null : new DynamicSchemaChangedException();
        }

        if (changed is null || httpContext.Response.HasStarted)
        {
            return false;
        }

        await Error.Conflict(DynamicSchemaChangedException.Code, changed.Message).ToProblem().ExecuteAsync(httpContext);
        return true;
    }

    private static IEnumerable<Exception> Chain(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            yield return exception;
        }
    }

    // PostgreSQL 42703 undefined_column; SQL Server error 207 (its text follows the session's language, the number does not); SQLite "no such column"
    private static bool IsMissingColumn(DbException exception) =>
        exception.SqlState == "42703"
        || (exception.GetType().Name == "SqlException" && exception.GetType().GetProperty("Number")?.GetValue(exception) is 207)
        || (exception.GetType().Name == "SqliteException" && exception.Message.Contains("no such column", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Follows the stored generation without a request: once when the host starts (it starts whatever the outcome), then whenever the remembered
/// number is another one. The number is asked from the database every <c>Coworkee:DynamicEntities:PollSeconds</c> (5; 0: never, only requests
/// follow) and at once after a save changed a schema, on every instance with Redis.
/// </summary>
internal sealed partial class DynamicFollower(DynamicRuntime runtime, DynamicSchemaCatalog catalog, IConfiguration configuration, ILogger<DynamicFollower> logger) : BackgroundService
{
    internal const string PollSetting = "Coworkee:DynamicEntities:PollSeconds";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromSeconds(configuration.GetValue(PollSetting, 5d));
        try
        {
            await runtime.EnsureCurrentAsync(stoppingToken);
            while (poll > TimeSpan.Zero)
            {
                await Task.Delay(poll < TimeSpan.FromSeconds(1) ? poll : TimeSpan.FromSeconds(1), stoppingToken);
                try
                {
                    if (runtime.IsBehind || (await catalog.RememberedAsync(poll, stoppingToken) is { } stored && stored != runtime.Current.Generation))
                    {
                        await runtime.EnsureCurrentAsync(stoppingToken);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(exception);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Asking for the generation of the schemas failed; it is asked again.")]
    private partial void LogFailed(Exception exception);
}
