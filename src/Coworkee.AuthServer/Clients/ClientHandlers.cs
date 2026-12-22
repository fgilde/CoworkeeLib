using System.Collections.Immutable;
using System.Security.Cryptography;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using FluentValidation;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Coworkee.AuthServer.Clients;

internal sealed class ClientHandlers(
    IOpenIddictApplicationManager applications, HostAccess host, ServiceClientRights rights, Infrastructure.Persistence.CoworkeeDbContext db)
    : IHandler<GetClients, Result<IReadOnlyList<ClientDto>>>,
      IHandler<GetClientPage, Result<Contracts.PagedResult<ClientDto>>>,
      IHandler<CreateClient, Result<ClientSecretDto>>,
      IHandler<UpdateClient, Result<ClientSecretDto>>,
      IHandler<RegenerateClientSecret, Result<ClientSecretDto>>,
      IHandler<DeleteClient, Result>
{
    private static readonly Error NotFound = Error.NotFound("auth.client_not_found", "The client does not exist.");

    private static readonly Error Managed = Error.Conflict("auth.client_managed", "This client comes from the configuration; change it there.");

    private static readonly Error Duplicate = Error.Conflict("auth.client_exists", "A client with this client id exists already.");

    public async Task<Result<IReadOnlyList<ClientDto>>> HandleAsync(GetClients query, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        var clients = new List<ClientDto>();
        await foreach (var application in applications.ListAsync(null, null, cancellationToken))
        {
            clients.Add(await ToDtoAsync(application, cancellationToken));
        }

        return clients.OrderBy(c => c.ClientId, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<Result<Contracts.PagedResult<ClientDto>>> HandleAsync(GetClientPage query, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        var all = db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication<Guid>>().AsNoTracking();
        if (query.Page.Search?.Trim().ToLowerInvariant() is { Length: > 0 } search)
        {
            all = all.Where(a => a.ClientId!.ToLower().Contains(search) || (a.DisplayName != null && a.DisplayName.ToLower().Contains(search))
                || (a.RedirectUris != null && a.RedirectUris.ToLower().Contains(search)));
        }

        var page = query.Page;
        var rows = await all.OrderBy(a => a.ClientId).Skip((page.Page - 1) * page.PageSize).Take(page.PageSize).ToListAsync(cancellationToken);
        var clients = new List<ClientDto>(rows.Count);
        foreach (var application in rows)
        {
            clients.Add(await ToDtoAsync(application, cancellationToken));
        }

        return new Contracts.PagedResult<ClientDto>(clients, await all.CountAsync(cancellationToken), page.Page, page.PageSize);
    }

    public async Task<Result<ClientSecretDto>> HandleAsync(CreateClient command, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        if (await applications.FindByClientIdAsync(command.Client.ClientId.Trim(), cancellationToken) is not null)
        {
            return Duplicate;
        }

        if (await rights.CheckAsync(command.Client, cancellationToken) is { } refused)
        {
            return refused;
        }

        var descriptor = new OpenIddictApplicationDescriptor();
        var secret = Apply(descriptor, command.Client);
        var application = await applications.CreateAsync(descriptor, cancellationToken);
        return new ClientSecretDto(Guid.Parse((await applications.GetIdAsync(application, cancellationToken))!), secret);
    }

    public async Task<Result<ClientSecretDto>> HandleAsync(UpdateClient command, CancellationToken cancellationToken)
    {
        var (application, error) = await EditableAsync(command.Id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (await applications.FindByClientIdAsync(command.Client.ClientId.Trim(), cancellationToken) is { } other
            && await applications.GetIdAsync(other, cancellationToken) != command.Id.ToString())
        {
            return Duplicate;
        }

        if (await rights.CheckAsync(command.Client, cancellationToken) is { } refused)
        {
            return refused;
        }

        var descriptor = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(descriptor, application!, cancellationToken);
        var secret = Apply(descriptor, command.Client);
        // a self-registered client an administrator changed is his now: the retention keeps it
        if (DynamicRegistration.Read(descriptor.Properties.ToImmutableDictionary()) is { Adopted: false } registration)
        {
            descriptor.Properties[DynamicRegistration.Property] = System.Text.Json.JsonSerializer.SerializeToElement(
                registration with { Adopted = true }, System.Text.Json.JsonSerializerOptions.Web);
        }

        await applications.UpdateAsync(application!, descriptor, cancellationToken);
        return new ClientSecretDto(command.Id, secret);
    }

    public async Task<Result<ClientSecretDto>> HandleAsync(RegenerateClientSecret command, CancellationToken cancellationToken)
    {
        var (application, error) = await EditableAsync(command.Id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (!await applications.HasClientTypeAsync(application!, ClientTypes.Confidential, cancellationToken))
        {
            return Error.Conflict("auth.client_public", "Public clients have no secret.");
        }

        var secret = NewSecret();
        await applications.UpdateAsync(application!, secret, cancellationToken);
        return new ClientSecretDto(command.Id, secret);
    }

    public async Task<Result> HandleAsync(DeleteClient command, CancellationToken cancellationToken)
    {
        var (application, error) = await EditableAsync(command.Id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        await applications.DeleteAsync(application!, cancellationToken);
        return Result.Success();
    }

    private async Task<(object? Application, Error? Error)> EditableAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return (null, HostAccess.Forbidden);
        }

        if (await applications.FindByIdAsync(id.ToString(), cancellationToken) is not { } application)
        {
            return (null, NotFound);
        }

        var properties = await applications.GetPropertiesAsync(application, cancellationToken);
        if (properties.ContainsKey(AuthClientSeeder.ManagedProperty))
        {
            return (null, Managed);
        }

        return await rights.HeldAsync(ServiceClient.Roles(properties), ServiceClient.Permissions(properties), cancellationToken) is { } restricted
            ? (null, restricted)
            : (application, null);
    }

    /// <summary>Fills the descriptor from the request; returns a new secret when the client turned confidential.</summary>
    private static string? Apply(OpenIddictApplicationDescriptor descriptor, ClientRequest request)
    {
        string? secret = null;
        if (request.ClientType == ClientTypes.Public)
        {
            descriptor.ClientSecret = null;
        }
        else if (descriptor.ClientType != ClientTypes.Confidential || string.IsNullOrEmpty(descriptor.ClientSecret))
        {
            descriptor.ClientSecret = secret = NewSecret();
        }

        descriptor.ClientId = request.ClientId.Trim();
        descriptor.DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim();
        descriptor.ClientType = request.ClientType;
        descriptor.ConsentType = request.ConsentType;
        descriptor.RedirectUris.Clear();
        descriptor.RedirectUris.UnionWith(request.RedirectUris.Select(u => new Uri(u)));
        descriptor.PostLogoutRedirectUris.Clear();
        descriptor.PostLogoutRedirectUris.UnionWith(request.PostLogoutRedirectUris.Select(u => new Uri(u)));
        descriptor.Permissions.Clear();
        descriptor.Permissions.Add(Permissions.Endpoints.Token);
        descriptor.Permissions.UnionWith(request.GrantTypes.Select(g => Permissions.Prefixes.GrantType + g));
        descriptor.Permissions.UnionWith(request.Scopes.Where(s => s != Scopes.OpenId).Select(s => Permissions.Prefixes.Scope + s));
        descriptor.Requirements.Clear();
        if (request.GrantTypes.Contains(ClientGrantTypes.AuthorizationCode))
        {
            descriptor.Permissions.UnionWith([Permissions.Endpoints.Authorization, Permissions.Endpoints.EndSession, Permissions.ResponseTypes.Code]);
            descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
        }

        var service = request.GrantTypes.Contains(ClientGrantTypes.ClientCredentials);
        ServiceClient.Write(descriptor, service ? request.Roles ?? [] : [], service ? request.Permissions ?? [] : []);
        ClientApp.Of(request.ClientUri, request.LogoUrl, request.Description, request.ShowInLauncher).Write(descriptor);
        return secret;
    }

    private static string NewSecret() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private async Task<ClientDto> ToDtoAsync(object application, CancellationToken cancellationToken)
    {
        var permissions = await applications.GetPermissionsAsync(application, cancellationToken);
        var properties = await applications.GetPropertiesAsync(application, cancellationToken);
        var app = ClientApp.Read(properties);
        return new ClientDto(
            Guid.Parse((await applications.GetIdAsync(application, cancellationToken))!),
            (await applications.GetClientIdAsync(application, cancellationToken))!,
            await applications.GetDisplayNameAsync(application, cancellationToken),
            await applications.GetClientTypeAsync(application, cancellationToken) ?? ClientTypes.Public,
            await applications.GetConsentTypeAsync(application, cancellationToken) ?? ConsentTypes.Implicit,
            [.. await applications.GetRedirectUrisAsync(application, cancellationToken)],
            [.. await applications.GetPostLogoutRedirectUrisAsync(application, cancellationToken)],
            [.. Unprefixed(permissions, Permissions.Prefixes.GrantType)],
            [.. Unprefixed(permissions, Permissions.Prefixes.Scope)],
            properties.ContainsKey(AuthClientSeeder.ManagedProperty),
            ServiceClient.Roles(properties),
            ServiceClient.Permissions(properties),
            app.ClientUri,
            app.LogoUrl,
            app.Description,
            app.ShowInLauncher,
            DynamicRegistration.Read(properties));
    }

    private static IEnumerable<string> Unprefixed(IEnumerable<string> permissions, string prefix) =>
        permissions.Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p[prefix.Length..]);
}
