using Coworkee.Application.Messaging;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

internal sealed class SignInProviderHandlers(
    CoworkeeDbContext db, HostAccess host, SettingProtector protector, IOptions<AccountOptions> account, IEnumerable<ExternalSchemeHandler> handlers)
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

    private DbSet<SignInProvider> Rows => db.Set<SignInProvider>();

    private string? AuthUrl => string.IsNullOrWhiteSpace(account.Value.PublicAuthUrl) ? null : account.Value.PublicAuthUrl.TrimEnd('/');

    public async Task<Result<SignInProvidersDto>> HandleAsync(GetSignInProviders query, CancellationToken cancellationToken)
    {
        if (!await host.IsHostAsync(cancellationToken))
        {
            return HostAccess.Forbidden;
        }

        var rows = SignInProvider.Ordered(await Rows.AsNoTracking().ToListAsync(cancellationToken)).ToList();
        // the methods come with the sign-in method rules
        return new SignInProvidersDto([.. rows.Select((r, i) => ToDto(r, i))], [.. handlers.Select(h => h.Type).Distinct().Order()], AuthUrl, new(true, [], false, null));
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

        // a secret belongs to one provider account: another type needs its own
        if (command.Provider.Type != row.Type
            && ExternalProviderBrands.For(command.Provider.Type).Fields.FirstOrDefault(f => f.Required && f.Secret && string.IsNullOrWhiteSpace(Secret(command.Provider, f.Name))) is { } missing)
        {
            return Error.Validation($"Provider.{missing.Name}", $"Another provider type needs its own {missing.Name}.");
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

        Rows.Remove(row);
        return Result.Success();
    }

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
        bool Has(string field) => brand.Fields.Any(f => f.Name == field);
        string? Field(string field, string? value) => Has(field) ? Trimmed(value) : null;
        string? Secret(string field, string? value, string? stored) =>
            !Has(field) ? null : string.IsNullOrWhiteSpace(value) ? stored : protector.Protect(value.Trim());

        row.Type = request.Type;
        row.DisplayName = Trimmed(request.DisplayName) ?? brand.Name;
        row.ButtonLabel = Trimmed(request.ButtonLabel);
        row.IconUrl = Trimmed(request.IconUrl);
        row.Authority = Field(ExternalProviderFields.Authority, request.Authority);
        row.ClientId = Field(ExternalProviderFields.ClientId, request.ClientId);
        row.ClientSecret = Secret(ExternalProviderFields.ClientSecret, request.ClientSecret, row.ClientSecret);
        row.TenantId = Field(ExternalProviderFields.TenantId, request.TenantId);
        row.Domain = Field(ExternalProviderFields.Domain, request.Domain);
        row.TeamId = Field(ExternalProviderFields.TeamId, request.TeamId);
        row.KeyId = Field(ExternalProviderFields.KeyId, request.KeyId);
        row.PrivateKey = Secret(ExternalProviderFields.PrivateKey, request.PrivateKey, row.PrivateKey);
        row.Scopes = Has(ExternalProviderFields.Scopes) ? [.. (request.Scopes ?? []).Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal)] : [];
        row.TrustEmail = request.TrustEmail;
    }

    private SignInProviderDto Dto(SignInProvider row) => ToDto(row, SignInProvider.Ordered(Rows.Local).ToList().IndexOf(row));

    private SignInProviderDto ToDto(SignInProvider r, int order) => new(
        r.Id, r.Scheme, r.Type, r.Source, r.DisplayName, r.ButtonLabel, r.Source == SignInProviderSource.Code ? r.ConfiguredLabel : null, order, r.IconUrl, r.Authority,
        r.ClientId, r.ClientSecret is not null || r.PrivateKey is not null, r.TenantId, r.Domain, r.TeamId, r.KeyId, [.. r.Scopes], r.TrustEmail,
        $"{AuthUrl}/signin-{r.Scheme}");

    private static string? Secret(SignInProviderRequest request, string field) =>
        field == ExternalProviderFields.PrivateKey ? request.PrivateKey : request.ClientSecret;

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
