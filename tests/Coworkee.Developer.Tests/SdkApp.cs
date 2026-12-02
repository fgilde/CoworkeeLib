using System.IO.Compression;
using System.Security.Claims;
using Coworkee.Application.Authorization;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Core.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Developer.Tests;

/// <summary>A host with the developer module and a small API in two versions; header <c>X-Test-User</c> signs in, <c>X-Test-Docs</c> grants the docs permission.</summary>
internal static class SdkApp
{
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<WebApplication> StartAsync(string environment = "Development", bool portal = true, bool publicDocs = false, Dictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Configuration[$"{ApiDocsOptions.Section}:Portal"] = portal.ToString();
        foreach (var (key, value) in settings ?? [])
        {
            builder.Configuration[key] = value;
        }

        builder.AddCoworkee<ShopModule>();
        builder.Services.AddCoworkeeApiVersion(2);
        builder.Services.AddSingleton<IApiDocsAccess>(new Docs(publicDocs));
        builder.Services.AddScoped<IPermissionChecker, HeaderPermissions>();
        var app = builder.Build();
        // the SDK names come from it; set after the build, which looks for controllers in the assembly of that name
        app.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>().ApplicationName = "Shop.Api";
        try
        {
            app.Use((context, next) =>
            {
                if (context.Request.Headers.ContainsKey("X-Test-User"))
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "Test"));
                }

                return next(context);
            });
            app.UseCoworkee();
            await app.StartAsync(Ct);
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    public static HttpClient SignedIn(this WebApplication app, bool permission = true)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Test-User", "1");
        if (permission)
        {
            client.DefaultRequestHeaders.Add("X-Test-Docs", "1");
        }

        return client;
    }

    public static SdkGenerator Generator(this WebApplication app) => app.Services.GetRequiredService<SdkGenerator>();

    public static async Task<Dictionary<string, string>> ZipAsync(this HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        await using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync(Ct));
        var files = new Dictionary<string, string>();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(await entry.OpenAsync(Ct));
            files[entry.FullName] = await reader.ReadToEndAsync(Ct);
        }

        return files;
    }

    // Size: a nullable enum, which the OpenAPI 3.1 document writes as oneOf null and the enum's schema (with null among its values)
    public sealed record ThingDto(Guid Id, string Name, int Count, ThingSize? Size = null);

    public enum ThingSize
    {
        Small,
        Large,
    }

    private sealed class Docs(bool open) : IApiDocsAccess
    {
        public Task<bool> IsPublicAsync(CancellationToken cancellationToken) => Task.FromResult(open);
    }

    private sealed class HeaderPermissions(Microsoft.AspNetCore.Http.IHttpContextAccessor http) : IPermissionChecker
    {
        public Task<IReadOnlyCollection<string>> GetGrantedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken) =>
            Task.FromResult(permission == Contracts.ApiDocs.ApiDocsPermissions.View && http.HttpContext!.Request.Headers.ContainsKey("X-Test-Docs"));

        public Task<bool> IsGrantedAsync(string permission, string resourceType, Guid resourceId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyCollection<Guid>> GetGrantedResourcesAsync(string permission, string resourceType, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [DependsOn(typeof(CoworkeeDeveloperModule))]
    private sealed class ShopModule : CoworkeeModule, IWebModule
    {
        public void ConfigureApplication(WebApplication app)
        {
            var v1 = app.MapCoworkeeApi("/api/v1/things");
            v1.MapGet("/", () => new[] { new ThingDto(Guid.NewGuid(), "One", 1) });
            v1.MapGet("/{id:guid}", (Guid id) => new ThingDto(id, "One", 1));
            v1.MapPost("/", (ThingDto thing) => thing);
            app.MapCoworkeeApi("/api/v2/parcels").MapGet("/", () => new[] { new ThingDto(Guid.NewGuid(), "Two", 2) });
        }
    }
}
