using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Infrastructure.Versioning;
using Coworkee.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Theming;

[DependsOn(typeof(CoworkeeSettingsModule))]
public sealed class CoworkeeThemingModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddMessagingFromAssembly(typeof(CoworkeeThemingModule).Assembly);
        services.AddSingleton<ThemeModelContributor>();
        services.AddSingleton<IModelContributor>(provider => provider.GetRequiredService<ThemeModelContributor>());
        services.AddSingleton<IVersionedTypeContributor>(provider => provider.GetRequiredService<ThemeModelContributor>());
        services.AddSingleton<IPermissionDefinitionContributor, ThemePermissionDefinitions>();
        services.AddSingleton<ISettingDefinitionContributor, ThemeSettingDefinitions>();
        services.AddScoped<Coworkee.Application.Setup.ISetupStep, ThemeSetupStep>();
        services.AddOptions<ThemingOptions>().ValidateOnStart();
        services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<ThemingOptions>, ThemingOptionsValidation>();
        if (context.Configuration.GetValue($"{AuthServerOptions.Section}:{nameof(AuthServerOptions.AllowDesignChanges)}", true))
        {
            services.AddCoworkeeAppConfiguration<SignInDesign>(context.Configuration, SignInDesign.Section, "Sign-in page");
        }
        else
        {
            services.Configure<SignInDesign>(context.Configuration.GetSection(SignInDesign.Section));
        }

        services.Configure<KeycloakThemeOptions>(context.Configuration.GetSection(KeycloakThemeOptions.Section));
        // the auth server's address for the thumbnails of the sign-in templates
        services.AddOptions<AccountOptions>().BindConfiguration(AccountOptions.Section);
        services.AddSingleton<KeycloakThemeSync>();
        services.AddHostedService(provider => provider.GetRequiredService<KeycloakThemeSync>());
        services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, KeycloakThemeInterceptor>();

        services.Configure<Coworkee.Application.Setup.SetupGateOptions>(options =>
        {
            // the setup page is themed and offers the built-in themes
            options.AllowedPrefixes.Add("/api/v1/themes/current");
            options.AllowedPrefixes.Add("/api/v1/themes/built-in");
            options.AllowedPrefixes.Add("/api/v1/themes/loading-screen");
        });
    }

    public void ConfigureApplication(WebApplication app)
    {
        var themes = app.MapCoworkeeApi("/api/v1/themes").WithTags("Themes");
        themes.MapGet("/current", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetCurrentTheme(), ct).ToHttpResult()).AllowAnonymous();
        themes.MapGet("/loading-screen", (Guid? themeId, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetLoadingScreen(themeId), ct).ToHttpResult()).AllowAnonymous();
        themes.MapGet("/built-in", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetBuiltInThemes(), ct).ToHttpResult()).AllowAnonymous();
        var managed = themes.MapGroup(string.Empty).RequireAuthorization();
        managed.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetThemes(), ct).ToHttpResult());
        managed.MapPost("/", (ThemeRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateTheme(body), ct).ToHttpResult());
        managed.MapPut("/{id:guid}", (Guid id, ThemeRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new UpdateTheme(id, body), ct).ToHttpResult());
        managed.MapDelete("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteTheme(id), ct).ToHttpResult());
        managed.MapPost("/{id:guid}/reset", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new ResetTheme(id), ct).ToHttpResult());
        managed.MapPut("/{id:guid}/published", (Guid id, [Microsoft.AspNetCore.Mvc.FromBody] bool published, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SetThemePublished(id, published), ct).ToHttpResult());
        managed.MapPost("/{id:guid}/default", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new SetDefaultTheme(id), ct).ToHttpResult());
        managed.MapGet("/keycloak", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetKeycloakThemeStatus(), ct).ToHttpResult());
        managed.MapPost("/keycloak/apply", (IDispatcher d, CancellationToken ct) => d.SendAsync(new ApplyKeycloakTheme(), ct).ToHttpResult());
        managed.MapGet("/sign-in-templates", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetSignInTemplates(), ct).ToHttpResult());
    }
}
