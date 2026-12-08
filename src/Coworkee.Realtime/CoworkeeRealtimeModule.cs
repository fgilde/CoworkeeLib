using Coworkee.Application;
using Coworkee.Application.Status;
using Coworkee.AspNetCore;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime.Status;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Realtime;

[DependsOn(typeof(CoworkeeApplicationModule))]
public sealed class CoworkeeRealtimeModule : CoworkeeModule, IWebModule
{
    public const string RedisConnectionStringName = CoworkeeRedis.ConnectionStringName;

    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        var signalR = services.AddSignalR();
        if (CoworkeeRedis.ConnectionString(context.Configuration) is { } redis)
        {
            signalR.AddStackExchangeRedis(redis, options => options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("coworkee"));
            services.AddCoworkeeRedis(context.Configuration);
            if (string.Equals(context.Configuration[RedisDistributedLock.ProviderSetting], "Redis", StringComparison.OrdinalIgnoreCase))
            {
                services.AddSingleton<IDistributedLock, RedisDistributedLock>();
            }
        }

        services.AddMessagingFromAssembly(typeof(CoworkeeRealtimeModule).Assembly);
        services.AddSingleton<Application.Authorization.IPermissionDefinitionContributor, RealtimePermissionDefinitions>();
        services.AddSingleton<IRealtimePublisher, RealtimePublisher>();
        services.AddSingleton<RealtimeConnections>();
        services.AddSystemStatus<RealtimeStatus>().AddSystemStatus<CacheStatus>();
        services.AddSingleton<RealtimePresence>();
        services.AddHostedService(provider => provider.GetRequiredService<RealtimePresence>());
        services.AddSingleton<RealtimeAccessSignal>();
        services.AddHostedService(provider => provider.GetRequiredService<RealtimeAccessSignal>());
        services.AddScoped<RealtimeChangeSink>();
        services.AddScoped<Infrastructure.Changes.IEntityChangeSink>(provider => provider.GetRequiredService<RealtimeChangeSink>());
        services.AddScoped<RealtimeEvents>();
        services.AddScoped<UserPresence>();
        services.AddOptions<UserStatusOptions>().BindConfiguration(UserStatusOptions.Section);
        services.AddSingleton<IModelContributor, UserStatusModelContributor>();
        services.AddScoped<Application.Privacy.IPersonalDataContributor, UserStatusPersonalData>();
        services.AddScoped<IRealtimeTopicAuthorizer, UserTopicAuthorizer>();
        services.AddScoped<IRealtimeTopicAuthorizer, GlobalTopicAuthorizer>();
        services.AddScoped<IRealtimeTopicAuthorizer, TenantTopicAuthorizer>();
        services.AddScoped<IRealtimeTopicAuthorizer, EntityTopicAuthorizer>();
    }

    public void ConfigureApplication(WebApplication app)
    {
        // SignalR's browser client negotiates with credentials
        app.MapHub<RealtimeHub>(RealtimeHubMethods.Path).RequireCors(CoworkeeCors.WithCredentials);
        var api = app.MapCoworkeeApi("/api/v1/realtime").WithTags("Realtime").RequireAuthorization();
        api.MapGet("/presence", async (UserPresence presence, ICurrentUser user, CancellationToken ct) =>
            TypedResults.Ok((await presence.VisibleAsync(user.TenantId, ct)).Select(p => p.UserId)));
        api.MapGet("/presence/users", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetPresenceQuery(), ct).ToHttpResult());
        api.MapGet("/status", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetUserStatusQuery(), ct).ToHttpResult());
        api.MapPut("/status", (SetUserStatusRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SetUserStatusCommand(body.Status, body.Text, body.Until), ct).ToHttpResult());
        api.MapPut("/status/away", (SetUserAwayRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SetUserAwayCommand(body.Away), ct).ToHttpResult());
        Watch.RealtimeWatchEndpoints.Map(api);
    }
}
