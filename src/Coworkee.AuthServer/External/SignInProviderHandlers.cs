using Coworkee.Application.Messaging;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

internal sealed class SignInProviderHandlers(
    CoworkeeDbContext db, HostAccess host, SettingProtector protector, IOptions<AccountOptions> account, IEnumerable<ExternalSchemeHandler> handlers,
    ISettingProvider settings, ISettingDefinitionManager definitions, IConfiguration configuration)
    : IHandler<GetSignInProviders, Result<SignInProvidersDto>>,
      IHandler<CreateSignInProvider, Result<SignInProviderDto>>,
      IHandler<UpdateSignInProvider, Result<SignInProviderDto>>,
      IHandler<SetSignInProviderLabel, Result<SignInProviderDto>>,
      IHandler<ReorderSignInProviders, Result>,
      IHandler<DeleteSignInProvider, Result>
{
    private static readonly Error NotFound = Error.NotFound("sign_in.provider_not_found", "The sign-in provider does not exist.");

    private static readonly Error FromCode = Error.Conflict("sign_in.provider_from_code", "This sign-in provider comes from the code or configuration; change it there.");

    private static readonly Error Exists = Error.Conflict("sign_in.provider_exists", "A sign-in provider with this scheme exists already.");

    private static readonly Error LastMethod = Error.Conflict("sign_in.last_method", "Keep at least one way to sign in.");

    private DbSet<SignInProvider> Rows => db.Set<SignInProvider>();

    private string? AuthUrl => string.IsNullOrWhiteSpace(account.Value.PublicAuthUrl) ? null : account.Value.PublicAuthUrl.TrimEnd('/');

    public async Task<Result<SignInProvidersDto>> HandleAsync(GetSignInProviders query, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        var rows = SignInProvider.Ordered(await Rows.AsNoTracking().ToListAsync(cancellationToken)).ToList();
        var methods = await MethodsAsync(rows, cancellationToken);
        return new SignInProvidersDto([.. rows.Select((r, i) => ToDto(r, i))], [.. handlers.Select(h => h.Type).Distinct().Order()], AuthUrl,
            new SignInMethodsDto(methods.Password, methods.Schemes, methods.PasswordForced, Configured.ModeOverride?.ToString()));
    }

    public async Task<Result<SignInProviderDto>> HandleAsync(CreateSignInProvider command, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        var scheme = SignInProviderRequestValidator.Scheme(command.Provider.Scheme)!;
        await Rows.LoadAsync(cancellationToken);
        if (Rows.Local.Any(r => string.Equals(r.Scheme, scheme, StringComparison.OrdinalIgnoreCase)))
        {
            return Exists;
        }

        var row = new SignInProvider { Scheme = scheme, Source = SignInProviderSource.Ui };
        Apply(row, command.Provider);
        Rows.Add(row);
        return Dto(row);
    }

    public async Task<Result<SignInProviderDto>> HandleAsync(UpdateSignInProvider command, CancellationToken cancellationToken)
    {
        var (row, error) = await FindAsync(command.Id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (row!.Source == SignInProviderSource.Code)
        {
            return FromCode;
        }

        if (SignInProviderRequestValidator.Scheme(command.Provider.Scheme) != row.Scheme)
        {
            return Error.Validation("Provider.Scheme", "The scheme of a sign-in provider never changes: linked accounts refer to it.");
        }

        // a stored secret is only ever sent where it was entered for: another type, address or client needs it entered again
        if (Endpoint(row) != Endpoint(command.Provider)
            && ExternalProviderBrands.For(command.Provider.Type).Fields
                .FirstOrDefault(f => f.Secret && string.IsNullOrWhiteSpace(Secret(command.Provider, f.Name)) && (f.Required || Stored(row, f.Name) is not null)) is { } missing)
        {
            return Error.Validation($"Provider.{missing.Name}", $"Enter the {missing.Name} again: the provider's address or client changed.");
        }

        Apply(row, command.Provider);
        return Dto(row);
    }

    public async Task<Result<SignInProviderDto>> HandleAsync(SetSignInProviderLabel command, CancellationToken cancellationToken)
    {
        var (row, error) = await FindAsync(command.Id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        row!.ButtonLabel = Trimmed(command.ButtonLabel);
        return Dto(row);
    }

    public async Task<Result> HandleAsync(ReorderSignInProviders command, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        await Rows.LoadAsync(cancellationToken);
        var rows = Rows.Local.ToDictionary(r => r.Id);
        if (command.Ids.Any(id => !rows.ContainsKey(id)))
        {
            return NotFound;
        }

        for (var i = 0; i < command.Ids.Count; i++)
        {
            rows[command.Ids[i]].Order = i;
        }

        return Result.Success();
    }

    public async Task<Result> HandleAsync(DeleteSignInProvider command, CancellationToken cancellationToken)
    {
        var (row, error) = await FindAsync(command.Id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (row!.Source == SignInProviderSource.Code)
        {
            return FromCode;
        }

        // a selection already without a working method keeps the password on: deleting more changes nothing for the sign-in
        if (!(await MethodsAsync(Rows.Local, cancellationToken)).PasswordForced && (await MethodsAsync(Rows.Local.Where(r => r != row), cancellationToken)).PasswordForced)
        {
            return LastMethod;
        }

        Rows.Remove(row);
        return Result.Success();
    }

    // not the auth server's options: this host need not be the auth server
    private ExternalLoginOptions Configured =>
        configuration.GetSection($"{AuthServerOptions.Section}:{nameof(AuthServerOptions.External)}").Get<ExternalLoginOptions>() ?? new ExternalLoginOptions();

    /// <summary>The sign-in methods as the auth server resolves them, with the providers of these rows that this host can offer.</summary>
    private Task<SignInMethodSet> MethodsAsync(IEnumerable<SignInProvider> rows, CancellationToken cancellationToken) =>
        SignInMethodResolver.ResolveAsync(SignInMethodWriteCheck.Available(rows, handlers), settings, definitions, Configured, cancellationToken);

    // every row is loaded: the answer names the provider's position among them
    private async Task<(SignInProvider? Row, Error? Error)> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return (null, HostAccess.Forbidden);
        }

        await Rows.LoadAsync(cancellationToken);
        return Rows.Local.FirstOrDefault(r => r.Id == id) is { } row ? (row, null) : (null, NotFound);
    }

    /// <summary>Takes the request; fields the type does not have are cleared, secrets are encrypted and an empty one keeps the stored one.</summary>
    private void Apply(SignInProvider row, SignInProviderRequest request)
    {
        var brand = ExternalProviderBrands.For(request.Type);
        string? Secret(string field, string? value, string? stored) =>
            !Has(brand, field) ? null : string.IsNullOrWhiteSpace(value) ? stored : protector.Protect(value.Trim());

        row.Type = request.Type;
        row.DisplayName = Trimmed(request.DisplayName) ?? brand.Name;
        row.ButtonLabel = Trimmed(request.ButtonLabel);
        row.IconUrl = Trimmed(request.IconUrl);
        row.Authority = Field(brand, ExternalProviderFields.Authority, request.Authority);
        row.ClientId = Field(brand, ExternalProviderFields.ClientId, request.ClientId);
        row.ClientSecret = Secret(ExternalProviderFields.ClientSecret, request.ClientSecret, row.ClientSecret);
        row.DirectoryId = Field(brand, ExternalProviderFields.TenantId, request.TenantId);
        row.Domain = Field(brand, ExternalProviderFields.Domain, request.Domain);
        row.TeamId = Field(brand, ExternalProviderFields.TeamId, request.TeamId);
        row.KeyId = Field(brand, ExternalProviderFields.KeyId, request.KeyId);
        row.PrivateKey = Secret(ExternalProviderFields.PrivateKey, request.PrivateKey, row.PrivateKey);
        row.Scopes = Has(brand, ExternalProviderFields.Scopes) ? [.. (request.Scopes ?? []).Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal)] : [];
        row.TrustEmail = request.TrustEmail;
    }

    private SignInProviderDto Dto(SignInProvider row) => ToDto(row, SignInProvider.Ordered(Rows.Local).ToList().IndexOf(row));

    private SignInProviderDto ToDto(SignInProvider r, int order) => new(
        r.Id, r.Scheme, r.Type, r.Source, r.DisplayName, r.ButtonLabel, r.Source == SignInProviderSource.Code ? r.ConfiguredLabel : null, order, r.IconUrl, r.Authority,
        r.ClientId, r.ClientSecret is not null || r.PrivateKey is not null, r.DirectoryId, r.Domain, r.TeamId, r.KeyId, [.. r.Scopes], r.TrustEmail,
        $"{AuthUrl}/signin-{r.Scheme}");

    /// <summary>Where and as whom a provider's secret is used: its type, addresses and client.</summary>
    private static (ExternalProviderType, string?, string?, string?, string?, string?, string?) Endpoint(SignInProvider r) =>
        (r.Type, r.Authority, r.Domain, r.ClientId, r.DirectoryId, r.TeamId, r.KeyId);

    private static (ExternalProviderType, string?, string?, string?, string?, string?, string?) Endpoint(SignInProviderRequest q)
    {
        var brand = ExternalProviderBrands.For(q.Type);
        return (q.Type, Field(brand, ExternalProviderFields.Authority, q.Authority), Field(brand, ExternalProviderFields.Domain, q.Domain),
            Field(brand, ExternalProviderFields.ClientId, q.ClientId), Field(brand, ExternalProviderFields.TenantId, q.TenantId),
            Field(brand, ExternalProviderFields.TeamId, q.TeamId), Field(brand, ExternalProviderFields.KeyId, q.KeyId));
    }

    private static bool Has(ExternalProviderBrand brand, string field) => brand.Fields.Any(f => f.Name == field);

    private static string? Field(ExternalProviderBrand brand, string field, string? value) => Has(brand, field) ? Trimmed(value) : null;

    private static string? Stored(SignInProvider row, string field) => field == ExternalProviderFields.PrivateKey ? row.PrivateKey : row.ClientSecret;

    private static string? Secret(SignInProviderRequest request, string field) =>
        field == ExternalProviderFields.PrivateKey ? request.PrivateKey : request.ClientSecret;

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
