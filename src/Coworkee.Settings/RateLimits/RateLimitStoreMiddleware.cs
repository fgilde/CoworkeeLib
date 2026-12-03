using System.Data.Common;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Settings.RateLimits;

/// <summary>
/// Around the save of the rate limit requests that read or write <c>cw.RateLimits</c>: before the app added the migration they answer a clear 409
/// (the built-in rules still apply, <see cref="StoredRateLimitRules"/>), and a first change of a built-in rule that loses the race for its row (two
/// first changes at once both insert, the unique index refuses the second) runs once more and changes the row the other one stored.
/// </summary>
internal sealed class RateLimitStoreMiddleware(IServiceProvider services) : IRequestMiddleware
{
    internal static readonly Error TableMissing = Error.Conflict("rate_limits.table_missing",
        "The table of the rate limit rules is missing: add a migration and apply it (coworkee migrations add RateLimits).");

    // outside the validation (an audience rule's validator reads the table) and the unit of work (whose save writes it)
    public int Order => MiddlewareOrder.Validation - 1;

    public async Task<TResult> InvokeAsync<TRequest, TResult>(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken cancellationToken)
        where TRequest : IRequest<TResult>
    {
        if (request is not (GetRateLimitRules or CreateRateLimitRule or UpdateRateLimitRule or DeleteRateLimitRule or UpdateBuiltInRateLimit or ResetBuiltInRateLimit))
        {
            return await next();
        }

        try
        {
            try
            {
                return await next();
            }
            catch (DbUpdateException exception) when (request is UpdateBuiltInRateLimit && !IsMissingTable(exception))
            {
                // the request runs on its own (an endpoint or a tool call), so nothing else is tracked that the clear could drop
                services.GetRequiredService<CoworkeeDbContext>().ChangeTracker.Clear();
                return await next();
            }
        }
        catch (Exception exception) when (IsMissingTable(exception))
        {
            if (ResultFactory.TryCreateFailure<TResult>(TableMissing, out var failed))
            {
                return failed;
            }

            throw;
        }
    }

    // PostgreSQL 42P01, SQL Server 208, SQLite "no such table"; a save wraps it in a DbUpdateException
    internal static bool IsMissingTable(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is DbException db && (db.SqlState == "42P01" || db.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase)
                || db.Message.Contains("Invalid object name", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
