using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Coworkee.AuthServer;

/// <summary>
/// Writes the clients and API scopes of the configuration to the OpenIddict stores at startup. They carry <see cref="ManagedProperty"/>:
/// the admin pages show them read-only, the configuration stays their source, and those it no longer names are removed.
/// </summary>
public sealed partial class AuthClientSeeder(IServiceScopeFactory scopes, IOptions<AuthServerOptions> options, ILogger<AuthClientSeeder> logger) : IHostedService, IDisposable
{
    public const string ManagedProperty = "coworkee_managed";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var client in options.Value.Clients)
        {
            var descriptor = Describe(client);
            if (await manager.FindByClientIdAsync(client.ClientId, cancellationToken) is { } existing)
            {
                await manager.UpdateAsync(existing, descriptor, cancellationToken);
            }
            else
            {
                await manager.CreateAsync(descriptor, cancellationToken);
            }
        }

        // created once, never updated: an administrator may change it; not managed, so the cleanup below leaves it as it leaves clients made by hand
        if (options.Value.McpClient is { Enabled: true } mcp && await manager.FindByClientIdAsync(mcp.ClientId, cancellationToken) is null)
        {
            await manager.CreateAsync(DescribeMcp(mcp, options.Value), cancellationToken);
        }

        var scopeManager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        foreach (var (name, resource) in options.Value.ApiScopes)
        {
            var descriptor = new OpenIddictScopeDescriptor { Name = name, DisplayName = name, Resources = { resource } };
            descriptor.Properties[ManagedProperty] = JsonSerializer.SerializeToElement(true);
            if (await scopeManager.FindByNameAsync(name, cancellationToken) is { } existing)
            {
                await scopeManager.UpdateAsync(existing, descriptor, cancellationToken);
            }
            else
            {
                await scopeManager.CreateAsync(descriptor, cancellationToken);
            }
        }

        await RemoveStaleAsync(options.Value.Clients.Select(c => c.ClientId), manager.ListAsync, manager.GetClientIdAsync, manager.GetPropertiesAsync, manager.DeleteAsync, cancellationToken);
        await RemoveStaleAsync(options.Value.ApiScopes.Keys, scopeManager.ListAsync, scopeManager.GetNameAsync, scopeManager.GetPropertiesAsync, scopeManager.DeleteAsync, cancellationToken);
    }

    // only what the configuration wrote before: clients and scopes added in the admin pages stay
    private static async Task RemoveStaleAsync(
        IEnumerable<string> configured,
        Func<int?, int?, CancellationToken, IAsyncEnumerable<object>> list,
        Func<object, CancellationToken, ValueTask<string?>> name,
        Func<object, CancellationToken, ValueTask<System.Collections.Immutable.ImmutableDictionary<string, JsonElement>>> properties,
        Func<object, CancellationToken, ValueTask> delete,
        CancellationToken cancellationToken)
    {
        var keep = configured.ToHashSet(StringComparer.Ordinal);
        var stale = new List<object>();
        await foreach (var item in list(null, null, cancellationToken))
        {
            if ((await properties(item, cancellationToken)).ContainsKey(ManagedProperty) && !keep.Contains(await name(item, cancellationToken) ?? string.Empty))
            {
                stale.Add(item);
            }
        }

        foreach (var item in stale)
        {
            await delete(item, cancellationToken);
        }
    }

    private readonly CancellationTokenSource _stopping = new();
    private Task _retry = Task.CompletedTask;

    /// <summary>How long a failed seed waits before the next try; the database may still be migrating (Container Apps start every service at once).</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(15);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!await TrySeedAsync(cancellationToken))
        {
            _retry = RetryAsync(_stopping.Token);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        await _retry.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    public void Dispose() => _stopping.Dispose();

    // until the schema exists: the clients are the sign-in of every app, a single failed try at start would leave them out until the next restart
    private async Task RetryAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (await TrySeedAsync(cancellationToken))
            {
                LogSeedRecovered();
                return;
            }
        }
    }

    private async Task<bool> TrySeedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SeedAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogSeedFailed(exception);
            return false;
        }
    }

    private static OpenIddictApplicationDescriptor Describe(AuthClientOptions client)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = client.ClientId,
            DisplayName = client.DisplayName ?? client.ClientId,
            ClientSecret = client.ClientSecret,
            ClientType = string.IsNullOrEmpty(client.ClientSecret) ? ClientTypes.Public : ClientTypes.Confidential,
            ConsentType = ConsentTypes.Implicit,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.EndSession,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
                Permissions.Scopes.Profile,
                Permissions.Scopes.Roles,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        descriptor.Properties[ManagedProperty] = JsonSerializer.SerializeToElement(true);
        if (client.SystemAdministratorsOnly)
        {
            descriptor.Properties[AuthEndpoints.SystemAdministratorsOnlyProperty] = JsonSerializer.SerializeToElement(true);
        }

        if (client.Permission is { Length: > 0 } permission)
        {
            descriptor.Properties[AuthEndpoints.PermissionProperty] = JsonSerializer.SerializeToElement(permission);
        }

        if (client.AllowImpersonation)
        {
            descriptor.Properties[AuthImpersonation.AllowedProperty] = JsonSerializer.SerializeToElement(true);
        }

        Clients.ClientApp.Of(client.ClientUri, client.LogoUrl, client.Description, client.ShowInLauncher).Write(descriptor);

        foreach (var scope in client.Scopes)
        {
            descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
        }

        foreach (var uri in client.RedirectUris)
        {
            descriptor.RedirectUris.Add(new Uri(uri));
        }

        foreach (var uri in client.PostLogoutRedirectUris)
        {
            descriptor.PostLogoutRedirectUris.Add(new Uri(uri));
        }

        return descriptor;
    }

    /// <summary>The public client of remote MCP clients: PKCE, authorization code and refresh token, the standard scopes and the API scopes, explicit consent.</summary>
    internal static OpenIddictApplicationDescriptor DescribeMcp(McpClientOptions mcp, AuthServerOptions options)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = mcp.ClientId,
            DisplayName = mcp.DisplayName,
            ClientType = ClientTypes.Public,
            // any MCP server may name this client id: the user confirms each connection, as for a self-registered client
            ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.EndSession,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
                Permissions.Scopes.Profile,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var scope in McpScopes(mcp, options))
        {
            descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
        }

        foreach (var uri in mcp.RedirectUris is { Count: > 0 } configured ? configured : [.. McpClientOptions.DefaultRedirectUris])
        {
            descriptor.RedirectUris.Add(new Uri(uri));
        }

        Clients.ClientApp.Of(null, null, null, showInLauncher: false).Write(descriptor);
        return descriptor;
    }

    /// <summary>The API scopes of the MCP client: the configured ones, else those named like their resource (<c>{app}_api</c>, not aliases or tools' scopes).</summary>
    internal static IReadOnlyList<string> McpScopes(McpClientOptions mcp, AuthServerOptions options) =>
        mcp.Scopes is { Count: > 0 } configured ? configured : [.. options.ApiScopes.Where(s => s.Key == s.Value).Select(s => s.Key)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seeding OpenID Connect clients failed; trying again shortly")]
    private partial void LogSeedFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "OpenID Connect clients seeded after an earlier failure")]
    private partial void LogSeedRecovered();
}
