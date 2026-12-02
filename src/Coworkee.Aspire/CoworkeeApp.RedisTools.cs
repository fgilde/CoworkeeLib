using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Redis;
using Nextended.Aspire.Hosting.WebDataStudio;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The version of Redis Commander's image; Aspire's own default is <c>latest</c>.</summary>
    public const string RedisCommanderTag = "0.9.1";

    private IResourceBuilder<RedisCommanderResource>? _redisCommander;
    private IResourceBuilder<RedisInsightResource>? _redisInsight;

    /// <summary>Aspire's Redis Commander and RedisInsight of <see cref="CoworkeeAppOptions.UseRedisCommander"/> and <c>UseRedisInsight</c>, and Redis in WebDataStudio.</summary>
    private void AddRedisTools(IResourceBuilder<RedisResource> redis)
    {
        if (Options.RedisCommanderServer is { } commander && Deploys(CoworkeeTools.RedisCommander))
        {
            redis.WithRedisCommander(c =>
            {
                _redisCommander = c.WithImageTag(RedisCommanderTag);
                if (Publishing)
                {
                    // Aspire sets REDIS_HOSTS only when it starts the container itself
                    var endpoint = redis.Resource.PrimaryEndpoint;
                    c.WithEnvironment("REDIS_HOST", endpoint.Property(EndpointProperty.Host))
                        .WithEnvironment("REDIS_PORT", endpoint.Property(EndpointProperty.TargetPort))
                        .WithEnvironment("REDIS_PASSWORD", redis.Resource.PasswordParameter!);
                }

                commander(c);
            }, CoworkeeTools.RedisCommander);
        }

        if (Options.RedisInsightServer is { } insight && Deploys(CoworkeeTools.RedisInsight))
        {
            redis.WithRedisInsight(i =>
            {
                _redisInsight = i;
                if (Publishing)
                {
                    // Aspire hands the ports of the Redis servers over as numbers, which the publishers refuse
                    i.WithEnvironment(context =>
                    {
                        foreach (var (name, port) in context.EnvironmentVariables.Where(e => e.Value is int).ToList())
                        {
                            context.EnvironmentVariables[name] = ((int)port).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        }
                    });
                }

                insight(i);
            }, CoworkeeTools.RedisInsight);
        }

        WebDataStudio?.WithReference(redis, "REDIS", WebDataStudioEngine.Redis);
        AddRedisToolsSignIn();
    }

    // with the Redis container or with the auth server, whichever comes last
    private void AddRedisToolsSignIn()
    {
        if (AuthServer is null)
        {
            return;
        }

        if (_redisCommander is { } commander)
        {
            AddSignInProxy(CoworkeeTools.RedisCommander, "Redis Commander", commander.GetEndpoint("http"));
        }

        if (_redisInsight is { } insight)
        {
            AddSignInProxy(CoworkeeTools.RedisInsight, "RedisInsight", insight.GetEndpoint("http"));
        }
    }
}
