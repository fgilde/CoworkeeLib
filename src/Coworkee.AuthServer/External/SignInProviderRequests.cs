using System.Linq.Expressions;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.AuthServer.External;

// the providers serve the whole installation: settings managers of the system tenant only (HostAccess, in the handler); never AI tools, they carry secrets

[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record GetSignInProviders : IQuery<Result<SignInProvidersDto>>;

[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record CreateSignInProvider(SignInProviderRequest Provider) : ICommand<Result<SignInProviderDto>>;

/// <summary>Changes a provider of the admin page; its scheme stays (linked accounts store it), its type may change.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record UpdateSignInProvider(Guid Id, SignInProviderRequest Provider) : ICommand<Result<SignInProviderDto>>;

/// <summary>The label of any provider's button, also of one from code; empty is the default.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record SetSignInProviderLabel(Guid Id, string? ButtonLabel) : ICommand<Result<SignInProviderDto>>;

/// <summary>The providers in the order of their buttons.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record ReorderSignInProviders(IReadOnlyList<Guid> Ids) : ICommand<Result>;

[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record DeleteSignInProvider(Guid Id) : ICommand<Result>;

/// <summary>
/// The rules of a provider from the admin page. Schemes are compared in lower case. <see cref="SecretsRequired"/>: the brand's secret fields must be given
/// (a new provider); otherwise an empty one keeps the stored secret.
/// </summary>
internal sealed class SignInProviderRequestValidator : AbstractValidator<SignInProviderRequest>
{
    public SignInProviderRequestValidator(IEnumerable<ExternalSchemeHandler> handlers)
    {
        var types = handlers.Select(h => h.Type).ToHashSet();
        RuleFor(r => r.Scheme).Must(s => Scheme(s) is { } scheme && scheme != SignInMethodKeys.Password && SignInMethodKeys.IsValid(scheme))
            .WithMessage($"The scheme is lower case, starts with a letter and has 2 to 50 letters, digits and hyphens; it is not '{SignInMethodKeys.Password}'.");
        RuleFor(r => r.Type).IsInEnum();
        RuleFor(r => r.Type).Must(types.Contains).When(r => Enum.IsDefined(r.Type))
            .WithMessage(r => $"Sign-in providers of type {r.Type} need the package Coworkee.Auth.OAuth: reference it and depend on CoworkeeAuthOAuthModule.");
        RuleFor(r => r).Custom((r, context) =>
        {
            if (!Enum.IsDefined(r.Type))
            {
                return;
            }

            var brand = ExternalProviderBrands.For(r.Type);
            foreach (var field in brand.Fields.Where(f => f.Required && (!f.Secret || SecretsRequired)))
            {
                if (string.IsNullOrWhiteSpace(typeof(SignInProviderRequest).GetProperty(field.Name)?.GetValue(r) as string))
                {
                    context.AddFailure(field.Name, $"{brand.Name} needs the {field.Name}.");
                }
            }
        });
        RuleFor(r => r.DisplayName).MaximumLength(100);
        RuleFor(r => r.ButtonLabel).MaximumLength(100);
        RuleFor(r => r.IconUrl).MaximumLength(500).Must(u => IsAddress(u, http: false)).WithMessage("The icon is an absolute https address.");
        // an OpenID Connect provider in the same network may be reached over http (without https metadata)
        RuleFor(r => r.Authority).MaximumLength(500)
            .Must((r, u) => IsAddress(u, http: r.Type is ExternalProviderType.OpenIdConnect or ExternalProviderType.Keycloak))
            .WithMessage("The authority is an absolute https address.");
        RuleFor(r => r.ClientId).MaximumLength(200);
        RuleFor(r => r.ClientSecret).MaximumLength(2000);
        RuleFor(r => r.TenantId).MaximumLength(100);
        RuleFor(r => r.Domain).MaximumLength(200).Must(d => string.IsNullOrWhiteSpace(d) || Uri.CheckHostName(d.Trim()) == UriHostNameType.Dns)
            .WithMessage("The domain is a host name, e.g. example.eu.auth0.com.");
        RuleFor(r => r.TeamId).MaximumLength(20);
        RuleFor(r => r.KeyId).MaximumLength(20);
        RuleFor(r => r.PrivateKey).MaximumLength(10000);
        RuleForEach(r => r.Scopes).NotEmpty().MaximumLength(100).Must(s => s is null || !s.Any(char.IsWhiteSpace)).WithMessage("A scope has no spaces.");
        // they go into addresses, headers and pages: no line breaks or other control characters (the private key is PEM, which has line breaks)
        foreach (var field in new Expression<Func<SignInProviderRequest, string?>>[]
                 {
                     r => r.Scheme, r => r.DisplayName, r => r.ButtonLabel, r => r.IconUrl, r => r.Authority, r => r.ClientId, r => r.ClientSecret, r => r.TenantId,
                     r => r.Domain, r => r.TeamId, r => r.KeyId,
                 })
        {
            RuleFor(field).Must(NoControlCharacters).WithMessage("{PropertyName} contains control characters.");
        }
    }

    public bool SecretsRequired { get; init; }

    /// <summary>The scheme as stored: trimmed and lower case.</summary>
    public static string? Scheme(string? scheme) => scheme?.Trim().ToLowerInvariant();

    internal static bool NoControlCharacters(string? value) => value is null || !value.Any(char.IsControl);

    private static bool IsAddress(string? value, bool http) =>
        string.IsNullOrWhiteSpace(value)
        || (Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || (http && uri.Scheme == Uri.UriSchemeHttp)));
}

internal sealed class CreateSignInProviderValidator : AbstractValidator<CreateSignInProvider>
{
    public CreateSignInProviderValidator(IEnumerable<ExternalSchemeHandler> handlers) =>
        RuleFor(c => c.Provider).NotNull().SetValidator(new SignInProviderRequestValidator(handlers) { SecretsRequired = true });
}

internal sealed class UpdateSignInProviderValidator : AbstractValidator<UpdateSignInProvider>
{
    public UpdateSignInProviderValidator(IEnumerable<ExternalSchemeHandler> handlers) =>
        RuleFor(c => c.Provider).NotNull().SetValidator(new SignInProviderRequestValidator(handlers));
}

internal sealed class SetSignInProviderLabelValidator : AbstractValidator<SetSignInProviderLabel>
{
    public SetSignInProviderLabelValidator() =>
        RuleFor(c => c.ButtonLabel).MaximumLength(100).Must(SignInProviderRequestValidator.NoControlCharacters).WithMessage("The label contains control characters.");
}

internal sealed class ReorderSignInProvidersValidator : AbstractValidator<ReorderSignInProviders>
{
    public ReorderSignInProvidersValidator() =>
        RuleFor(c => c.Ids).NotNull().Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("A provider is listed twice.");
}
