using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.ApiDocs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Developer;

/// <summary>
/// <c>GET /api/v1/developer/sdks?version=n</c> lists the SDK languages with how to install and call them, and the API versions;
/// <c>GET /api/v1/developer/sdks/{language}?version=n</c> downloads one as a zip. Both follow the rule of the reference UIs (<see cref="ApiDocsAccess"/>).
/// </summary>
internal static class SdkEndpoints
{
    public const string Path = "/api/v1/developer/sdks";

    public static void Map(WebApplication app)
    {
        var versions = app.Services.GetServices<CoworkeeApiVersion>().Select(v => v.Version).Order().ToList();
        app.MapGet(Path, (int? version, HttpContext context) => ListAsync(version ?? 1, versions, context)).AllowAnonymous().ExcludeFromDescription();
        app.MapGet(Path + "/{language}", (string language, int? version, HttpContext context) => DownloadAsync(language, version ?? 1, versions, context))
            .AllowAnonymous().ExcludeFromDescription();
    }

    private static async Task<IResult> ListAsync(int version, IReadOnlyList<int> versions, HttpContext context)
    {
        if (await ApiDocsAccess.RefusedAsync(context) is { } status)
        {
            return Results.Problem(statusCode: status);
        }

        if (Documents(version, versions, context) is not { } documents)
        {
            return UnknownVersion(version, versions);
        }

        var generator = context.RequestServices.GetRequiredService<SdkGenerator>();
        var baseUrl = BaseUrl(context);
        var languages = new List<SdkLanguageDto>();
        foreach (var language in SdkLanguage.All)
        {
            var guide = await generator.GuideAsync(language, version, documents, baseUrl, context.RequestAborted);
            languages.Add(new SdkLanguageDto(language.Id, language.Name, guide.Install, guide.FirstCall, generator.ZipName(language, version)));
        }

        return Results.Ok(new DeveloperSdksDto(languages, versions));
    }

    private static async Task<IResult> DownloadAsync(string id, int version, IReadOnlyList<int> versions, HttpContext context)
    {
        if (await ApiDocsAccess.RefusedAsync(context) is { } status)
        {
            return Results.Problem(statusCode: status);
        }

        if (SdkLanguage.Find(id) is not { } language)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown SDK language",
                detail: $"'{id}' is not an SDK language; supported are {string.Join(", ", SdkLanguage.All.Select(l => l.Id))}.");
        }

        if (Documents(version, versions, context) is not { } documents)
        {
            return UnknownVersion(version, versions);
        }

        var generator = context.RequestServices.GetRequiredService<SdkGenerator>();
        try
        {
            var zip = await generator.PackageAsync(language, version, documents, BaseUrl(context), context.RequestAborted);
            return Results.File(zip, "application/zip", generator.ZipName(language, version));
        }
        catch (TimeoutException e)
        {
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The SDK could not be generated", detail: e.Message);
        }
        catch (Exception e) when (!context.RequestAborted.IsCancellationRequested)
        {
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SdkEndpoints)).LogError(e, "Generating the {Language} SDK failed", language.Id);
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "The SDK could not be generated",
                detail: $"Kiota could not generate the {language.Name} SDK; the server log has the details.");
        }
    }

    private static IOpenApiDocumentProvider? Documents(int version, IReadOnlyList<int> versions, HttpContext context) =>
        versions.Contains(version) ? context.RequestServices.GetKeyedService<IOpenApiDocumentProvider>($"v{version}") : null;

    private static IResult UnknownVersion(int version, IReadOnlyList<int> versions) => Results.Problem(statusCode: StatusCodes.Status400BadRequest,
        title: "Unknown API version", detail: $"The API has no version {version}; it has {string.Join(", ", versions)}.");

    // the app's address: Coworkee:Notifications:PublicAppUrl, else the one the request came in at (through the BFF its forwarded host).
    // Forwarded values count only when they are what they claim: http(s), a plain host[:port], a plain path (the rule of the reference UIs)
    private static string BaseUrl(HttpContext context)
    {
        var request = context.Request;
        var configured = context.RequestServices.GetRequiredService<IConfiguration>()["Coworkee:Notifications:PublicAppUrl"];
        var url = configured is { Length: > 0 }
            ? configured
            : $"{ForwardedProto(request) ?? request.Scheme}://{ForwardedHost(request) ?? request.Host.Value}"
                + (ApiDocs.ForwardedPrefix(context) ?? request.PathBase.Value);
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath.TrimEnd('/')
            : $"{request.Scheme}://{request.Host.Value}";
    }

    private static string? ForwardedProto(HttpRequest request) =>
        First(request.Headers["X-Forwarded-Proto"]) is { } proto && (proto.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || proto.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)) ? proto.ToLowerInvariant() : null;

    // a host name or address with an optional port; "evil@host", "host/path" or "host?x" do not round-trip and are ignored
    private static string? ForwardedHost(HttpRequest request) =>
        First(request.Headers["X-Forwarded-Host"]) is { } value && HostString.FromUriComponent(value) is var host
            && host.ToUriComponent() == value && Uri.CheckHostName(host.Host) != UriHostNameType.Unknown ? value : null;

    private static string? First(Microsoft.Extensions.Primitives.StringValues values) =>
        values.ToString().Split(',')[0].Trim() is { Length: > 0 } first ? first : null;
}
