using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Coworkee.Ide;

/// <summary>
/// Only the IDE that started the host drives it: the token of the url (once) becomes an HttpOnly cookie, every request without it gets 403.
/// The cookie is named per port: cookies ignore the port, and two hosts on 127.0.0.1 (two Rider projects share one browser) would overwrite each other's.
/// </summary>
public sealed class IdeTokenMiddleware(RequestDelegate next, string token)
{
    public static string Cookie(int port) => $"coworkee-ide-{port}";

    private readonly byte[] _token = Encoding.UTF8.GetBytes(token);

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Query.TryGetValue("token", out var query))
        {
            if (!Matches(query.ToString()))
            {
                return Forbidden(context);
            }

            context.Response.Cookies.Append(Cookie(context.Connection.LocalPort), token, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/" });
            // the rest of the query stays (the IDE opens a page such as /entities/new?module=Sales with the token)
            var rest = QueryString.Create(context.Request.Query.Where(q => q.Key != "token"));
            context.Response.Redirect(context.Request.PathBase + context.Request.Path + rest);
            return Task.CompletedTask;
        }

        return context.Request.Cookies.TryGetValue(Cookie(context.Connection.LocalPort), out var cookie) && Matches(cookie) ? next(context) : Forbidden(context);
    }

    private bool Matches(string? value) => value is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), _token);

    private static Task Forbidden(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
