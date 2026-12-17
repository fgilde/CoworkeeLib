using Coworkee.Application;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Application.Setup;
using Coworkee.AspNetCore;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.OData;
using Coworkee.Identity.Permissions;
using Coworkee.Identity.Persistence;
using Coworkee.Identity.Setup;
using Coworkee.Identity.Users;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity;

[DependsOn(typeof(CoworkeeApplicationModule))]
public sealed class CoworkeeIdentityModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddMessagingFromAssembly(typeof(CoworkeeIdentityModule).Assembly);
        services.AddSingleton<IModelContributor, IdentityModelContributor>();
        services.AddSingleton<IPermissionDefinitionContributor, IdentityPermissionDefinitions>();
        services.AddHybridCache();
        services.AddScoped<IPermissionChecker, PermissionChecker>();
        services.AddScoped<Roles.RoleOffer>();
        services.AddScoped<Roles.ActiveRoles>();
        services.AddScoped<Roles.IActiveRoles>(provider => provider.GetRequiredService<Roles.ActiveRoles>());
        services.AddHttpContextAccessor();
        services.AddScoped<Application.Groups.IGroupScope, Groups.GroupScopeService>();
        services.AddScoped<Coworkee.OData.ClientEntities.IClientEntityPartitionPart, Groups.GroupScopePartitionPart>();
        services.TryAddScoped<Roles.IActiveRoleSwitch, Roles.ActiveRoleAlwaysOn>();
        services.AddSingleton<PermissionCache>();
        services.AddSingleton<CustomPermissionDefinitions>();
        services.AddSingleton<IStoredPermissionDefinitions>(provider => provider.GetRequiredService<CustomPermissionDefinitions>());
        services.AddScoped<IInterceptor, PermissionCacheInterceptor>();
        services.AddScoped<IInterceptor, AccessChangeInterceptor>();
        services.AddScoped<Security.SecurityLog>();
        services.AddScoped<Application.Auditing.ISecurityLog>(provider => provider.GetRequiredService<Security.SecurityLog>());
        services.AddScoped<IInterceptor, Security.SecurityEventInterceptor>();
        services.AddScoped<Application.Privacy.IPersonalDataContributor, Security.SecurityEventPersonalData>();
        services.AddScoped<IResourceAccessReader, ResourceAccessReader>();
        services.AddScoped<IUserDirectory, Users.UserDirectory>();
        services.AddScoped<Application.Events.IEventTargetResolver, Events.EventTargetResolver>();
        services.AddScoped<Application.Events.IUserSelectionResolver, Users.Selection.UserSelectionResolver>();
        services.AddScoped<ImpersonationRules>();
        services.AddScoped<Users.AccountGuard>();
        services.AddScoped<Users.AdminReach>();
        services.AddScoped<Users.CreateUserHandler>();
        // wins over the OData module's tenant-wide default in either module order
        services.Replace(ServiceDescriptor.Scoped<Application.Groups.IDataFilterReach, Users.IdentityDataFilterReach>());
        services.Configure<Users.IdentityAdministrationOptions>(context.Configuration.GetSection(Users.IdentityAdministrationOptions.Section));
        services.AddSingleton<ImpersonationTickets>();
        services.AddScoped<Users.Profile.UserChanges>();
        // here, not in the auth server: the API needs RequireAddress and NameEntry for the user fields too
        services.AddOptions<Contracts.Configuration.RegistrationOptions>().Bind(context.Configuration.GetSection(Contracts.Configuration.RegistrationOptions.Section));
        services.AddSingleton<Users.Fields.UserFieldCatalog>();
        services.AddScoped<Users.Fields.UserFieldValidation>();
        services.AddScoped<Coworkee.OData.Transfer.IODataDynamicColumns, Users.Fields.UserFieldColumns>();
        services.AddScoped<IInterceptor>(provider => new CacheTagInterceptor<Users.Fields.UserField>(
            provider.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>(), Users.Fields.UserFieldCatalog.CacheTag));
        services.AddScoped<Application.Privacy.IPersonalDataContributor, Users.Privacy.IdentityPersonalData>();
        services.AddSingleton<IModelContributor, ApiKeys.ApiKeyModel>();
        services.Configure<ApiKeys.ApiKeyOptions>(context.Configuration.GetSection(ApiKeys.ApiKeyOptions.Section));
        // the keys the app host provisions for its tools (n8n) get another year while the app runs
        services.AddHostedService<ApiKeys.ProvisionedApiKeyRenewal>();
        services.AddScoped<Application.Privacy.IPersonalDataContributor, ApiKeys.ApiKeyPersonalData>();
        services.AddScoped<Application.Privacy.IPersonalDataContributor, Sessions.UserSessionPersonalData>();
        services.AddAuthentication()
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiKeys.ApiKeyAuthenticationHandler>(Contracts.Identity.ApiKeyDefaults.Scheme, null);
        services.AddScoped<ITenantDirectory, Users.TenantDirectory>();
        services.AddSingleton<Coworkee.Domain.IRealtimeTopicMapper, IdentityRealtimeTopics>();
        services.AddSingleton<SetupToken>();
        services.AddScoped<Coworkee.Application.Setup.ISetupCheck, DatabaseSetupCheck>();
        services.AddSingleton<SystemStateCache>();
        services.AddIdentityODataSets();
        services.AddScoped<SystemInitializer>();
        services.AddScoped<IdentitySeeder>();
        services.AddSingleton<SeedRunner>();
        services.AddHostedService<SetupTokenAnnouncer>();
        services.AddOptions<SetupGateOptions>();

        services.AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Lockout.MaxFailedAccessAttempts = 10;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
            })
            .AddDefaultTokenProviders()
            .AddErrorDescriber<LocalizedIdentityErrorDescriber>();
        services.AddScoped<Microsoft.AspNetCore.Identity.IPasswordHasher<User>, Users.RehashAwarePasswordHasher>();
        services.ValidateBearerTokens();
        services.AddCoworkeeRedis(context.Configuration);
        services.AddSingleton<SessionStamps>();
        services.AddSingleton<SessionSignal>();
        services.AddHostedService(provider => provider.GetRequiredService<SessionSignal>());
        services.AddScoped<IInterceptor, SessionChangeInterceptor>();
        services.AddScoped<IPreparingInterceptor, NewUserDefaults>();
        services.AddScoped<IUserStore<User>>(provider => new Users.CoworkeeUserStore(provider.GetRequiredService<CoworkeeDbContext>()) { AutoSaveChanges = false });
    }

    public void ConfigureApplication(WebApplication app)
    {
        app.Use(async (httpContext, next) =>
        {
            var path = httpContext.Request.Path;
            var allowed = httpContext.RequestServices.GetRequiredService<IOptions<SetupGateOptions>>().Value.AllowedPrefixes;
            if (path.StartsWithSegments("/api")
                && !allowed.Any(prefix => path.StartsWithSegments(prefix))
                && !await httpContext.RequestServices.GetRequiredService<SystemStateCache>().IsInitializedAsync(httpContext.RequestAborted))
            {
                await TypedResults.Problem(
                    title: "The system has not been set up yet.",
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = "setup_required" })
                    .ExecuteAsync(httpContext);
                return;
            }

            await next(httpContext);
        });

        IdentityEndpoints.Map(app);
    }
}
