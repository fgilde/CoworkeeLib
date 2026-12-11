using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.Account.Captcha;

// the provider configurations are system wide: settings managers of the system tenant only (checked in the handler); never AI tools, they carry keys

[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record GetCaptchaProviders : IQuery<Result<IReadOnlyList<CaptchaProviderDto>>>;

/// <summary>Creates a configuration (<paramref name="Id"/> null) or changes one; answers its id.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record SaveCaptchaProvider(Guid? Id, CaptchaProviderRequest Provider) : ICommand<Result<Guid>>;

[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record DeleteCaptchaProvider(Guid Id) : ICommand<Result>;

/// <summary>Verifies a token the admin solved against a stored configuration, with the action <see cref="CaptchaSettings.TestAction"/>.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record TestCaptchaProvider(Guid Id, string Token, string? RemoteIp) : IQuery<Result<CaptchaTestResultDto>>;

internal sealed class SaveCaptchaProviderValidator : AbstractValidator<SaveCaptchaProvider>
{
    public SaveCaptchaProviderValidator()
    {
        RuleFor(c => c.Provider).NotNull();
        RuleFor(c => c.Provider.Name).NotEmpty().MaximumLength(100).When(c => c.Provider is not null);
        RuleFor(c => c.Provider.Type).IsInEnum().When(c => c.Provider is not null);
        // the self-hosted proof of work takes no keys (they are ignored)
        RuleFor(c => c.Provider.SiteKey).Must(k => !string.IsNullOrWhiteSpace(k)).WithMessage("The site key is required.")
            .When(c => c.Provider is not null && c.Provider.Type != CaptchaProviderType.ProofOfWork);
        RuleFor(c => c.Provider.SiteKey).MaximumLength(500).When(c => c.Provider is not null);
        RuleFor(c => c.Provider.SecretKey).MaximumLength(500).When(c => c.Provider is not null);
        // keys go into headers and form fields: no line breaks or other control characters
        RuleFor(c => c.Provider.SiteKey).Must(NoControlCharacters).WithMessage("The site key contains control characters.").When(c => c.Provider is not null);
        RuleFor(c => c.Provider.SecretKey).Must(NoControlCharacters).WithMessage("The secret key contains control characters.").When(c => c.Provider is not null);
        RuleFor(c => c.Provider.SecretKey).Must(k => !string.IsNullOrWhiteSpace(k)).WithMessage("A new configuration needs the secret key.")
            .When(c => c.Id is null && c.Provider is not null && c.Provider.Type != CaptchaProviderType.ProofOfWork);
        RuleFor(c => c.Provider.ScoreThreshold).InclusiveBetween(0, 1).When(c => c.Provider is not null);
        RuleFor(c => c.Provider.Difficulty).InclusiveBetween(CaptchaSettings.MinDifficulty, CaptchaSettings.MaxDifficulty).When(c => c.Provider is not null);
    }

    private static bool NoControlCharacters(string? value) => value is null || !value.Any(char.IsControl);
}

internal sealed class TestCaptchaProviderValidator : AbstractValidator<TestCaptchaProvider>
{
    public TestCaptchaProviderValidator() => RuleFor(c => c.Token).NotEmpty().MaximumLength(CaptchaVerifier.MaxTokenLength);
}
