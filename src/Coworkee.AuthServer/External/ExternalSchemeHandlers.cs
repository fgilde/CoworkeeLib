using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

/// <summary>The authentication handler that signs in with providers of a type, and its options.</summary>
public sealed record ExternalSchemeHandler(ExternalProviderType Type, Type HandlerType, Type OptionsType);

/// <summary>Drops the options a handler built for a scheme, so a changed provider is configured anew.</summary>
public interface IExternalSchemeOptionsCache
{
    void Forget(string scheme);
}

public static class ExternalSchemeHandlers
{
    /// <summary>
    /// Signs in with providers of <paramref name="type"/> through <typeparamref name="THandler"/>: the auth server registers a scheme per such provider at runtime and
    /// <paramref name="configure"/> sets up its options. Register the handler's own <see cref="IPostConfigureOptions{TOptions}"/> as well.
    /// </summary>
    public static IServiceCollection AddExternalSchemeHandler<THandler, TOptions>(
        this IServiceCollection services, ExternalProviderType type, Action<TOptions, EffectiveProvider> configure)
        where THandler : class, IAuthenticationHandler
        where TOptions : AuthenticationSchemeOptions, new()
    {
        services.AddSingleton(new ExternalSchemeHandler(type, typeof(THandler), typeof(TOptions)));
        services.AddSingleton(new ExternalSchemeConfigurator<TOptions>(type, configure));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<TOptions>, ExternalSchemeOptionsSetup<TOptions>>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IExternalSchemeOptionsCache, ExternalSchemeOptionsCache<TOptions>>());
        return services;
    }
}

internal sealed record ExternalSchemeConfigurator<TOptions>(ExternalProviderType Type, Action<TOptions, EffectiveProvider> Configure);

/// <summary>Configures the options of a provider's scheme; only the auth server has <see cref="ExternalSchemes"/>, other hosts leave the options alone.</summary>
internal sealed class ExternalSchemeOptionsSetup<TOptions>(IServiceProvider services, IEnumerable<ExternalSchemeConfigurator<TOptions>> configurators)
    : IConfigureNamedOptions<TOptions>
    where TOptions : class
{
    public void Configure(TOptions options)
    {
    }

    public void Configure(string? name, TOptions options)
    {
        if (name is null || services.GetService<ExternalSchemes>()?.Find(name) is not { } provider)
        {
            return;
        }

        foreach (var configurator in configurators.Where(c => c.Type == provider.Options.Type))
        {
            configurator.Configure(options, provider);
        }
    }
}

internal sealed class ExternalSchemeOptionsCache<TOptions>(IOptionsMonitorCache<TOptions> cache) : IExternalSchemeOptionsCache
    where TOptions : class
{
    public void Forget(string scheme) => cache.TryRemove(scheme);
}
