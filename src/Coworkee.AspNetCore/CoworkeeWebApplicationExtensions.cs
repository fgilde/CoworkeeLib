using System.Globalization;
using System.Text.Json.Serialization;
using Coworkee.AspNetCore.ApplicationServices;
using Coworkee.AspNetCore.Http;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.AspNetCore.Security;
using Coworkee.Core.Diagnostics;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore;

public static class CoworkeeWebApplicationExtensions
{
    /// <summary>OpenAPI document and reference UIs outside Development (they describe every endpoint, so production keeps them off by default); see <see cref="ApiDocsOptions"/>.</summary>
    public const string OpenApiSetting = "Coworkee:OpenApi:Enabled";

    public static WebApplicationBuilder AddCoworkee<TRoot>(this WebApplicationBuilder builder)
        where TRoot : CoworkeeModule
    {
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSecretPathRedaction();
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.Configure<CoworkeeRateLimitOptions>(builder.Configuration.GetSection(CoworkeeRateLimitOptions.Section));
        builder.Services.Configure<Contracts.Configuration.CoworkeeServicesOptions>(builder.Configuration.GetSection(Contracts.Configuration.CoworkeeServicesOptions.Section));
        builder.Services.Configure<Contracts.Configuration.CoworkeeAspireUIOptions>(builder.Configuration.GetSection(Contracts.Configuration.CoworkeeAspireUIOptions.Section));
        // a bad entry stops the start instead of failing the first request
        builder.Services.AddOptions<Contracts.Configuration.ForwardedHeadersTrustOptions>()
            .Bind(builder.Configuration.GetSection(Contracts.Configuration.ForwardedHeadersTrustOptions.Section))
            // read as TrustedProxies parses them (IpRange.ParseList): an entry may list ranges, an empty one is skipped
            .Validate(o => o.TrustedProxies.SelectMany(p => (p ?? "").Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .All(p => Contracts.Net.IpRange.TryParse(p, out _)),
                $"{Contracts.Configuration.ForwardedHeadersTrustOptions.Section}:TrustedProxies holds an entry that is no IP address or range.")
            .ValidateOnStart();
        builder.Services.TryAddSingleton<Http.TrustedProxies>();
        builder.Services.AddCoworkeeCors(builder.Configuration);
        builder.Services.AddRateLimiter(_ => { });
        builder.Services.AddOptions<RateLimiterOptions>().Configure<IOptions<CoworkeeRateLimitOptions>>(CoworkeeRateLimiter.Configure);
        var modules = builder.Services.AddCoworkeeModules<TRoot>(builder.Configuration);
        // modules replace these: Coworkee.Settings with the stored rules, Coworkee.Realtime with Redis counters
        builder.Services.AddHybridCache();
        builder.Services.TryAddSingleton<IRateLimitRuleSource, ConfiguredRateLimitRules>();
        builder.Services.TryAddSingleton<IRateLimitCounters>(provider => new MemoryRateLimitCounters(provider.GetService<TimeProvider>() ?? TimeProvider.System,
            provider.GetRequiredService<IOptions<CoworkeeRateLimitOptions>>().Value.MaxMemoryCounters, provider.GetRequiredService<ILogger<MemoryRateLimitCounters>>()));
        builder.Services.AddCoworkeeApplicationServices(modules.Select(m => m.GetType().Assembly));
        builder.Services.AddControllers().ConfigureApplicationPartManager(parts =>
        {
            foreach (var assembly in modules.Select(m => m.GetType().Assembly).Distinct().Where(a => parts.ApplicationParts.All(p => p.Name != a.GetName().Name)))
            {
                parts.ApplicationParts.Add(new AssemblyPart(assembly));
            }
        });
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<CoworkeeExceptionHandler>();
        // a parameter the endpoint cannot read ("?ruleId=abc") throws in every environment, so the handler answers 400 with the reason (Development threw into a 500, Production sent 400 without one)
        builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        builder.Services.AddApiVersioning(options =>
        {
            options.ApiVersionReader = new PathApiVersionReader();
            options.AssumeDefaultVersionWhenUnspecified = true;
        });
        builder.Services.AddCoworkeeApiVersion(1);
        builder.Services.AddSingleton<Application.Authorization.IPermissionDefinitionContributor, ApiDocsPermissionDefinitions>();
        if (PdfTools.Url(builder.Configuration) is not null)
        {
            builder.Services.AddSingleton<Application.Authorization.IPermissionDefinitionContributor, PdfToolsPermissionDefinitions>();
        }

        builder.Services.AddSingleton(services => ApiDocsOptions.From(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()));
        return builder;
    }

    /// <summary>Messages (validation and others) follow Accept-Language; number and date formats stay English.</summary>
    private static readonly RequestLocalizationOptions RequestCultures = new()
    {
        DefaultRequestCulture = new RequestCulture("en"),
        SupportedCultures = [new CultureInfo("en")],
        SupportedUICultures = CultureInfo.GetCultures(CultureTypes.AllCultures).Where(c => c.Name.Length > 0).ToList(),
    };

    public static WebApplication UseCoworkee(this WebApplication app)
    {
        app.UseExceptionHandler();
        // before the modules: the auth server answers discovery and token requests in its authentication handler
        app.UseCors(CoworkeeCors.Policy);
        app.UseRequestLocalization(RequestCultures);
        var modules = app.Services.GetRequiredService<IReadOnlyList<CoworkeeModule>>();
        foreach (var module in modules.OfType<IWebModule>())
        {
            module.ConfigureApplication(app);
        }

        app.MapCoworkeeApplicationServices();
        app.MapCoworkeeRequests(modules.Select(m => m.GetType().Assembly));
        app.MapControllers();

        app.UseAuthentication();
        app.UseAuthorization();
        if (app.Services.GetRequiredService<IOptions<CoworkeeRateLimitOptions>>().Value.Enabled)
        {
            app.UseRateLimiter();
            app.UseMiddleware<CoworkeeRateLimitMiddleware>();
        }

        if (PdfTools.Url(app.Configuration) is { } pdfTools)
        {
            PdfTools.Map(app, pdfTools);
        }

        if (app.Services.GetRequiredService<ApiDocsOptions>() is { Enabled: true } docs)
        {
            app.MapOpenApi();
            ApiDocs.Map(app, docs);
        }

        return app;
    }

    /// <summary>For worker hosts (background jobs only): the modules' services run, but no module endpoints, dashboards or OpenAPI are mapped.</summary>
    public static WebApplication UseCoworkeeWorker(this WebApplication app)
    {
        app.UseExceptionHandler();
        return app;
    }
}
