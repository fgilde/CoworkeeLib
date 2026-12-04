using Coworkee.Core;
using Coworkee.Core.Results;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace Coworkee.AspNetCore.Http;

internal sealed class CoworkeeExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // a parameter or body the endpoint could not read: 400 (415 for a wrong content type) with the reason, not a 500
        if (exception is BadHttpRequestException bad)
        {
            await TypedResults.Problem(title: bad.Message, statusCode: bad.StatusCode, extensions: new Dictionary<string, object?> { ["code"] = "request.invalid" }).ExecuteAsync(httpContext);
            return true;
        }

        var error = exception switch
        {
            ErrorException carried => carried.Error,
            ValidationException validation => Error.Validation(validation.Errors
                .GroupBy(f => f.PropertyName, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray(), StringComparer.Ordinal)),
            ConcurrencyConflictException conflict => Error.Conflict("concurrency.conflict", conflict.Message),
            ForbiddenException forbidden => Error.Forbidden("auth.forbidden", forbidden.Message),
            UnauthorizedAccessException unauthorized => Error.Unauthorized("auth.required", unauthorized.Message),
            _ => null,
        };

        if (error is null)
        {
            return false;
        }

        await error.ToProblem().ExecuteAsync(httpContext);
        return true;
    }
}
