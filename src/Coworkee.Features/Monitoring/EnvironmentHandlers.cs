using Coworkee.Application.Auditing;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Monitoring;
using Coworkee.Core.Results;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Features.Monitoring;

internal sealed class EnvironmentHandlers(EnvironmentAccess access, EnvironmentSources sources, ISecurityLog securityLog, IConfiguration configuration)
    : IHandler<GetEnvironment, Result<EnvironmentListingDto>>, IHandler<GetEnvironmentValue, Result<EnvironmentValueDto>>
{
    public async Task<Result<EnvironmentListingDto>> HandleAsync(GetEnvironment query, CancellationToken cancellationToken)
    {
        if (await CheckAsync(SecurityActions.EnvironmentViewed, null, cancellationToken) is { } error)
        {
            return error;
        }

        var (_, resources, state) = await sources.LoadAsync(cancellationToken);
        var listing = resources
            .OrderBy(r => r.Kind).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Select(r => new EnvironmentResourceDto(r.Name, r.Kind, r.Image, [.. r.Variables.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).Select(Map)]))
            .ToList();
        await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.EnvironmentViewed, Details: new { state = state.ToString(), resources = listing.Count }), cancellationToken);
        return new EnvironmentListingDto(listing, state, configuration[$"{CoworkeeServicesOptions.Section}:{CoworkeeServicesOptions.Dashboard}:Url"], access.SecondsLeft);
    }

    public async Task<Result<EnvironmentValueDto>> HandleAsync(GetEnvironmentValue query, CancellationToken cancellationToken)
    {
        var details = new { resource = query.Resource, kind = query.Kind.ToString(), name = query.Name, purpose = query.Purpose };
        if (await CheckAsync(SecurityActions.EnvironmentValueRead, details, cancellationToken) is { } error)
        {
            return error;
        }

        var (source, resources, _) = await sources.LoadAsync(cancellationToken);
        // a secret the resource no longer has (listSecrets without it) is missing, not empty
        if (resources.FirstOrDefault(r => r.Kind == query.Kind && r.Name == query.Resource) is not { } resource
            || resource.Variables.FirstOrDefault(v => v.Name == query.Name) is not { } variable
            || (variable.KeyVaultUrl ?? await source.ValueAsync(resource, variable, cancellationToken)) is not { } value)
        {
            return Error.NotFound(EnvironmentErrorCodes.NotFound, "The resource or the variable does not exist.");
        }

        await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.EnvironmentValueRead, Details: details), cancellationToken);
        return new EnvironmentValueDto(value);
    }

    /// <summary>
    /// A plain value goes into the listing; a secret reference or a name that looks like one stays out, so the listing never carries a secret.
    /// A Key Vault reference shows its URL.
    /// </summary>
    internal static EnvironmentVariableDto Map(EnvironmentVariable variable)
    {
        var source = variable.KeyVaultUrl is not null ? EnvironmentValueSource.KeyVault
            : variable.SecretRef is not null ? EnvironmentValueSource.Secret
            : EnvironmentValueSource.Variable;
        var secret = source == EnvironmentValueSource.Secret || (source == EnvironmentValueSource.Variable && SecretNames.LooksSecret(variable.Name, variable.Value));
        var value = source == EnvironmentValueSource.KeyVault ? variable.KeyVaultUrl : secret ? null : variable.Value;
        return new EnvironmentVariableDto(variable.Name, value, secret, source, variable.SecretRef);
    }

    // a refused administrator of another tenant is worth a line in the security log; a sign-in that is only too old is not
    private async Task<Error?> CheckAsync(string action, object? details, CancellationToken cancellationToken)
    {
        var error = await access.CheckAsync(cancellationToken);
        if (error == EnvironmentAccess.SystemAdminOnly || error == EnvironmentAccess.WrongClient)
        {
            await securityLog.WriteAsync(new SecurityLogEntry(action, Succeeded: false, Reason: error == EnvironmentAccess.WrongClient ? "wrong_client" : "system_admin_only",
                Details: details), cancellationToken);
        }

        return error;
    }
}
